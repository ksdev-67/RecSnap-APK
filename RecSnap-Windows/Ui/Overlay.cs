using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>Runs a piece of code on the window thread, from any thread.</summary>
    internal static class Ui
    {
        static Control host;

        public static void Init(Control c) { host = c; }

        public static void Post(Action a)
        {
            Control h = host;
            if (h == null || h.IsDisposed || !h.IsHandleCreated) return;
            try { h.BeginInvoke(a); } catch { }
        }
    }

    internal static class Hotkeys
    {
        public static readonly string[] Names = new string[] { "Ctrl+Alt+R", "Ctrl+Shift+R", "F9", "Ctrl+F9" };

        public static void Parse(int index, out uint mod, out uint vk)
        {
            switch (index)
            {
                case 1: mod = Native.MOD_CONTROL | Native.MOD_SHIFT; vk = 0x52; break;   // Ctrl+Shift+R
                case 2: mod = 0; vk = 0x78; break;                                       // F9
                case 3: mod = Native.MOD_CONTROL; vk = 0x78; break;                      // Ctrl+F9
                default: mod = Native.MOD_CONTROL | Native.MOD_ALT; vk = 0x52; break;    // Ctrl+Alt+R
            }
        }

        public static string Name(int index)
        {
            return Names[Math.Max(0, Math.Min(Names.Length - 1, index))];
        }
    }

    /// <summary>An invisible window that receives the global record hotkey.</summary>
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        const int Id = 0x5253;
        public event Action Pressed;

        public HotkeyWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Parent = new IntPtr(-3);   // HWND_MESSAGE: a window with no screen presence
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == Id)
            {
                Action a = Pressed;
                if (a != null) a();
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Returns false if another program already uses this key combination.</summary>
        public bool Register(int index)
        {
            Native.UnregisterHotKey(Handle, Id);
            uint mod;
            uint vk;
            Hotkeys.Parse(index, out mod, out vk);
            return Native.RegisterHotKey(Handle, Id, mod | Native.MOD_NOREPEAT, vk);
        }

        public void Dispose()
        {
            try { Native.UnregisterHotKey(Handle, Id); } catch { }
            try { DestroyHandle(); } catch { }
        }
    }

    /// <summary>
    /// The floating record button. It slides in when you push the mouse to the screen edge (bottom area),
    /// turns into a pulsing red recording pill with a timer while recording, and slides away again.
    /// It is a layered window drawn only while visible, so it costs nothing the rest of the time.
    /// </summary>
    internal sealed class RecordOverlay : Form
    {
        readonly WinTimer anim = new WinTimer();
        readonly WinTimer poll = new WinTimer();

        float show;
        float morph;
        float clock;
        float spin;
        float hover;
        bool want;
        bool isHover;
        DateTime lastActive = DateTime.MinValue;
        int baseX;
        int baseY;

        public RecordOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Size = new Size(Theme.D(210), Theme.D(84));

            anim.Interval = 16;
            anim.Tick += delegate { OnAnim(); };
            poll.Interval = 150;
            poll.Tick += delegate { OnPoll(); };

            Recorder.StateChanged += delegate { Ui.Post(OnState); };
            ApplyHotCorner();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        /// <summary>Turns the hot-corner watcher on or off (Settings).</summary>
        public void ApplyHotCorner()
        {
            poll.Enabled = Settings.HotCorner;
        }

        public void Reveal()
        {
            lastActive = DateTime.UtcNow;
            want = true;
            if (!Visible)
            {
                PlaceResting();
                show = 0f;
                Show();
            }
            else
            {
                TopMost = false;
                TopMost = true;
            }
            StartAnim();
        }

        void StartAnim()
        {
            anim.Interval = Recorder.State == RecState.Recording ? 33 : 16;
            if (!anim.Enabled) anim.Start();
        }

        void PlaceResting()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int margin = Theme.D(12);
            baseX = Settings.RightSide ? wa.Right - Width - margin : wa.Left + margin;
            baseY = wa.Bottom - Height - margin;
            Location = new Point(baseX, baseY);
        }

        void OnState()
        {
            RecState st = Recorder.State;
            bool persistent = st != RecState.Idle && !(st == RecState.Recording && Settings.HideWhileRecording);
            if (persistent) Reveal();
            else StartAnim();
        }

        void OnPoll()
        {
            if (!Settings.HotCorner) return;
            try
            {
                Point p = Cursor.Position;
                Rectangle b = Screen.PrimaryScreen.Bounds;
                bool right = Settings.RightSide;
                bool edge = right ? p.X >= b.Right - 2 : p.X <= b.Left + 1;
                bool band = p.Y >= b.Bottom - Theme.D(320) && p.Y < b.Bottom;
                if (edge && band) Reveal();
            }
            catch { }
        }

        void OnAnim()
        {
            RecState st = Recorder.State;
            bool persistent = st != RecState.Idle && !(st == RecState.Recording && Settings.HideWhileRecording);
            if (persistent)
            {
                want = true;
                lastActive = DateTime.UtcNow;
            }
            else if (want && !isHover && (DateTime.UtcNow - lastActive).TotalSeconds > 2.5)
            {
                want = false;
            }

            show = Theme.Ease(show, want ? 1f : 0f, 0.18f);
            morph = Theme.Ease(morph, st == RecState.Recording ? 1f : 0f, 0.2f);
            hover = Theme.Ease(hover, isHover ? 1f : 0f, 0.25f);
            clock += anim.Interval / 1000f;
            spin += 9f;

            if (!want && show <= 0.01f)
            {
                show = 0f;
                anim.Stop();
                Hide();
                return;
            }
            Render();
        }

        protected override void OnMouseEnter(EventArgs e) { isHover = true; StartAnim(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { isHover = false; StartAnim(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) Recorder.Toggle();
        }

        void Render()
        {
            if (!IsHandleCreated) return;
            int w = Width;
            int h = Height;
            RecState st = Recorder.State;
            bool working = st == RecState.Starting || st == RecState.Saving;
            bool right = Settings.RightSide;

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                float pad = Theme.F(8);
                float diam = h - Theme.F(16);
                float pillW = Theme.Lerp(diam, w - pad * 2f, morph);
                float x0 = right ? w - pad - pillW : pad;
                RectangleF pill = new RectangleF(x0, (h - diam) / 2f, pillW, diam);

                Theme.FillRound(g, Color.FromArgb(236, 12, 18, 36), pill, diam / 2f);
                Color edge = Theme.Mix(Color.FromArgb(120, Theme.Accent2), Color.FromArgb(150, Theme.Red), morph);
                Theme.StrokeRound(g, edge, pill, diam / 2f, 1.5f);

                float cx = right ? pill.Right - diam / 2f : pill.X + diam / 2f;
                RectangleF btn = new RectangleF(cx - diam / 2f, pill.Y, diam, diam);
                Glyph.RecordButton(g, btn, morph, clock, working, spin, hover);

                if (morph > 0.5f && !working)
                {
                    TimeSpan t = Recorder.Elapsed;
                    string text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
                    float tw = pillW - diam - Theme.F(6);
                    float tx = right ? pill.X + Theme.F(10) : pill.X + diam + Theme.F(2);
                    int a = (int)(255 * Math.Min(1f, (morph - 0.5f) * 2f));
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(text, Theme.Fnt(13f, true), br, new RectangleF(tx, pill.Y, tw, diam), sf);
                    }
                }

                float eased = 1f - (float)Math.Pow(1f - show, 3);
                int slide = (int)((1f - eased) * Theme.D(90)) * (right ? 1 : -1);
                byte alpha = (byte)(255 * Math.Max(0f, Math.Min(1f, show * 1.3f)));
                Native.SetLayeredBitmap(Handle, bmp, baseX + slide, baseY, alpha);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                anim.Dispose();
                poll.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
