package ks.dev.recsnap.app

import android.Manifest
import android.annotation.SuppressLint
import android.content.Context
import android.content.pm.PackageManager
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioPlaybackCaptureConfiguration
import android.media.AudioRecord
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMuxer
import android.media.MediaRecorder
import android.media.projection.MediaProjection
import android.os.SystemClock
import android.view.Surface
import java.io.FileDescriptor
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.math.abs
import kotlin.math.min

/** What the user asked for. The recorder adapts it to what the phone's encoder can really do. */
class RecordingSpec(
    val width: Int,
    val height: Int,
    val dpi: Int,
    val fps: Int,
    val bitsPerPixel: Double,
    val hevc: Boolean,
    val audioMode: Int
)

/**
 * The recording engine.
 *
 * Low-RAM design: the screen is sent straight from the VirtualDisplay into the hardware video
 * encoder through a Surface, so no frame is ever copied into Java/Kotlin memory. Only small audio
 * buffers are reused. Encoded video + AAC audio are written into an MP4 by MediaMuxer.
 */
class ScreenRecorder(
    private val ctx: Context,
    private val projection: MediaProjection,
    private val spec: RecordingSpec,
    private val outFd: FileDescriptor
) {
    companion object {
        private const val SAMPLE_RATE = 48000
        private const val AUDIO_FRAMES = 1024
        private const val MIME_AVC = MediaFormat.MIMETYPE_VIDEO_AVC
        private const val MIME_HEVC = MediaFormat.MIMETYPE_VIDEO_HEVC
        private const val MIME_AAC = MediaFormat.MIMETYPE_AUDIO_AAC
    }

    /** Called from a worker thread if the encoder dies while recording. */
    @Volatile
    var onFatalError: ((String) -> Unit)? = null

    var outWidth = 0
        private set
    var outHeight = 0
        private set
    var outFps = 0
        private set
    var codecName = "H.264"
        private set

    /** Set when audio had to be skipped, so the UI can tell the user. */
    @Volatile
    var audioNote: String? = null
        private set

    @Volatile
    var durationMs = 0L
        private set

    private val running = AtomicBoolean(false)
    private var stopped = false
    private var stopResult = false

    private var vEnc: MediaCodec? = null
    private var aEnc: MediaCodec? = null
    private var muxer: MediaMuxer? = null
    private var display: VirtualDisplay? = null
    private var inputSurface: Surface? = null
    private var gameRec: AudioRecord? = null
    private var micRec: AudioRecord? = null
    private var vThread: Thread? = null
    private var aThread: Thread? = null

    // --- muxer state (guarded by muxLock)
    private val muxLock = Any()
    private var vTrack = -1
    private var aTrack = -1
    private var muxStarted = false
    private var hasAudio = false
    private var videoSamples = 0L
    private var lastPtsUs = 0L

    private class Queued(val video: Boolean, val data: ByteArray, val flags: Int, val ptsUs: Long)

    private val queued = ArrayList<Queued>()
    private var queuedBytes = 0

    // --- timeline: everything is stored relative to the moment recording started
    private var originMonoUs = 0L
    private var originBootUs = 0L
    private var videoOriginUs = -1L

    // ------------------------------------------------------------------------------------ start

    fun start() {
        try {
            openVideoEncoder()
            openAudio()
            muxer = MediaMuxer(outFd, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)
            originMonoUs = System.nanoTime() / 1000
            originBootUs = SystemClock.elapsedRealtimeNanos() / 1000
            running.set(true)

            display = projection.createVirtualDisplay(
                "RecSnap",
                outWidth, outHeight, spec.dpi,
                DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
                inputSurface, null, null
            ) ?: throw IllegalStateException("Could not capture the screen")

            vThread = Thread({ drainVideo() }, "recsnap-video").also { it.start() }
            if (hasAudio) aThread = Thread({ audioLoop() }, "recsnap-audio").also { it.start() }
        } catch (t: Throwable) {
            running.set(false)
            releaseAll()
            throw t
        }
    }

    // ------------------------------------------------------------------------------------ video

    private fun openVideoEncoder() {
        val mimes = if (spec.hevc) listOf(MIME_HEVC, MIME_AVC) else listOf(MIME_AVC)
        for (mime in mimes) {
            for (scale in doubleArrayOf(1.0, 0.8, 0.6, 0.45)) {
                val w = (spec.width * scale).toInt()
                val h = (spec.height * scale).toInt()
                if (tryOpen(mime, w, h)) return
            }
        }
        throw IllegalStateException("This phone can't encode the screen at these settings. Try a lower resolution.")
    }

    private fun tryOpen(mime: String, reqW: Int, reqH: Int): Boolean {
        var codec: MediaCodec? = null
        try {
            codec = MediaCodec.createEncoderByType(mime)
            val vc = codec.codecInfo.getCapabilitiesForType(mime).videoCapabilities
            val size = fitSize(vc, reqW, reqH)
            if (size == null) {
                codec.release()
                return false
            }
            val w = size.first
            val h = size.second

            var fps = spec.fps
            try {
                fps = min(fps, vc.getSupportedFrameRatesFor(w, h).upper.toInt())
            } catch (e: Exception) {
                // keep the requested value
            }
            if (fps < 15) fps = 15

            var bitrate = (w.toDouble() * h * fps * spec.bitsPerPixel * (if (mime == MIME_HEVC) 0.7 else 1.0)).toLong()
            bitrate = bitrate.coerceIn(2_500_000L, 60_000_000L)
            val range = vc.bitrateRange
            bitrate = bitrate.coerceIn(range.lower.toLong(), range.upper.toLong())

            val full = MediaFormat.createVideoFormat(mime, w, h).apply {
                setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
                setInteger(MediaFormat.KEY_BIT_RATE, bitrate.toInt())
                setInteger(MediaFormat.KEY_FRAME_RATE, fps)
                setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
                setInteger(MediaFormat.KEY_BITRATE_MODE, MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_VBR)
                setInteger(MediaFormat.KEY_PRIORITY, 0)
                setFloat("max-fps-to-encoder", fps.toFloat())
            }
            try {
                codec.configure(full, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            } catch (e: Exception) {
                // some encoders reject the optional keys - retry with the bare minimum
                codec.reset()
                val minimal = MediaFormat.createVideoFormat(mime, w, h).apply {
                    setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
                    setInteger(MediaFormat.KEY_BIT_RATE, bitrate.toInt())
                    setInteger(MediaFormat.KEY_FRAME_RATE, fps)
                    setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
                }
                codec.configure(minimal, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            }

            val surface = codec.createInputSurface()
            codec.start()

            vEnc = codec
            inputSurface = surface
            outWidth = w
            outHeight = h
            outFps = fps
            codecName = if (mime == MIME_HEVC) "HEVC" else "H.264"
            return true
        } catch (e: Exception) {
            try {
                codec?.release()
            } catch (ignored: Exception) {
            }
            return false
        }
    }

    /** Rounds the size to what the encoder wants and shrinks it gently until it is supported. */
    private fun fitSize(vc: MediaCodecInfo.VideoCapabilities, reqW: Int, reqH: Int): Pair<Int, Int>? {
        val wa = vc.widthAlignment.coerceAtLeast(2)
        val ha = vc.heightAlignment.coerceAtLeast(2)
        var w = reqW / wa * wa
        var h = reqH / ha * ha
        var tries = 0
        while ((w < 64 || h < 64 || !vc.isSizeSupported(w, h)) && tries < 16) {
            val nw = (w * 0.9).toInt() / wa * wa
            val nh = (h * 0.9).toInt() / ha * ha
            if (nw < 64 || nh < 64) return null
            w = nw
            h = nh
            tries++
        }
        return if (w >= 64 && h >= 64 && vc.isSizeSupported(w, h)) Pair(w, h) else null
    }

    private fun drainVideo() {
        val enc = vEnc ?: return
        val info = MediaCodec.BufferInfo()
        var idleAfterStop = 0
        try {
            while (true) {
                val idx = enc.dequeueOutputBuffer(info, 10_000)
                if (idx == MediaCodec.INFO_TRY_AGAIN_LATER) {
                    if (!running.get()) {
                        idleAfterStop++
                        if (idleAfterStop > 200) break
                    }
                    continue
                }
                if (idx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                    onFormat(true, enc.outputFormat)
                    continue
                }
                if (idx < 0) continue

                val buf = enc.getOutputBuffer(idx)
                if ((info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) info.size = 0
                if (info.size > 0 && buf != null) {
                    buf.position(info.offset)
                    buf.limit(info.offset + info.size)
                    writeSample(true, buf, videoPts(info.presentationTimeUs), info.flags)
                }
                enc.releaseOutputBuffer(idx, false)
                if ((info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) break
            }
        } catch (e: Exception) {
            if (running.get()) onFatalError?.invoke("The video encoder stopped unexpectedly")
        }
    }

    /** Video timestamps come from the display clock; work out which clock and make them start at 0. */
    private fun videoPts(rawUs: Long): Long {
        if (videoOriginUs < 0) {
            val mono = System.nanoTime() / 1000
            val boot = SystemClock.elapsedRealtimeNanos() / 1000
            val dMono = abs(rawUs - mono)
            val dBoot = abs(rawUs - boot)
            videoOriginUs = when {
                min(dMono, dBoot) > 60_000_000L -> rawUs      // unknown clock: start from the first frame
                dMono <= dBoot -> originMonoUs
                else -> originBootUs
            }
        }
        return (rawUs - videoOriginUs).coerceAtLeast(0L)
    }

    // ------------------------------------------------------------------------------------ audio

    private fun openAudio() {
        val mode = spec.audioMode
        if (mode == Prefs.AUDIO_OFF) return
        if (ctx.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) return

        val wantGame = mode == Prefs.AUDIO_GAME || mode == Prefs.AUDIO_BOTH
        val wantMic = mode == Prefs.AUDIO_MIC || mode == Prefs.AUDIO_BOTH
        if (wantGame) gameRec = openGameRecord()
        if (wantMic) micRec = openMicRecord()

        if (gameRec == null && micRec == null) {
            audioNote = "Recording without sound - this phone couldn't start audio capture"
            return
        }
        if (wantGame && gameRec == null) audioNote = "Game audio isn't available here - recording microphone only"
        if (wantMic && micRec == null) audioNote = "Microphone isn't available - recording game audio only"

        try {
            val fmt = MediaFormat.createAudioFormat(MIME_AAC, SAMPLE_RATE, 2).apply {
                setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
                setInteger(MediaFormat.KEY_BIT_RATE, 192_000)
                setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16384)
            }
            val enc = MediaCodec.createEncoderByType(MIME_AAC)
            enc.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            enc.start()
            aEnc = enc
            hasAudio = true
        } catch (e: Exception) {
            closeAudioSources()
            audioNote = "Recording without sound - the audio encoder couldn't start"
        }
    }

    @SuppressLint("MissingPermission")
    private fun openGameRecord(): AudioRecord? {
        return try {
            val cfg = AudioPlaybackCaptureConfiguration.Builder(projection)
                .addMatchingUsage(AudioAttributes.USAGE_GAME)
                .addMatchingUsage(AudioAttributes.USAGE_MEDIA)
                .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN)
                .build()
            val format = AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                .setSampleRate(SAMPLE_RATE)
                .setChannelMask(AudioFormat.CHANNEL_IN_STEREO)
                .build()
            val minBuf = AudioRecord.getMinBufferSize(
                SAMPLE_RATE, AudioFormat.CHANNEL_IN_STEREO, AudioFormat.ENCODING_PCM_16BIT
            )
            val rec = AudioRecord.Builder()
                .setAudioPlaybackCaptureConfig(cfg)
                .setAudioFormat(format)
                .setBufferSizeInBytes(maxOf(minBuf * 4, 32768))
                .build()
            if (rec.state == AudioRecord.STATE_INITIALIZED) rec else {
                rec.release()
                null
            }
        } catch (t: Throwable) {
            null
        }
    }

    @SuppressLint("MissingPermission")
    private fun openMicRecord(): AudioRecord? {
        return try {
            val format = AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                .setSampleRate(SAMPLE_RATE)
                .setChannelMask(AudioFormat.CHANNEL_IN_MONO)
                .build()
            val minBuf = AudioRecord.getMinBufferSize(
                SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT
            )
            val rec = AudioRecord.Builder()
                .setAudioSource(MediaRecorder.AudioSource.MIC)
                .setAudioFormat(format)
                .setBufferSizeInBytes(maxOf(minBuf * 4, 16384))
                .build()
            if (rec.state == AudioRecord.STATE_INITIALIZED) rec else {
                rec.release()
                null
            }
        } catch (t: Throwable) {
            null
        }
    }

    private fun audioLoop() {
        val enc = aEnc ?: return
        val info = MediaCodec.BufferInfo()
        val game = gameRec
        val mic = micRec
        val gameBuf = ShortArray(AUDIO_FRAMES * 2)
        val micBuf = ShortArray(AUDIO_FRAMES)
        val outBuf = ShortArray(AUDIO_FRAMES * 2)
        var framesDone = 0L
        var startRelUs = -1L
        try {
            game?.startRecording()
            mic?.startRecording()
            while (running.get()) {
                if (game != null && readFully(game, gameBuf) < 0) break
                if (mic != null && readFully(mic, micBuf) < 0) break
                if (startRelUs < 0) {
                    val chunkUs = AUDIO_FRAMES * 1_000_000L / SAMPLE_RATE
                    startRelUs = ((System.nanoTime() / 1000) - originMonoUs - chunkUs).coerceAtLeast(0L)
                }
                mix(outBuf, game != null, gameBuf, mic != null, micBuf)
                val pts = startRelUs + framesDone * 1_000_000L / SAMPLE_RATE
                feedAudio(enc, outBuf, pts)
                framesDone += AUDIO_FRAMES
                drainAudio(enc, info)
            }
        } catch (e: Exception) {
            // fall through: finish the audio track with whatever we have
        }
        endAudio(enc, info, if (startRelUs < 0) 0L else startRelUs, framesDone)
    }

    /** Blocks until [buf] is full. Returns -1 on a capture error. */
    private fun readFully(rec: AudioRecord, buf: ShortArray): Int {
        var off = 0
        while (off < buf.size && running.get()) {
            val n = rec.read(buf, off, buf.size - off)
            if (n < 0) return -1
            if (n == 0) {
                Thread.sleep(2)
                continue
            }
            off += n
        }
        if (off < buf.size) java.util.Arrays.fill(buf, off, buf.size, 0.toShort())
        return off
    }

    private fun mix(out: ShortArray, useGame: Boolean, g: ShortArray, useMic: Boolean, m: ShortArray) {
        for (i in 0 until AUDIO_FRAMES) {
            var l = 0
            var r = 0
            if (useGame) {
                l += g[2 * i].toInt()
                r += g[2 * i + 1].toInt()
            }
            if (useMic) {
                val s = m[i].toInt()
                l += s
                r += s
            }
            out[2 * i] = clip(l)
            out[2 * i + 1] = clip(r)
        }
    }

    private fun clip(v: Int): Short {
        val c = if (v > 32767) 32767 else if (v < -32768) -32768 else v
        return c.toShort()
    }

    private fun feedAudio(enc: MediaCodec, pcm: ShortArray, ptsUs: Long) {
        val idx = enc.dequeueInputBuffer(20_000)
        if (idx < 0) return // encoder is busy: skip this chunk instead of blocking the capture
        val ib = enc.getInputBuffer(idx) ?: return
        ib.clear()
        if (ib.capacity() < pcm.size * 2) {
            enc.queueInputBuffer(idx, 0, 0, ptsUs, 0)
            return
        }
        ib.order(ByteOrder.LITTLE_ENDIAN).asShortBuffer().put(pcm)
        enc.queueInputBuffer(idx, 0, pcm.size * 2, ptsUs, 0)
    }

    /** Pulls finished AAC packets. Returns true once the end-of-stream packet was seen. */
    private fun drainAudio(enc: MediaCodec, info: MediaCodec.BufferInfo): Boolean {
        while (true) {
            val idx = enc.dequeueOutputBuffer(info, 0)
            if (idx == MediaCodec.INFO_TRY_AGAIN_LATER) return false
            if (idx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                onFormat(false, enc.outputFormat)
                continue
            }
            if (idx < 0) continue

            val buf = enc.getOutputBuffer(idx)
            if ((info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) info.size = 0
            if (info.size > 0 && buf != null) {
                buf.position(info.offset)
                buf.limit(info.offset + info.size)
                writeSample(false, buf, info.presentationTimeUs, info.flags)
            }
            enc.releaseOutputBuffer(idx, false)
            if ((info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) return true
        }
    }

    private fun endAudio(enc: MediaCodec, info: MediaCodec.BufferInfo, startRelUs: Long, framesDone: Long) {
        try {
            val pts = startRelUs + framesDone * 1_000_000L / SAMPLE_RATE
            var eosQueued = false
            val deadline = SystemClock.elapsedRealtime() + 1500
            while (!eosQueued && SystemClock.elapsedRealtime() < deadline) {
                val idx = enc.dequeueInputBuffer(20_000)
                if (idx >= 0) {
                    enc.queueInputBuffer(idx, 0, 0, pts, MediaCodec.BUFFER_FLAG_END_OF_STREAM)
                    eosQueued = true
                } else {
                    drainAudio(enc, info)
                }
            }
            val deadline2 = SystemClock.elapsedRealtime() + 1500
            while (SystemClock.elapsedRealtime() < deadline2) {
                if (drainAudio(enc, info)) break
                Thread.sleep(5)
            }
        } catch (e: Exception) {
            // ignore: the muxer will close with what it has
        }
        // If the audio track never produced anything, don't keep the video waiting for it.
        synchronized(muxLock) {
            if (aTrack < 0) {
                hasAudio = false
                maybeStartMux()
            }
        }
    }

    // ------------------------------------------------------------------------------------ muxer

    private fun onFormat(video: Boolean, fmt: MediaFormat) {
        synchronized(muxLock) {
            val m = muxer ?: return
            try {
                if (video) vTrack = m.addTrack(fmt) else aTrack = m.addTrack(fmt)
            } catch (e: Exception) {
                onFatalError?.invoke("Could not prepare the video file")
                return
            }
            maybeStartMux()
        }
    }

    /** Must be called with [muxLock] held. */
    private fun maybeStartMux() {
        if (muxStarted) return
        val m = muxer ?: return
        if (vTrack < 0) return
        if (hasAudio && aTrack < 0) return
        try {
            m.start()
        } catch (e: Exception) {
            onFatalError?.invoke("Could not start writing the video file")
            return
        }
        muxStarted = true
        for (q in queued) writeNow(q.video, ByteBuffer.wrap(q.data), q.ptsUs, q.flags)
        queued.clear()
        queuedBytes = 0
    }

    private fun writeSample(video: Boolean, buf: ByteBuffer, ptsUs: Long, flags: Int) {
        synchronized(muxLock) {
            if (muxer == null) return
            if (!muxStarted) {
                val bytes = ByteArray(buf.remaining())
                buf.get(bytes)
                queued.add(Queued(video, bytes, flags, ptsUs))
                queuedBytes += bytes.size
                // audio never showed up: give up on it rather than filling memory
                if (queuedBytes > 12 * 1024 * 1024 && hasAudio && aTrack < 0 && vTrack >= 0) {
                    hasAudio = false
                    maybeStartMux()
                }
                return
            }
            writeNow(video, buf, ptsUs, flags)
        }
    }

    /** Must be called with [muxLock] held and the muxer started. */
    private fun writeNow(video: Boolean, buf: ByteBuffer, ptsUs: Long, flags: Int) {
        val track = if (video) vTrack else aTrack
        if (track < 0) return
        val bi = MediaCodec.BufferInfo()
        bi.set(buf.position(), buf.remaining(), ptsUs, flags and MediaCodec.BUFFER_FLAG_KEY_FRAME)
        try {
            muxer?.writeSampleData(track, buf, bi)
        } catch (e: Exception) {
            return // one bad packet must not kill the whole recording
        }
        if (video) videoSamples++
        if (ptsUs > lastPtsUs) lastPtsUs = ptsUs
    }

    // ------------------------------------------------------------------------------------ stop

    /** Stops everything and finishes the MP4. Returns true when the file contains video. */
    @Synchronized
    fun stop(): Boolean {
        if (stopped) return stopResult
        stopped = true
        running.set(false)

        try {
            display?.release()
        } catch (e: Exception) {
        }
        display = null
        try {
            vEnc?.signalEndOfInputStream()
        } catch (e: Exception) {
        }

        try {
            vThread?.join(3500)
            aThread?.join(4000)
        } catch (e: InterruptedException) {
        }

        var ok = false
        synchronized(muxLock) {
            if (muxStarted) {
                try {
                    muxer?.stop()
                    ok = videoSamples > 0
                } catch (e: Exception) {
                    ok = false
                }
            }
            try {
                muxer?.release()
            } catch (e: Exception) {
            }
            muxer = null
        }
        durationMs = lastPtsUs / 1000
        releaseCodecs()
        stopResult = ok
        return ok
    }

    private fun releaseAll() {
        try {
            display?.release()
        } catch (e: Exception) {
        }
        display = null
        try {
            muxer?.release()
        } catch (e: Exception) {
        }
        muxer = null
        releaseCodecs()
    }

    private fun releaseCodecs() {
        try {
            vEnc?.stop()
        } catch (e: Exception) {
        }
        try {
            vEnc?.release()
        } catch (e: Exception) {
        }
        vEnc = null
        try {
            aEnc?.stop()
        } catch (e: Exception) {
        }
        try {
            aEnc?.release()
        } catch (e: Exception) {
        }
        aEnc = null
        try {
            inputSurface?.release()
        } catch (e: Exception) {
        }
        inputSurface = null
        closeAudioSources()
    }

    private fun closeAudioSources() {
        for (r in arrayOf(gameRec, micRec)) {
            if (r == null) continue
            try {
                if (r.recordingState == AudioRecord.RECORDSTATE_RECORDING) r.stop()
            } catch (e: Exception) {
            }
            try {
                r.release()
            } catch (e: Exception) {
            }
        }
        gameRec = null
        micRec = null
    }
}
