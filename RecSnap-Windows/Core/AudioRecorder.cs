using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace RecSnap
{
    /// <summary>Small ring buffer of 48 kHz stereo float audio.</summary>
    internal sealed class StereoRing
    {
        readonly float[] buf;
        readonly int cap;
        int head;
        int count;
        readonly object gate = new object();

        public StereoRing(int frames)
        {
            cap = frames;
            buf = new float[frames * 2];
        }

        public void WriteBlock(float[] src, int frames)
        {
            lock (gate)
            {
                for (int i = 0; i < frames; i++)
                {
                    if (count == cap) { head = (head + 1) % cap; count--; }
                    int idx = (head + count) % cap;
                    buf[idx * 2] = src[i * 2];
                    buf[idx * 2 + 1] = src[i * 2 + 1];
                    count++;
                }
            }
        }

        public int Read(float[] dst, int frames)
        {
            lock (gate)
            {
                int n = Math.Min(frames, count);
                for (int i = 0; i < n; i++)
                {
                    int idx = (head + i) % cap;
                    dst[i * 2] = buf[idx * 2];
                    dst[i * 2 + 1] = buf[idx * 2 + 1];
                }
                head = (head + n) % cap;
                count -= n;
                return n;
            }
        }
    }

    /// <summary>One WASAPI capture (game audio loopback or microphone) converted to 48 kHz stereo float.</summary>
    internal sealed class AudioSource : IDisposable
    {
        static readonly Guid FloatSubFormat = new Guid("00000003-0000-0010-8000-00aa00389b71");

        readonly IWaveIn cap;
        readonly int channels;
        readonly int bits;
        readonly int rate;
        readonly bool isFloat;
        readonly StereoRing ring = new StereoRing(48000 * 3);

        double pos;
        float prevL;
        float prevR;
        float[] stereo = new float[4096];
        float[] outBuf = new float[8192];

        public StereoRing Ring { get { return ring; } }

        public AudioSource(IWaveIn capture)
        {
            cap = capture;
            WaveFormat wf = capture.WaveFormat;
            channels = Math.Max(1, wf.Channels);
            bits = wf.BitsPerSample;
            rate = Math.Max(8000, wf.SampleRate);
            WaveFormatExtensible ext = wf as WaveFormatExtensible;
            if (ext != null) isFloat = ext.SubFormat == FloatSubFormat;
            else isFloat = wf.Encoding == WaveFormatEncoding.IeeeFloat;
            cap.DataAvailable += OnData;
        }

        public void Start() { cap.StartRecording(); }

        float ReadSample(byte[] d, int o)
        {
            if (bits == 32)
            {
                if (isFloat) return BitConverter.ToSingle(d, o);
                return BitConverter.ToInt32(d, o) / 2147483648f;
            }
            if (bits == 16) return BitConverter.ToInt16(d, o) / 32768f;
            if (bits == 24)
            {
                int v = (d[o + 2] << 16) | (d[o + 1] << 8) | d[o];
                if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                return v / 8388608f;
            }
            if (bits == 8) return (d[o] - 128) / 128f;
            return 0f;
        }

        void OnData(object sender, WaveInEventArgs e)
        {
            try
            {
                int bps = bits / 8;
                int frameBytes = channels * bps;
                if (frameBytes <= 0) return;
                int frames = e.BytesRecorded / frameBytes;
                if (frames <= 0) return;

                if (stereo.Length < frames * 2) stereo = new float[frames * 2];
                for (int f = 0; f < frames; f++)
                {
                    int o = f * frameBytes;
                    float l = ReadSample(e.Buffer, o);
                    float r = channels > 1 ? ReadSample(e.Buffer, o + bps) : l;
                    stereo[f * 2] = l;
                    stereo[f * 2 + 1] = r;
                }

                // linear resample to 48 kHz
                double step = rate / 48000.0;
                int maxOut = (int)(frames / step) + 8;
                if (outBuf.Length < maxOut * 2) outBuf = new float[maxOut * 2];
                int produced = 0;
                while (true)
                {
                    int i = (int)Math.Floor(pos);
                    if (i + 1 >= frames) break;
                    double frac = pos - i;
                    float l0;
                    float r0;
                    if (i < 0) { l0 = prevL; r0 = prevR; }
                    else { l0 = stereo[i * 2]; r0 = stereo[i * 2 + 1]; }
                    float l1 = stereo[(i + 1) * 2];
                    float r1 = stereo[(i + 1) * 2 + 1];
                    outBuf[produced * 2] = (float)(l0 + (l1 - l0) * frac);
                    outBuf[produced * 2 + 1] = (float)(r0 + (r1 - r0) * frac);
                    produced++;
                    pos += step;
                    if (produced >= maxOut) break;
                }
                prevL = stereo[(frames - 1) * 2];
                prevR = stereo[(frames - 1) * 2 + 1];
                pos -= frames;
                if (produced > 0) ring.WriteBlock(outBuf, produced);
            }
            catch { }
        }

        public void Dispose()
        {
            try { cap.DataAvailable -= OnData; } catch { }
            try { cap.StopRecording(); } catch { }
            try { cap.Dispose(); } catch { }
        }
    }

    /// <summary>
    /// Records game sound and/or the microphone into a 48 kHz stereo WAV file.
    /// A steady clock fills quiet moments with silence, so the sound never drifts out of sync with the video.
    /// </summary>
    internal sealed class AudioRecorder
    {
        readonly List<AudioSource> sources = new List<AudioSource>();
        WaveFileWriter writer;
        Thread pump;
        volatile bool running;

        public string WavPath { get; private set; }

        public bool Start(string wavPath, bool game, bool mic, out string error)
        {
            error = null;
            WavPath = wavPath;
            if (game)
            {
                try
                {
                    AudioSource s = new AudioSource(new WasapiLoopbackCapture());
                    sources.Add(s);
                }
                catch (Exception ex) { error = "Game audio: " + ex.Message; }
            }
            if (mic)
            {
                try
                {
                    AudioSource s = new AudioSource(new WasapiCapture());
                    sources.Add(s);
                }
                catch (Exception ex) { error = (error == null ? "" : error + " ") + "Microphone: " + ex.Message; }
            }
            if (sources.Count == 0) return false;

            try
            {
                writer = new WaveFileWriter(wavPath, new WaveFormat(48000, 16, 2));
                foreach (AudioSource s in sources) s.Start();
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Stop();
                return false;
            }

            running = true;
            pump = new Thread(Pump);
            pump.IsBackground = true;
            pump.Priority = ThreadPriority.AboveNormal;
            pump.Start();
            return true;
        }

        void Pump()
        {
            Stopwatch sw = Stopwatch.StartNew();
            long written = 0;
            float[] mix = new float[48000 * 2];
            float[] tmp = new float[48000 * 2];
            byte[] bytes = new byte[48000 * 4];
            while (running)
            {
                try
                {
                    long target = (long)(sw.Elapsed.TotalSeconds * 48000.0);
                    int need = (int)Math.Min(target - written, 24000L);
                    if (need >= 480)
                    {
                        Array.Clear(mix, 0, need * 2);
                        foreach (AudioSource s in sources)
                        {
                            int got = s.Ring.Read(tmp, need);
                            for (int i = 0; i < got * 2; i++) mix[i] += tmp[i];
                        }
                        for (int i = 0; i < need * 2; i++)
                        {
                            float v = mix[i];
                            if (v > 1f) v = 1f;
                            else if (v < -1f) v = -1f;
                            short sv = (short)(v * 32767f);
                            bytes[i * 2] = (byte)(sv & 0xFF);
                            bytes[i * 2 + 1] = (byte)((sv >> 8) & 0xFF);
                        }
                        writer.Write(bytes, 0, need * 4);
                        written += need;
                    }
                    else Thread.Sleep(5);
                }
                catch { Thread.Sleep(20); }
            }
        }

        public void Stop()
        {
            running = false;
            try { if (pump != null) pump.Join(2000); } catch { }
            foreach (AudioSource s in sources) { try { s.Dispose(); } catch { } }
            sources.Clear();
            try { if (writer != null) writer.Dispose(); } catch { }
            writer = null;
        }
    }
}
