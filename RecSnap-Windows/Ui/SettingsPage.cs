using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RecSnap
{
    /// <summary>The About card with the KS emblem.</summary>
    internal sealed class AboutCard : Card
    {
        readonly List<Label> labels = new List<Label>();
        readonly FlatButton openBtn;

        public AboutCard()
        {
            Controls.Add(Add("RecSnap", 17f, Theme.Text, true));
            Controls.Add(Add("Version " + Paths.Version, 10f, Theme.Text2, false));
            Controls.Add(Add("By KS", 10.5f, Theme.Accent2, true));
            Controls.Add(Add("Developer: Kaviru Sadil", 10f, Theme.Text2, false));
            Controls.Add(Add("Saved to  Videos \\ " + Paths.RootFolder + " \\ " + Paths.SubFolder, 9f, Theme.Text3, false));
            Controls.Add(Add("Recording engine: FFmpeg (GPL), used unchanged, with NAudio for sound.", 8.5f, Theme.Text3, false));
            openBtn = new FlatButton();
            openBtn.Caption = "Open recordings folder";
            openBtn.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(Paths.Recordings) { UseShellExecute = true }); }
                catch { }
            };
            Controls.Add(openBtn);
        }

        Label Add(string text, float pt, Color c, bool bold)
        {
            Label l = Theme.MakeLabel(text, pt, c, bold, Theme.Card);
            labels.Add(l);
            return l;
        }

        public void SetWidth(int w)
        {
            Width = w;
            Height = Theme.D(196);
            int x = Theme.D(24) + Theme.D(88) + Theme.D(20);
            int tw = Math.Max(Theme.D(120), w - x - Theme.D(24));
            int[] ys = new int[] { 22, 54, 78, 102, 132, 152 };
            int[] hs = new int[] { 30, 22, 24, 22, 20, 20 };
            for (int i = 0; i < labels.Count; i++) labels[i].SetBounds(x, Theme.D(ys[i]), tw, Theme.D(hs[i]));
            openBtn.SetBounds(x, Theme.D(150) + Theme.D(26), Theme.D(210), Theme.D(32));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float s = Theme.F(88);
            g.DrawImage(Theme.Logo, new RectangleF(Theme.F(24), Theme.F(24), s, s));
        }
    }

    /// <summary>Settings: video, sound, record button, app. Changes apply to the next recording.</summary>
    internal sealed class SettingsPage : Page
    {
        sealed class Row
        {
            public Label Title;
            public Label Desc;
            public Control Ctl;
            public bool Inline;
        }

        sealed class Section
        {
            public Card Card;
            public Label Head;
            public List<Row> Rows = new List<Row>();
        }

        readonly List<Section> sections = new List<Section>();
        Label title;
        Label subtitle;
        AboutCard about;

        static readonly int[] Resolutions = new int[] { 0, 1080, 720, 480 };
        static readonly int[] FpsOptions = new int[] { 30, 60 };

        public SettingsPage()
        {
            title = AddLabel(this, "Settings", 22f, Theme.Text, true, Theme.Bg);
            subtitle = AddLabel(this, "Changes apply to your next recording.", 10f, Theme.Text2, false, Theme.Bg);

            Section video = AddSection("Video");
            AddOption(video, "Resolution", "Height of the video. Native keeps your screen's full size.",
                new string[] { "Native", "1080p", "720p", "480p" }, Math.Max(0, Array.IndexOf(Resolutions, Settings.Resolution)),
                delegate (int i) { Settings.Resolution = Resolutions[i]; });
            AddOption(video, "Frame rate", "60 fps is smoother for fast games. 30 fps makes smaller files.",
                new string[] { "30 fps", "60 fps" }, Math.Max(0, Array.IndexOf(FpsOptions, Settings.Fps)),
                delegate (int i) { Settings.Fps = FpsOptions[i]; });
            AddOption(video, "Quality", "Higher quality uses a higher bitrate and makes bigger files.",
                new string[] { "Standard", "High", "Ultra" }, Math.Max(0, Math.Min(2, Settings.Quality)),
                delegate (int i) { Settings.Quality = i; });
            AddOption(video, "Video format", "H.264 plays everywhere. HEVC makes files about 30% smaller (needs a graphics card that supports it).",
                new string[] { "H.264", "HEVC" }, Settings.Hevc ? 1 : 0,
                delegate (int i) { Settings.Hevc = i == 1; });
            int screens = Math.Max(1, Math.Min(4, Screen.AllScreens.Length));
            string[] screenNames = new string[screens];
            for (int i = 0; i < screens; i++) screenNames[i] = "Screen " + (i + 1);
            AddOption(video, "Screen to record", "Which monitor is recorded (Screen 1 is your main one).",
                screenNames, Math.Max(0, Math.Min(screens - 1, Settings.Monitor)),
                delegate (int i) { Settings.Monitor = i; });

            Section sound = AddSection("Sound");
            AddOption(sound, "Audio source", "Game sound is captured from your speakers/headphones output, not through the microphone.",
                new string[] { "Off", "Game", "Mic", "Game + Mic" }, Math.Max(0, Math.Min(3, Settings.Audio)),
                delegate (int i) { Settings.Audio = i; });

            Section button = AddSection("Record button");
            AddToggle(button, "Screen-edge record button", "Push the mouse to the screen edge (lower part) and the button slides in.",
                Settings.HotCorner, delegate (bool v)
                {
                    Settings.HotCorner = v;
                    if (App.Overlay != null) App.Overlay.ApplyHotCorner();
                });
            AddOption(button, "Which edge", "Right edge, next to your taskbar tray - or the left edge.",
                new string[] { "Right", "Left" }, Settings.RightSide ? 0 : 1,
                delegate (int i) { Settings.RightSide = i == 0; });
            AddOption(button, "Record hotkey", "Starts and stops recording from anywhere, also inside games.",
                Hotkeys.Names, Math.Max(0, Math.Min(Hotkeys.Names.Length - 1, Settings.Hotkey)),
                delegate (int i) { Settings.Hotkey = i; App.ApplyHotkey(); });
            AddToggle(button, "Hide the button while recording", "Keeps clips clean. Push the mouse to the edge again to bring the stop button back.",
                Settings.HideWhileRecording, delegate (bool v) { Settings.HideWhileRecording = v; });

            Section app = AddSection("App");
            AddToggle(app, "Start RecSnap with Windows", "Starts quietly in the tray so the hotkey is always ready.",
                Settings.RunAtStartup, delegate (bool v) { Settings.RunAtStartup = v; });
            AddToggle(app, "Keep running in the tray when closed", "The close button hides RecSnap instead of quitting, and frees its memory.",
                Settings.CloseToTray, delegate (bool v) { Settings.CloseToTray = v; });

            about = new AboutCard();
            Controls.Add(about);

            built = true;
            Relayout();
        }

        Section AddSection(string head)
        {
            Section s = new Section();
            s.Card = new Card();
            s.Head = Theme.MakeLabel(head, 13f, Theme.Text, true, Theme.Card);
            s.Card.Controls.Add(s.Head);
            Controls.Add(s.Card);
            sections.Add(s);
            return s;
        }

        void AddOption(Section s, string name, string desc, string[] labels, int selected, Action<int> onChange)
        {
            Row r = new Row();
            r.Title = Theme.MakeLabel(name, 10.5f, Theme.Text, true, Theme.Card);
            r.Desc = Theme.MakeLabel(desc, 9f, Theme.Text2, false, Theme.Card);
            Segmented seg = new Segmented();
            seg.Under = Theme.Card;
            seg.Setup(labels, selected);
            seg.Changed += onChange;
            r.Ctl = seg;
            s.Card.Controls.Add(r.Title);
            s.Card.Controls.Add(r.Desc);
            s.Card.Controls.Add(seg);
            s.Rows.Add(r);
        }

        void AddToggle(Section s, string name, string desc, bool on, Action<bool> onChange)
        {
            Row r = new Row();
            r.Inline = true;
            r.Title = Theme.MakeLabel(name, 10.5f, Theme.Text, true, Theme.Card);
            r.Desc = Theme.MakeLabel(desc, 9f, Theme.Text2, false, Theme.Card);
            ToggleSwitch t = new ToggleSwitch();
            t.Under = Theme.Card;
            t.On = on;
            t.Changed += onChange;
            r.Ctl = t;
            s.Card.Controls.Add(r.Title);
            s.Card.Controls.Add(r.Desc);
            s.Card.Controls.Add(t);
            s.Rows.Add(r);
        }

        int SectionHeight(Section s)
        {
            int y = Theme.D(54);
            foreach (Row r in s.Rows)
                y += r.Inline ? Theme.D(64) : Theme.D(50) + r.Ctl.Height + Theme.D(16);
            return y + Theme.D(6);
        }

        protected override void Relayout()
        {
            int pad = Theme.D(32);
            int cw = Math.Max(Theme.D(400), ClientSize.Width - pad * 2);
            int contentH = Theme.D(26) + Theme.D(42) + Theme.D(44) + Theme.D(196) + Theme.D(30);
            foreach (Section s in sections) contentH += SectionHeight(s) + Theme.D(16);

            ApplyLayout(delegate
            {
                int y = Theme.D(26);
                title.SetBounds(pad, y, cw, Theme.D(40));
                y += Theme.D(42);
                subtitle.SetBounds(pad, y, cw, Theme.D(24));
                y += Theme.D(44);

                foreach (Section s in sections)
                {
                    int h = SectionHeight(s);
                    s.Card.SetBounds(pad, y, cw, h);
                    s.Head.SetBounds(Theme.D(22), Theme.D(16), cw - Theme.D(44), Theme.D(26));
                    int ry = Theme.D(54);
                    foreach (Row r in s.Rows)
                    {
                        if (r.Inline)
                        {
                            int lw = cw - Theme.D(44) - r.Ctl.Width - Theme.D(16);
                            r.Title.SetBounds(Theme.D(22), ry, lw, Theme.D(22));
                            r.Desc.SetBounds(Theme.D(22), ry + Theme.D(24), lw, Theme.D(20));
                            r.Ctl.Location = new Point(cw - Theme.D(22) - r.Ctl.Width, ry + Theme.D(8));
                            ry += Theme.D(64);
                        }
                        else
                        {
                            r.Title.SetBounds(Theme.D(22), ry, cw - Theme.D(44), Theme.D(22));
                            r.Desc.SetBounds(Theme.D(22), ry + Theme.D(24), cw - Theme.D(44), Theme.D(20));
                            r.Ctl.SetBounds(Theme.D(22), ry + Theme.D(50), cw - Theme.D(44), r.Ctl.Height);
                            ry += Theme.D(50) + r.Ctl.Height + Theme.D(16);
                        }
                    }
                    y += h + Theme.D(16);
                }
                about.SetWidth(cw);
                about.Location = new Point(pad, y);
            }, contentH);
        }
    }
}
