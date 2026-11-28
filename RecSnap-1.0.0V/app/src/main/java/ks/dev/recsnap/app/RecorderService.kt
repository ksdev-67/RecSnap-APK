package ks.dev.recsnap.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.hardware.display.DisplayManager
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.util.DisplayMetrics
import android.view.Display
import android.widget.Toast
import kotlin.math.min
import kotlin.math.roundToInt

/** Starts / stops recordings from anywhere (the overlay button, the Home screen, a notification). */
object Recorder {
    fun toggle(ctx: Context) {
        when (RecState.state) {
            RecState.RECORDING -> RecorderService.requestStop(ctx)
            RecState.IDLE -> start(ctx)
            else -> Unit // starting or stopping: ignore extra taps
        }
    }

    fun start(ctx: Context) {
        val i = Intent(ctx, ProjectionActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_ANIMATION)
        ctx.startActivity(i)
    }
}

/**
 * Foreground service that owns the MediaProjection and the [ScreenRecorder].
 * It exists only while a recording is running, so it costs nothing the rest of the time.
 */
class RecorderService : Service() {

    companion object {
        const val ACTION_START = "ks.dev.recsnap.app.action.START"
        const val ACTION_STOP = "ks.dev.recsnap.app.action.STOP"
        const val EXTRA_CODE = "code"
        const val EXTRA_DATA = "data"

        private const val CH_REC = "recsnap_recording"
        private const val CH_DONE = "recsnap_saved"
        private const val ID_REC = 1001
        private const val ID_DONE = 1002

        @Volatile
        private var instance: RecorderService? = null

        fun requestStop(ctx: Context) {
            val s = instance
            if (s != null) {
                s.main.post { s.stopRecording() }
            } else {
                try {
                    ctx.startService(Intent(ctx, RecorderService::class.java).setAction(ACTION_STOP))
                } catch (e: Exception) {
                    RecState.set(RecState.IDLE)
                }
            }
        }
    }

    private val main = Handler(Looper.getMainLooper())
    private var projection: MediaProjection? = null
    private var projectionCallback: MediaProjection.Callback? = null
    private var recorder: ScreenRecorder? = null
    private var output: Storage.Out? = null
    private var startedWall = 0L

    override fun onCreate() {
        super.onCreate()
        instance = this
        createChannels()
    }

    override fun onDestroy() {
        instance = null
        main.removeCallbacksAndMessages(null)
        releaseProjection()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val action = intent?.action
        when {
            intent != null && action == ACTION_START -> startRecording(intent)
            action == ACTION_STOP -> if (recorder != null) stopRecording() else finishService()
            else -> if (recorder == null) finishService()
        }
        return START_NOT_STICKY
    }

    // ------------------------------------------------------------------------------- start

    private fun startRecording(intent: Intent) {
        if (recorder != null) return

        val micGranted = checkSelfPermission(android.Manifest.permission.RECORD_AUDIO) ==
            android.content.pm.PackageManager.PERMISSION_GRANTED
        val usesMic = micGranted && Prefs.audio != Prefs.AUDIO_OFF
        var type = ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION
        if (usesMic && Build.VERSION.SDK_INT >= 30) type = type or ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE

        if (!enterForeground(type)) {
            fail("Couldn't start the recording service")
            return
        }

        val code = intent.getIntExtra(EXTRA_CODE, 0)
        val data = readData(intent)
        if (data == null) {
            fail("Screen recording permission was not granted")
            return
        }

        try {
            val mpm = getSystemService(MediaProjectionManager::class.java)
            val proj = mpm.getMediaProjection(code, data)
            projection = proj
            val cb = object : MediaProjection.Callback() {
                override fun onStop() {
                    main.post { stopRecording() }
                }
            }
            projectionCallback = cb
            proj.registerCallback(cb, main)

            val spec = buildSpec(micGranted)
            startedWall = System.currentTimeMillis()
            val out = Storage.create(this, startedWall)
            output = out

            val rec = ScreenRecorder(this, proj, spec, out.pfd.fileDescriptor)
            rec.onFatalError = { msg -> main.post { onFatal(msg) } }
            rec.start()
            recorder = rec

            GameTracker.beginRecording()
            RecState.set(RecState.RECORDING)
            rec.audioNote?.let { toast(it) }
        } catch (t: Throwable) {
            cleanupOutput()
            fail(t.message ?: "Couldn't start recording")
        }
    }

    private fun enterForeground(type: Int): Boolean {
        try {
            startForeground(ID_REC, buildRecNotification(), type)
            return true
        } catch (e: Exception) {
            // retry without the microphone type
        }
        try {
            startForeground(ID_REC, buildRecNotification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION)
            return true
        } catch (e: Exception) {
            return false
        }
    }

    @Suppress("DEPRECATION")
    private fun readData(intent: Intent): Intent? =
        if (Build.VERSION.SDK_INT >= 33) intent.getParcelableExtra(EXTRA_DATA, Intent::class.java)
        else intent.getParcelableExtra<Intent>(EXTRA_DATA)

