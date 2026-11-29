using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RecSnap
{
    internal enum RecState { Idle, Starting, Recording, Saving }

    /// <summary>
    /// Screen recording. FFmpeg grabs the screen (Desktop Duplication, on the GPU) and encodes it with the
    /// graphics card's video encoder when there is one. Sound is recorded by RecSnap itself (NAudio) and
    /// joined with the video when you stop, so nothing big is ever held in RAM.
    /// </summary>
    internal static class Recorder
    {
        static readonly object gate = new object();
        static volatile RecState state = RecState.Idle;

        static Process proc;
        static AudioRecorder audio;
        static string tmpVideo;
        static string tmpAudio;
        static string finalPath;
        static string gameName;
        static string gamePath;
        static int outW;
        static int outH;
        static int outFps;
        static string codecName;
        static DateTime startedUtc;
        static readonly Stopwatch clock = new Stopwatch();

        public static event Action StateChanged;
        public static event Action<Rec> Saved;
        public static event Action<string> Failed;
        public static event Action<string> Notice;

        public static RecState State { get { return state; } }
        public static TimeSpan Elapsed { get { return clock.Elapsed; } }
        public static string CurrentGame { get { return gameName; } }

        static void SetState(RecState s)
        {
            state = s;
            Action a = StateChanged;
            if (a != null) a();
        }

        static void Fail(string msg)
        {
            SetState(RecState.Idle);
            Action<string> f = Failed;
            if (f != null) f(msg);
        }

        public static void Toggle()
        {
            if (state == RecState.Idle) Start();
            else if (state == RecState.Recording) Stop(false);
        }

        // ------------------------------------------------------------------------------------- start

        public static void Start()
        {
            lock (gate)
            {
                if (state != RecState.Idle) return;
                state = RecState.Starting;
            }
            SetState(RecState.Starting);
            Task.Run(new Action(StartWork));
        }

        static void StartWork()
        {
            try
            {
                string ff = Engine.FfmpegPath();
                if (ff == null)
                {
                    if (!Engine.Downloading) Task.Run(async () => { await Engine.DownloadAsync(); });
                    Fail("The recording engine is still being set up. It downloads once (about 30 MB) - try again in a minute.");
                    return;
                }

                // which game / app is on screen
                GameTracker.Refresh();
                string path = GameTracker.LastAppPath;
                bool fresh = (DateTime.UtcNow - GameTracker.LastAppSeen).TotalSeconds < 20;
                if (fresh && !string.IsNullOrEmpty(path))
                {
                    gameName = GameTracker.LastAppName;
                    gamePath = GameTracker.IsGame(path) ? path : "";
                }
                else
                {
                    gameName = "Desktop";
                    gamePath = "";
                }

                // video settings
                int mon = Settings.Monitor;
                Screen[] screens = Screen.AllScreens;
                if (mon < 0 || mon >= screens.Length) mon = 0;
                Rectangle b = screens[mon].Bounds;
                int fps = Settings.Fps == 30 ? 30 : 60;
                int res = Settings.Resolution;
                int w = b.Width & ~1;
                int h = b.Height & ~1;
                string vfTail = "";
                if (res > 0 && b.Height > res)
                {
                    h = res;
                    w = (int)Math.Round(b.Width * (double)res / b.Height / 2.0) * 2;
                    vfTail = ",scale=-2:" + res + ":flags=fast_bilinear";
                }
                else if ((b.Width & 1) != 0 || (b.Height & 1) != 0)
                {
                    vfTail = ",crop=" + w + ":" + h + ":0:0";
                }

                bool hevc = Settings.Hevc;
                int q = Settings.Quality;
                double bpp = q <= 0 ? 0.055 : (q == 1 ? 0.085 : 0.13);
                double kb = w * (double)h * fps * bpp / 1000.0;
                if (hevc) kb *= 0.7;
                int kbps = (int)Math.Max(2500, Math.Min(80000, kb));

                startedUtc = DateTime.UtcNow;
                string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string baseName = Paths.SafeName(gameName) + "_" + stamp;
                tmpVideo = Path.Combine(Paths.Tmp, baseName + ".rec.mkv");
                tmpAudio = Path.Combine(Paths.Tmp, baseName + ".wav");
                finalPath = Path.Combine(Paths.Recordings, baseName + ".mp4");

                // try the last combination that worked first, then everything else
                List<string[]> combos = new List<string[]>();
                string saved = Settings.Engine;
                if (saved.Contains("|"))
                {
                    string[] sp = saved.Split('|');
                    if (sp.Length == 2) combos.Add(sp);
                }
                string[] grabbers = new string[] { "ddagrab", "gdigrab" };
                string[] encoders = new string[] { "nvenc", "amf", "qsv", "x264" };
                foreach (string g in grabbers)
                    foreach (string e in encoders)
                    {
                        bool dup = false;
                        foreach (string[] c in combos) if (c[0] == g && c[1] == e) dup = true;
                        if (!dup) combos.Add(new string[] { g, e });
                    }

                string lastErr = "";
                Process started = null;
                string usedEnc = "x264";
                foreach (string[] c in combos)
                {
                    string err;
                    Process p = TryLaunch(ff, c[0], c[1], b, mon, fps, vfTail, kbps, hevc, tmpVideo, out err);
                    if (p != null)
                    {
                        started = p;
                        usedEnc = c[1];
                        Settings.Engine = c[0] + "|" + c[1];
                        break;
                    }
                    if (!string.IsNullOrEmpty(err)) lastErr = err;
                }

                if (started == null)
                {
                    string msg = "Could not start recording.";
                    if (!string.IsNullOrEmpty(lastErr)) msg += "\n" + lastErr;
                    Fail(msg);
                    return;
                }

                bool usedHevc = hevc && usedEnc != "x264";
                codecName = usedHevc ? "HEVC" : "H.264";
                outW = w;
                outH = h;
                outFps = fps;
                proc = started;
                proc.EnableRaisingEvents = true;
                proc.Exited += OnFfmpegExited;

                // sound starts when the first video frame arrives
                audio = null;
                int mode = Settings.Audio;
                if (mode != Settings.AudioOff)
                {
                    AudioRecorder ar = new AudioRecorder();
                    string aerr;
                    bool ok = ar.Start(tmpAudio, mode == Settings.AudioGame || mode == Settings.AudioBoth,
                        mode == Settings.AudioMic || mode == Settings.AudioBoth, out aerr);
                    if (ok) audio = ar;
                    if (!string.IsNullOrEmpty(aerr))
                    {
                        Action<string> n = Notice;
                        if (n != null) n("Recording without some sound. " + aerr);
                    }
                }

                clock.Reset();
                clock.Start();
                SetState(RecState.Recording);
            }
            catch (Exception ex)
            {
                Fail("Could not start recording: " + ex.Message);
            }
        }

        static void AddEncoder(List<string> a, string enc, bool hevc, int kbps, int fps)
        {
            string k = kbps + "k";
            string max = (int)(kbps * 1.5) + "k";
            string buf = (kbps * 2) + "k";
            string gop = (fps * 2).ToString();
            if (enc == "nvenc")
            {
                a.AddRange(new string[] { "-c:v", hevc ? "hevc_nvenc" : "h264_nvenc", "-preset", "p4", "-rc", "vbr", "-b:v", k, "-maxrate", max, "-bufsize", buf, "-g", gop });
            }
            else if (enc == "amf")
            {
                a.AddRange(new string[] { "-c:v", hevc ? "hevc_amf" : "h264_amf", "-quality", "balanced", "-rc", "vbr_peak", "-b:v", k, "-maxrate", max, "-g", gop });
            }
            else if (enc == "qsv")
            {
                a.AddRange(new string[] { "-c:v", hevc ? "hevc_qsv" : "h264_qsv", "-preset", "medium", "-b:v", k, "-maxrate", max, "-g", gop });
            }
            else
            {
                a.AddRange(new string[] { "-c:v", "libx264", "-preset", "veryfast", "-b:v", k, "-maxrate", max, "-bufsize", buf, "-g", gop });
            }
        }

        /// <summary>Starts FFmpeg and waits for the first frame. Returns the running process, or null (with the reason in err).</summary>
        static Process TryLaunch(string ff, string grabber, string enc, Rectangle b, int mon, int fps, string vfTail,
            int kbps, bool hevc, string outFile, out string err)
        {
            err = "";
            ProcessStartInfo psi = new ProcessStartInfo(ff);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            List<string> a = new List<string>();
            a.AddRange(new string[] { "-hide_banner", "-loglevel", "error", "-y", "-progress", "pipe:1", "-nostats", "-stats_period", "0.1" });
            if (grabber == "ddagrab")
            {
                a.Add("-filter_complex");
                a.Add("ddagrab=output_idx=" + mon + ":framerate=" + fps + ":draw_mouse=1,hwdownload,format=bgra" + vfTail + ",format=yuv420p");
            }
            else
            {
                a.AddRange(new string[] {
                    "-f", "gdigrab", "-framerate", fps.ToString(), "-draw_mouse", "1",
                    "-offset_x", b.X.ToString(), "-offset_y", b.Y.ToString(),
                    "-video_size", b.Width + "x" + b.Height, "-i", "desktop",
                    "-vf", (vfTail.Length > 0 ? vfTail.Substring(1) + "," : "") + "format=yuv420p" });
            }
            AddEncoder(a, enc, hevc, kbps, fps);
            a.AddRange(new string[] { "-pix_fmt", enc == "qsv" ? "nv12" : "yuv420p", outFile });
            foreach (string s in a) psi.ArgumentList.Add(s);

            Process p;
            try { p = Process.Start(psi); }
            catch (Exception ex) { err = ex.Message; return null; }
            if (p == null) { err = "FFmpeg did not start."; return null; }

            ManualResetEvent first = new ManualResetEvent(false);
            StringBuilder errors = new StringBuilder();
            p.OutputDataReceived += (s, e) =>
            {
                string d = e.Data;
                if (d != null && d.StartsWith("frame="))
                {
                    int n;
                    if (int.TryParse(d.Substring(6).Trim(), out n) && n >= 1) { try { first.Set(); } catch { } }
                }
            };
            p.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null && errors.Length < 2000) errors.AppendLine(e.Data);
            };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            Stopwatch sw = Stopwatch.StartNew();
            bool ok = false;
            while (sw.ElapsedMilliseconds < 12000)
            {
                if (first.WaitOne(50)) { ok = true; break; }
                if (p.HasExited) break;
            }
            if (ok && !p.HasExited) return p;

            try { if (!p.HasExited) p.Kill(); } catch { }
            string text = errors.ToString().Trim();
            if (text.Length > 300) text = text.Substring(0, 300);
            err = grabber + "/" + enc + ": " + (text.Length > 0 ? text : "no frames received");
            try { if (File.Exists(outFile)) File.Delete(outFile); } catch { }
            return null;
        }

        static void OnFfmpegExited(object sender, EventArgs e)
        {
            // FFmpeg ended by itself while recording (for example the display changed): save what we have.
            if (state == RecState.Recording)
            {
                lock (gate)
                {
                    if (state != RecState.Recording) return;
                    state = RecState.Saving;
                }
                SetState(RecState.Saving);
                Task.Run(() => FinishWork());
            }
        }

        // -------------------------------------------------------------------------------------- stop

        public static void Stop(bool wait)
        {
            lock (gate)
            {
                if (state != RecState.Recording) return;
                state = RecState.Saving;
            }
            SetState(RecState.Saving);
            if (wait) FinishWork();
            else Task.Run(() => FinishWork());
        }

        static void FinishWork()
        {
            try
            {
                TimeSpan dur = clock.Elapsed;
                clock.Stop();

                AudioRecorder ar = audio;
                audio = null;
                try { if (ar != null) ar.Stop(); } catch { }

                Process p = proc;
                proc = null;
                if (p != null)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.StandardInput.Write("q");
                            p.StandardInput.Flush();
                        }
                    }
                    catch { }
                    try
                    {
                        if (!p.WaitForExit(20000))
                        {
                            p.Kill();
                            p.WaitForExit(3000);
                        }
                    }
                    catch { }
                }

                string ff = Engine.FfmpegPath();
                if (ff == null || !File.Exists(tmpVideo) || new FileInfo(tmpVideo).Length < 1024)
                {
                    Fail("The recording was empty, so nothing was saved.");
                    return;
                }

                bool hasAudio = ar != null && File.Exists(tmpAudio) && new FileInfo(tmpAudio).Length > 4096;
                List<string> a = new List<string>();
                a.AddRange(new string[] { "-y", "-hide_banner", "-loglevel", "error", "-i", tmpVideo });
                if (hasAudio) { a.Add("-i"); a.Add(tmpAudio); }
                a.AddRange(new string[] { "-map", "0:v:0" });
                if (hasAudio) a.AddRange(new string[] { "-map", "1:a:0" });
                a.AddRange(new string[] { "-c:v", "copy" });
                if (codecName == "HEVC") a.AddRange(new string[] { "-tag:v", "hvc1" });
                if (hasAudio) a.AddRange(new string[] { "-c:a", "aac", "-b:a", "192k", "-shortest" });
                a.AddRange(new string[] { "-movflags", "+faststart", finalPath });

                string stderr;
                int code = RunTool(ff, a, 600000, out stderr);
                if (code != 0 || !File.Exists(finalPath))
                {
                    Fail("Saving the video failed. The raw recording is kept here:\n" + tmpVideo + "\n" + (stderr ?? ""));
                    return;
                }

                try { File.Delete(tmpVideo); } catch { }
                try { if (File.Exists(tmpAudio)) File.Delete(tmpAudio); } catch { }

                Rec r = new Rec();
                r.File = Path.GetFileName(finalPath);
                r.Game = gameName ?? "Desktop";
                r.GamePath = gamePath ?? "";
                r.Ticks = startedUtc.Ticks;
                r.DurSec = (int)Math.Round(dur.TotalSeconds);
                r.W = outW;
                r.H = outH;
                r.Fps = outFps;
                r.Codec = codecName ?? "H.264";
                Library.AddRec(r);

                SetState(RecState.Idle);
                Action<Rec> s = Saved;
                if (s != null) s(r);
            }
            catch (Exception ex)
            {
                Fail("Saving failed: " + ex.Message);
            }
        }

        // ----------------------------------------------------------------------------------- helpers

        /// <summary>Runs a command-line tool and waits for it. Returns its exit code (-1 on timeout).</summary>
        public static int RunTool(string exe, IEnumerable<string> args, int timeoutMs, out string stderr)
        {
            stderr = "";
            ProcessStartInfo psi = new ProcessStartInfo(exe);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardOutput = true;
            foreach (string a in args) psi.ArgumentList.Add(a);
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                Task<string> err = p.StandardError.ReadToEndAsync();
                Task<string> outp = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    stderr = "timed out";
                    return -1;
                }
                try { stderr = err.Result; } catch { }
                return p.ExitCode;
            }
        }
    }
}
