using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RecSnap
{
    /// <summary>Text formatting for times, sizes and dates.</summary>
    internal static class Fmt
    {
        public static string Duration(long sec)
        {
            if (sec < 60) return sec <= 0 ? "0m" : "<1m";
            long m = sec / 60;
            if (m < 60) return m + "m";
            long h = m / 60;
            m = m % 60;
            return m == 0 ? h + "h" : h + "h " + m + "m";
        }

        public static string Clock(TimeSpan t)
        {
            if (t.TotalHours >= 1) return t.ToString(@"h\:mm\:ss");
            return t.ToString(@"mm\:ss");
        }

        public static string Clock(int sec)
        {
            return Clock(TimeSpan.FromSeconds(Math.Max(0, sec)));
        }

        public static string Size(long bytes)
        {
            if (bytes < 1024L * 1024L) return Math.Max(1, bytes / 1024) + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / 1048576.0).ToString("0.#") + " MB";
            return (bytes / 1073741824.0).ToString("0.##") + " GB";
        }

        public static string When(long utcTicks)
        {
            if (utcTicks <= 0) return "never";
            DateTime d = new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime();
            DateTime today = DateTime.Now.Date;
            if (d.Date == today) return "today " + d.ToString("HH:mm");
            if (d.Date == today.AddDays(-1)) return "yesterday " + d.ToString("HH:mm");
            return d.ToString("d MMM yyyy");
        }

        public static string DateTimeText(DateTime local)
        {
            return local.ToString("d MMM yyyy") + "  -  " + local.ToString("HH:mm");
        }
    }

    /// <summary>Video thumbnails: made with FFmpeg once, cached on disk, a few kept in memory.</summary>
    internal static class Thumbs
    {
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static readonly HashSet<string> pending = new HashSet<string>();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        static string Hash(string path)
        {
            string key = path;
            try
            {
                FileInfo fi = new FileInfo(path);
                key = path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            }
            catch { }
            byte[] h = MD5.HashData(Encoding.UTF8.GetBytes(key));
            return Convert.ToHexString(h);
        }

        /// <summary>Returns the thumbnail if it is ready, otherwise null and calls onReady (on the window thread) when it is.</summary>
        public static Bitmap Get(string videoPath, Action onReady)
        {
            lock (cache)
            {
                Bitmap b;
                if (cache.TryGetValue(videoPath, out b)) return b;
                if (pending.Contains(videoPath)) return null;
                pending.Add(videoPath);
            }
            Task.Run(() => Make(videoPath, onReady));
            return null;
        }

        static void Make(string video, Action onReady)
        {
            gate.Wait();
            try
            {
                string ff = Engine.FfmpegPath();
                if (ff == null || !File.Exists(video)) return;
                string jpg = Path.Combine(Paths.Thumbs, Hash(video) + ".jpg");
                if (!File.Exists(jpg))
                {
                    string err;
                    string[] seeks = new string[] { "1", "0" };
                    foreach (string ss in seeks)
                    {
                        Recorder.RunTool(ff, new string[] { "-y", "-hide_banner", "-loglevel", "error", "-ss", ss, "-i", video,
                            "-frames:v", "1", "-vf", "scale=320:-2", "-q:v", "5", jpg }, 30000, out err);
                        if (File.Exists(jpg) && new FileInfo(jpg).Length > 0) break;
                    }
                }
                if (File.Exists(jpg))
                {
                    Bitmap bmp;
                    using (FileStream fs = File.OpenRead(jpg))
                    using (Image img = Image.FromStream(fs))
                        bmp = new Bitmap(img);
                    lock (cache)
                    {
                        if (cache.Count > 60) ClearLocked();
                        cache[video] = bmp;
                    }
                }
            }
            catch { }
            finally
            {
                lock (cache) pending.Remove(video);
                gate.Release();
            }
            Ui.Post(onReady);
        }

        static void ClearLocked()
        {
            foreach (Bitmap b in cache.Values) { try { b.Dispose(); } catch { } }
            cache.Clear();
        }

        public static void Clear()
        {
            lock (cache) ClearLocked();
        }
    }

    /// <summary>Program icons for the game list (cached, tiny).</summary>
    internal static class AppIcons
    {
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();

        public static Bitmap Get(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return null;
            lock (cache)
            {
                Bitmap b;
                if (cache.TryGetValue(exePath, out b)) return b;
            }
            Bitmap made = null;
            try
            {
                if (File.Exists(exePath))
                {
                    using (Icon ic = Icon.ExtractAssociatedIcon(exePath))
                        if (ic != null) made = ic.ToBitmap();
                }
            }
            catch { }
            lock (cache) cache[exePath] = made;
            return made;
        }
    }

    /// <summary>A page of the main window: scrolls when the window is small.</summary>
    internal abstract class Page : Panel
    {
        protected bool built;

        protected Page()
        {
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            AutoScroll = true;
        }

        public virtual void OnShow() { }
        public virtual void OnHide() { }

        protected abstract void Relayout();

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkScrollbars(this);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (built) Relayout();
        }

        /// <summary>Runs a layout while keeping the scroll position.</summary>
        protected void ApplyLayout(Action layout, int contentHeight)
        {
            int sy = -AutoScrollPosition.Y;
            AutoScrollPosition = new Point(0, 0);
            SuspendLayout();
            layout();
            AutoScrollMinSize = new Size(0, contentHeight);
            ResumeLayout(true);
            if (sy > 0) AutoScrollPosition = new Point(0, Math.Min(sy, Math.Max(0, contentHeight - ClientSize.Height)));
        }

        protected Label AddLabel(Control parent, string text, float pt, Color color, bool bold, Color back)
        {
            Label l = Theme.MakeLabel(text, pt, color, bold, back);
            parent.Controls.Add(l);
            return l;
        }
    }
}
