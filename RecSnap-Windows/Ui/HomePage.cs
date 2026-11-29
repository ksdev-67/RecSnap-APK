using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>Home: the big record button, status, quick numbers and setup.</summary>
    internal sealed class HomePage : Page
    {
        readonly WinTimer tick = new WinTimer();

        Label title;
        Label subtitle;
        Card hero;
        RecordButtonControl rec;
        Label status;
        Label timeLbl;
        Label hint;
        FlatButton openFolder;

        readonly Card[] statCards = new Card[4];
        readonly Label[] statBig = new Label[4];
        readonly Label[] statCap = new Label[4];

        Card setup;
        Label engTitle;
        Label engDesc;
        FlatButton engBtn;
        Panel sep1;
        Label cornerTitle;
        Label cornerDesc;
        ToggleSwitch cornerToggle;
        Panel sep2;
        Label keyTitle;
        Label keyDesc;
        Label keyValue;

        long statsAt;
        string statsSizeText = "-";

        public HomePage()
        {
            title = AddLabel(this, "RecSnap", 22f, Theme.Text, true, Theme.Bg);
            subtitle = AddLabel(this, "Record your games with very little memory and a lot of quality.", 10f, Theme.Text2, false, Theme.Bg);

            hero = new Card();
            Controls.Add(hero);
            rec = new RecordButtonControl();
            hero.Controls.Add(rec);
            status = AddLabel(hero, "Ready to record", 18f, Theme.Text, true, Theme.Card);
            timeLbl = AddLabel(hero, "", 26f, Theme.Accent2, true, Theme.Card);
            hint = AddLabel(hero, "", 9.5f, Theme.Text2, false, Theme.Card);
            hint.AutoEllipsis = false;
            openFolder = new FlatButton();
            openFolder.Caption = "Open recordings folder";
            openFolder.Under = Theme.Card;
            openFolder.Click += delegate { OpenFolder(); };
            hero.Controls.Add(openFolder);

            for (int i = 0; i < 4; i++)
            {
                statCards[i] = new Card();
                Controls.Add(statCards[i]);
                statBig[i] = AddLabel(statCards[i], "-", 18f, Theme.Text, true, Theme.Card);
                statCap[i] = AddLabel(statCards[i], "", 9f, Theme.Text2, false, Theme.Card);
            }
            statCap[0].Text = "Recordings";
            statCap[1].Text = "Space used";
            statCap[2].Text = "Games found";
            statCap[3].Text = "Time played";

            setup = new Card();
            Controls.Add(setup);
            engTitle = AddLabel(setup, "Recording engine", 10.5f, Theme.Text, true, Theme.Card);
            engDesc = AddLabel(setup, "", 9f, Theme.Text2, false, Theme.Card);
            engBtn = new FlatButton();
            engBtn.Caption = "Download";
            engBtn.Style = FlatButton.Kind.Primary;
            engBtn.Click += delegate { StartEngineDownload(); };
            setup.Controls.Add(engBtn);

            sep1 = new Panel();
            sep1.BackColor = Theme.Stroke;
            setup.Controls.Add(sep1);

            cornerTitle = AddLabel(setup, "Screen-edge record button", 10.5f, Theme.Text, true, Theme.Card);
            cornerDesc = AddLabel(setup, "Push the mouse to the screen edge (lower part) and the red button slides in.", 9f, Theme.Text2, false, Theme.Card);
            cornerToggle = new ToggleSwitch();
            cornerToggle.Under = Theme.Card;
            cornerToggle.On = Settings.HotCorner;
            cornerToggle.Changed += delegate (bool v)
            {
                Settings.HotCorner = v;
                if (App.Overlay != null) App.Overlay.ApplyHotCorner();
            };
            setup.Controls.Add(cornerToggle);

            sep2 = new Panel();
            sep2.BackColor = Theme.Stroke;
            setup.Controls.Add(sep2);

            keyTitle = AddLabel(setup, "Record hotkey", 10.5f, Theme.Text, true, Theme.Card);
            keyDesc = AddLabel(setup, "Works everywhere, also inside games. Change it in Settings.", 9f, Theme.Text2, false, Theme.Card);
            keyValue = AddLabel(setup, "", 11f, Theme.Accent2, true, Theme.Card);
            keyValue.TextAlign = ContentAlignment.MiddleRight;

            built = true;
            Relayout();
            RefreshState();

            tick.Interval = 500;
            tick.Tick += delegate { RefreshState(); };

            Recorder.StateChanged += delegate { Ui.Post(RefreshState); };
            Recorder.Saved += delegate (Rec r) { Ui.Post(delegate { statsAt = 0; RefreshState(); }); };
            Engine.Changed += delegate { Ui.Post(RefreshState); };
            Library.Changed += delegate { Ui.Post(delegate { statsAt = 0; }); };
        }

        public override void OnShow()
        {
            statsAt = 0;
            cornerToggle.On = Settings.HotCorner;
            RefreshState();
            tick.Start();
        }

        public override void OnHide() { tick.Stop(); }

        void OpenFolder()
        {
            try { Process.Start(new ProcessStartInfo(Paths.Recordings) { UseShellExecute = true }); }
            catch { }
        }

        void StartEngineDownload()
        {
            if (Engine.Downloading) return;
            Task.Run(async () => { await Engine.DownloadAsync(); });
        }

        protected override void Relayout()
        {
            int pad = Theme.D(32);
            int cw = Math.Max(Theme.D(400), ClientSize.Width - pad * 2);
            ApplyLayout(delegate
            {
                int y = Theme.D(26);
                title.SetBounds(pad, y, cw, Theme.D(40));
                y += Theme.D(42);
                subtitle.SetBounds(pad, y, cw, Theme.D(24));
                y += Theme.D(40);

                hero.SetBounds(pad, y, cw, Theme.D(200));
                rec.Location = new Point(Theme.D(34), Theme.D(32));
                int tx = Theme.D(190);
                int tw = cw - tx - Theme.D(24);
                status.SetBounds(tx, Theme.D(30), tw, Theme.D(36));
                timeLbl.SetBounds(tx, Theme.D(66), tw, Theme.D(46));
                hint.SetBounds(tx, Theme.D(114), tw, Theme.D(40));
                openFolder.SetBounds(tx, Theme.D(156), Theme.D(210), Theme.D(34));
                y += Theme.D(200) + Theme.D(18);

                int gap = Theme.D(14);
                int sw = (cw - gap * 3) / 4;
                for (int i = 0; i < 4; i++)
                {
                    statCards[i].SetBounds(pad + i * (sw + gap), y, sw, Theme.D(88));
                    statBig[i].SetBounds(Theme.D(16), Theme.D(12), sw - Theme.D(28), Theme.D(38));
                    statCap[i].SetBounds(Theme.D(16), Theme.D(54), sw - Theme.D(28), Theme.D(22));
                }
                y += Theme.D(88) + Theme.D(18);

                int row = Theme.D(66);
                setup.SetBounds(pad, y, cw, row * 3 + Theme.D(8));
                int lw = cw - Theme.D(220);

                engTitle.SetBounds(Theme.D(22), Theme.D(14), lw, Theme.D(22));
                engDesc.SetBounds(Theme.D(22), Theme.D(38), lw, Theme.D(22));
                engBtn.SetBounds(cw - Theme.D(150) - Theme.D(22), Theme.D(14), Theme.D(150), Theme.D(36));
                sep1.SetBounds(Theme.D(22), row, cw - Theme.D(44), 1);

                cornerTitle.SetBounds(Theme.D(22), row + Theme.D(14), lw, Theme.D(22));
                cornerDesc.SetBounds(Theme.D(22), row + Theme.D(38), lw, Theme.D(22));
                cornerToggle.Location = new Point(cw - cornerToggle.Width - Theme.D(22), row + Theme.D(18));
                sep2.SetBounds(Theme.D(22), row * 2, cw - Theme.D(44), 1);

                keyTitle.SetBounds(Theme.D(22), row * 2 + Theme.D(14), lw, Theme.D(22));
                keyDesc.SetBounds(Theme.D(22), row * 2 + Theme.D(38), lw, Theme.D(22));
                keyValue.SetBounds(cw - Theme.D(190) - Theme.D(22), row * 2 + Theme.D(18), Theme.D(190), Theme.D(28));
                y += row * 3 + Theme.D(8);
            }, Theme.D(26) + Theme.D(82) + Theme.D(200) + Theme.D(18) + Theme.D(88) + Theme.D(18) + Theme.D(66) * 3 + Theme.D(8) + Theme.D(30));
        }

        void RefreshState()
        {
            if (!built) return;
            RecState st = Recorder.State;
            rec.StateChanged();

            string key = Hotkeys.Name(Settings.Hotkey);
            string side = Settings.RightSide ? "right" : "left";
            switch (st)
            {
                case RecState.Starting:
                    status.Text = "Starting...";
                    status.ForeColor = Theme.Accent2;
                    timeLbl.Text = "";
                    hint.Text = "Getting the screen ready.";
                    break;
                case RecState.Recording:
                    status.Text = "Recording";
                    status.ForeColor = Theme.Red;
                    timeLbl.Text = Fmt.Clock(Recorder.Elapsed);
                    timeLbl.ForeColor = Theme.Text;
                    hint.Text = "Recording " + (Recorder.CurrentGame ?? "your screen") + ". Press " + key + " or the red button to stop and save.";
                    break;
                case RecState.Saving:
                    status.Text = "Saving your video...";
                    status.ForeColor = Theme.Accent2;
                    timeLbl.Text = "";
                    hint.Text = "Joining video and sound. This takes a few seconds.";
                    break;
                default:
                    status.Text = "Ready to record";
                    status.ForeColor = Theme.Text;
                    timeLbl.Text = key;
                    timeLbl.ForeColor = Theme.Accent2;
                    hint.Text = "Click the button or press " + key + " anywhere. Or push the mouse to the " + side
                        + " screen edge (lower part) and click the red button.";
                    break;
            }
            openFolder.Visible = true;

            // engine row
            if (Engine.Downloading)
            {
                engDesc.Text = "Setting up the recording engine... " + Engine.Percent + "%";
                engBtn.Visible = false;
            }
            else if (Engine.Ready)
            {
                engDesc.Text = "Ready. Video is encoded on your graphics card when it can.";
                engBtn.Visible = false;
            }
            else
            {
                engDesc.Text = string.IsNullOrEmpty(Engine.LastError)
                    ? "Needs a one-time download (about 30 MB)."
                    : "Download failed: " + Engine.LastError;
                engBtn.Visible = true;
            }
            keyValue.Text = key;

            // numbers (cheap, but the file sizes are only re-read every 20 seconds)
            long now = Environment.TickCount64;
            if (now - statsAt > 20000 || statsAt == 0)
            {
                statsAt = now;
                List<Rec> recs = Library.Recs();
                List<Game> games = Library.Games();
                long bytes = 0;
                int count = 0;
                try
                {
                    string dir = Paths.Recordings;
                    foreach (string f in Directory.GetFiles(dir, "*.mp4"))
                    {
                        count++;
                        bytes += new FileInfo(f).Length;
                    }
                }
                catch { }
                long played = games.Sum(g => g.TotalSec);
                statBig[0].Text = count.ToString();
                statBig[1].Text = Fmt.Size(bytes);
                statBig[2].Text = games.Count.ToString();
                statBig[3].Text = Fmt.Duration(played);
            }
        }
    }
}
