using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>Things the whole app shares.</summary>
    internal static class App
    {
        public static MainForm Main;
        public static RecordOverlay Overlay;
        public static HotkeyWindow Hotkey;

        public static void ApplyHotkey()
        {
            if (Hotkey == null) return;
            bool ok = Hotkey.Register(Settings.Hotkey);
            if (!ok && Main != null)
                Main.Toast("Hotkey is busy", Hotkeys.Name(Settings.Hotkey) + " is already used by another program. Pick a different one in Settings.");
        }
    }

    /// <summary>The left strip: emblem, name and the navigation items.</summary>
    internal sealed class SidePanel : Panel
    {
        public SidePanel()
        {
            DoubleBuffered = true;
            BackColor = Theme.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Surface);

            g.DrawImage(Theme.Logo, new RectangleF(Theme.F(22), Theme.F(24), Theme.F(48), Theme.F(48)));
            Theme.DrawText(g, "RecSnap", Theme.Fnt(15f, true), Theme.Text,
                new RectangleF(Theme.F(80), Theme.F(25), Width - Theme.F(88), Theme.F(28)), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, "By KS", Theme.Fnt(9.5f, true), Theme.Accent2,
                new RectangleF(Theme.F(80), Theme.F(50), Width - Theme.F(88), Theme.F(20)), StringAlignment.Near, StringAlignment.Center);

            Theme.DrawText(g, "Version " + Paths.Version, Theme.Fnt(8.5f, false), Theme.Text3,
                new RectangleF(Theme.F(22), Height - Theme.F(56), Width - Theme.F(30), Theme.F(18)), StringAlignment.Near, StringAlignment.Center);
            Theme.DrawText(g, "Developer: Kaviru Sadil", Theme.Fnt(8.5f, false), Theme.Text3,
                new RectangleF(Theme.F(22), Height - Theme.F(36), Width - Theme.F(30), Theme.F(18)), StringAlignment.Near, StringAlignment.Center);

            using (Pen pen = new Pen(Theme.Stroke, 1f))
                g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    internal sealed class MainForm : Form
    {
        readonly ApplicationContext ctx;
        readonly SidePanel side = new SidePanel();
        readonly Panel host = new Panel();
        readonly NavItem[] nav = new NavItem[4];
        readonly Page[] pages = new Page[4];
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem miToggle = new ToolStripMenuItem("Start recording");
        readonly WinTimer trimTimer = new WinTimer();
        int current = -1;
        bool exiting;
        bool cleaned;

        public MainForm(ApplicationContext context)
        {
            ctx = context;
            App.Main = this;
            Ui.Init(this);

            Text = "RecSnap";
            Icon = Theme.AppIcon;
            BackColor = Theme.Bg;
            Font = Theme.Fnt(9.5f, false);
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.D(1060), Theme.D(700));
            MinimumSize = new Size(Theme.D(900), Theme.D(620));

            side.Width = Theme.D(220);
            string[] names = new string[] { "Home", "Games", "Recordings", "Settings" };
            string[] icons = new string[] { "home", "games", "video", "settings" };
            for (int i = 0; i < 4; i++)
            {
                NavItem n = new NavItem();
                n.Caption = names[i];
                n.Icon = icons[i];
                int idx = i;
                n.Click += delegate { Select(idx, true); };
                side.Controls.Add(n);
                nav[i] = n;
            }

            host.BackColor = Theme.Bg;
            Controls.Add(host);
            Controls.Add(side);

            pages[0] = new HomePage();
            pages[1] = new GamesPage();
            pages[2] = new RecordingsPage();
            pages[3] = new SettingsPage();
            foreach (Page p in pages)
            {
                p.Visible = false;
                host.Controls.Add(p);
            }

            BuildTray();
            LayoutAll();
            Select(0, false);

            Recorder.StateChanged += delegate { Ui.Post(OnRecorderState); };
            Recorder.Saved += delegate (Rec r) { Ui.Post(delegate { Toast("Recording saved", r.File); }); };
            Recorder.Failed += delegate (string msg) { Ui.Post(delegate { ShowProblem(msg); }); };
            Recorder.Notice += delegate (string msg) { Ui.Post(delegate { Toast("RecSnap", msg); }); };

            trimTimer.Interval = 60000;
            trimTimer.Tick += delegate { if (!Visible) { Thumbs.Clear(); Native.TrimMemory(); } };
            trimTimer.Start();
        }

        // ---------------------------------------------------------------------------------- layout

        void LayoutAll()
        {
            int sw = Theme.D(220);
            side.SetBounds(0, 0, sw, ClientSize.Height);
            host.SetBounds(sw, 0, Math.Max(0, ClientSize.Width - sw), ClientSize.Height);
            int y = Theme.D(100);
            for (int i = 0; i < nav.Length; i++)
            {
                nav[i].SetBounds(0, y, sw, Theme.D(46));
                y += Theme.D(50);
            }
            if (current >= 0 && pages[current].Top == 0)
                pages[current].SetBounds(0, 0, host.Width, host.Height);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (nav[0] != null) LayoutAll();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleWindow(Handle);
        }

        // ---------------------------------------------------------------------------------- pages

        public void Select(int index, bool animate)
        {
            if (index == current)
            {
                pages[index].OnShow();
                return;
            }
            if (current >= 0)
            {
                pages[current].OnHide();
                pages[current].Visible = false;
            }
            current = index;
            for (int i = 0; i < nav.Length; i++) nav[i].SetSelected(i == index);

            Page p = pages[index];
            p.SetBounds(0, 0, host.Width, host.Height);
            p.Visible = true;
            p.BringToFront();
            p.OnShow();
            if (animate) SlideIn(p);
        }

        void SlideIn(Page p)
        {
            int dy = Theme.D(24);
            Stopwatch sw = Stopwatch.StartNew();
            WinTimer t = new WinTimer();
            t.Interval = 15;
            p.Top = dy;
            t.Tick += delegate
            {
                float u = Math.Min(1f, sw.ElapsedMilliseconds / 260f);
                float k = 1f - (float)Math.Pow(1f - u, 3);
                if (p.IsDisposed) { t.Stop(); t.Dispose(); return; }
                p.Top = (int)((1f - k) * dy);
                if (u >= 1f)
                {
                    t.Stop();
                    t.Dispose();
                    p.SetBounds(0, 0, host.Width, host.Height);
                }
            };
            t.Start();
        }

        // ---------------------------------------------------------------------------------- tray

        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem open = new ToolStripMenuItem("Open RecSnap");
            open.Click += delegate { ShowMain(); };
            miToggle.Click += delegate { Recorder.Toggle(); };
            ToolStripMenuItem quit = new ToolStripMenuItem("Exit");
            quit.Click += delegate { ExitApp(); };
            menu.Items.Add(open);
            menu.Items.Add(miToggle);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(quit);

            tray.Icon = Theme.AppIcon;
            tray.Text = "RecSnap";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowMain(); };
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMain(); };
            tray.Visible = true;
        }

        void OnRecorderState()
        {
            RecState st = Recorder.State;
            miToggle.Text = st == RecState.Recording ? "Stop recording" : "Start recording";
            miToggle.Enabled = st == RecState.Idle || st == RecState.Recording;
            tray.Text = st == RecState.Recording ? "RecSnap - recording" : (st == RecState.Saving ? "RecSnap - saving" : "RecSnap");
        }

        public void Toast(string title, string text)
        {
            try { tray.ShowBalloonTip(4000, title, text, ToolTipIcon.Info); }
            catch { }
        }

        void ShowProblem(string msg)
        {
            Toast("RecSnap could not record", msg.Length > 200 ? msg.Substring(0, 200) : msg);
            if (Visible && WindowState != FormWindowState.Minimized)
                MessageBox.Show(this, msg, "RecSnap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------------------------------------------------------------------------------- show / hide / exit

        public void StartUp(bool hidden)
        {
            if (!Engine.Ready) Task.Run(async () => { await Engine.DownloadAsync(); });
            if (hidden)
            {
                if (current >= 0) pages[current].OnHide();   // started in the tray: no timers running behind a hidden window
                Native.TrimMemory();
                return;
            }

            Splash s = new Splash();
            s.Finished += delegate { ShowMain(); };
            s.Show();
        }

        /// <summary>Safe to call from any thread.</summary>
        public void BeginInvokeShow()
        {
            Ui.Post(ShowMain);
        }

        public void ShowMain()
        {
            if (!Visible)
            {
                Opacity = 0;
                Show();
                FadeIn();
            }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            if (current >= 0) pages[current].OnShow();
        }

        void FadeIn()
        {
            WinTimer t = new WinTimer();
            t.Interval = 15;
            t.Tick += delegate
            {
                double o = Opacity + 0.12;
                if (o >= 1.0) { Opacity = 1.0; t.Stop(); t.Dispose(); }
                else Opacity = o;
            };
            t.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && Settings.CloseToTray)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (!exiting)
            {
                exiting = true;
                Cleanup();
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            ctx.ExitThread();   // the window was really closed (tray mode off, or Windows shutting down)
        }

        void HideToTray()
        {
            if (current >= 0) pages[current].OnHide();
            Hide();
            if (!Settings.TrayHintShown)
            {
                Settings.TrayHintShown = true;
                Toast("RecSnap is still running", "Use the tray icon to open it or quit. The record hotkey keeps working.");
            }
            Thumbs.Clear();
            Native.TrimMemory();
        }

        void Cleanup()
        {
            if (cleaned) return;
            cleaned = true;
            try { if (Recorder.State == RecState.Recording) Recorder.Stop(true); } catch { }
            try { GameTracker.Stop(); } catch { }
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { if (App.Hotkey != null) App.Hotkey.Dispose(); } catch { }
            try { if (App.Overlay != null) App.Overlay.Close(); } catch { }
        }

        public void ExitApp()
        {
            exiting = true;
            Cleanup();
            ctx.ExitThread();
        }
    }
}