    @Suppress("DEPRECATION")
    private fun buildSpec(micGranted: Boolean): RecordingSpec {
        val dm = DisplayMetrics()
        val display = getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY)
        display.getRealMetrics(dm)
        var w = dm.widthPixels
        var h = dm.heightPixels
        val shortSide = min(w, h)
        val target = Prefs.resolution
        if (target in 1 until shortSide) {
            val s = target.toDouble() / shortSide
            w = (w * s).roundToInt()
            h = (h * s).roundToInt()
        }
        val bpp = when (Prefs.quality) {
            0 -> 0.09
            2 -> 0.20
            else -> 0.14
        }
        val audio = if (micGranted) Prefs.audio else Prefs.AUDIO_OFF
        return RecordingSpec(w, h, dm.densityDpi, Prefs.fps, bpp, Prefs.hevc, audio)
    }

    // -------------------------------------------------------------------------------- stop

    fun stopRecording() {
        val rec = recorder ?: return
        recorder = null
        RecState.set(RecState.STOPPING)

        val out = output
        output = null
        val started = startedWall
        val pkg = GameTracker.endRecording(this)

        Thread({
            val ok = rec.stop()
            val size = try {
                out?.pfd?.statSize ?: 0L
            } catch (e: Exception) {
                0L
            }
            try {
                out?.pfd?.close()
            } catch (e: Exception) {
            }
            main.post { onStopped(ok, rec, out?.uri, size, started, pkg) }
        }, "recsnap-finalize").start()
    }

    private fun onStopped(ok: Boolean, rec: ScreenRecorder, uri: Uri?, size: Long, started: Long, pkg: String?) {
        releaseProjection()
        if (ok && uri != null && size > 0) {
            Storage.publish(this, uri)
            val app = if (pkg != null) GameTracker.labelFor(this, pkg) else "Screen recording"
            if (pkg != null && GameTracker.isTracked(this, pkg)) Library.ensureGame(pkg, app)
            Library.addRecording(
                Rec(
                    id = Storage.idOf(uri),
                    uri = uri.toString(),
                    pkg = pkg ?: "",
                    app = app,
                    startedAt = started,
                    durationMs = rec.durationMs,
                    size = size,
                    width = rec.outWidth,
                    height = rec.outHeight,
                    fps = rec.outFps,
                    codec = rec.codecName
                )
            )
            toast("Saved to Gallery  •  ${Storage.ROOT_FOLDER} / ${Storage.SUB_FOLDER}")
            finishService()
            notifySaved(uri, app)
        } else {
            if (uri != null) Storage.delete(this, uri)
            toast("Recording was too short to save")
            finishService()
        }
    }

    private fun onFatal(msg: String) {
        toast(msg)
        // keep whatever was recorded so far
        if (recorder != null) stopRecording()
    }

    private fun fail(msg: String) {
        toast(msg)
        releaseProjection()
        finishService()
    }

    private fun cleanupOutput() {
        val out = output ?: return
        output = null
        try {
            out.pfd.close()
        } catch (e: Exception) {
        }
        Storage.delete(this, out.uri)
    }

    private fun finishService() {
        RecState.set(RecState.IDLE)
        try {
            stopForeground(STOP_FOREGROUND_REMOVE)
        } catch (e: Exception) {
        }
        stopSelf()
    }

    private fun releaseProjection() {
        val p = projection ?: return
        projection = null
        try {
            projectionCallback?.let { p.unregisterCallback(it) }
        } catch (e: Exception) {
        }
        projectionCallback = null
        try {
            p.stop()
        } catch (e: Exception) {
        }
    }

    // ------------------------------------------------------------------------ notifications

    private fun createChannels() {
        val nm = getSystemService(NotificationManager::class.java)
        val rec = NotificationChannel(CH_REC, "Recording status", NotificationManager.IMPORTANCE_LOW).apply {
            description = "Shown while RecSnap is recording"
            setShowBadge(false)
        }
        val done = NotificationChannel(CH_DONE, "Saved recordings", NotificationManager.IMPORTANCE_LOW).apply {
            description = "Tells you when a recording was saved"
        }
        nm.createNotificationChannel(rec)
        nm.createNotificationChannel(done)
    }

    private fun buildRecNotification(): Notification {
        val open = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val stop = PendingIntent.getService(
            this, 1,
            Intent(this, RecorderService::class.java).setAction(ACTION_STOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val action = Notification.Action.Builder(
            Icon.createWithResource(this, R.drawable.ic_stop), "Stop & save", stop
        ).build()

        val b = Notification.Builder(this, CH_REC)
            .setSmallIcon(R.drawable.ic_stat_rec)
            .setContentTitle("RecSnap is recording")
            .setContentText("Tap the red button on the navigation bar corner to stop")
            .setContentIntent(open)
            .setOngoing(true)
            .setShowWhen(true)
            .setUsesChronometer(true)
            .setWhen(System.currentTimeMillis())
            .setColor(0xFFFF3B4E.toInt())
            .setCategory(Notification.CATEGORY_SERVICE)
            .addAction(action)
        if (Build.VERSION.SDK_INT >= 31) b.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
        return b.build()
    }

    private fun notifySaved(uri: Uri, app: String) {
        try {
            val view = Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, "video/mp4")
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
            val pi = PendingIntent.getActivity(
                this, 2, view, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
            )
            val n = Notification.Builder(this, CH_DONE)
                .setSmallIcon(R.drawable.ic_stat_rec)
                .setContentTitle("Recording saved")
                .setContentText("$app  •  ${Storage.ROOT_FOLDER} / ${Storage.SUB_FOLDER}")
                .setContentIntent(pi)
                .setAutoCancel(true)
                .build()
            getSystemService(NotificationManager::class.java).notify(ID_DONE, n)
        } catch (e: Exception) {
            // notifications are optional
        }
    }

    private fun toast(msg: String) {
        Toast.makeText(applicationContext, msg, Toast.LENGTH_LONG).show()
    }
}
