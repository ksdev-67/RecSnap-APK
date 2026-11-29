using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>One game in the Games list.</summary>
    internal sealed class GameCard : Card
    {
        public readonly Game G;
        readonly Label name;
        readonly Label line1;
        readonly Label line2;
        readonly FlatButton play;
        readonly FlatButton remove;
        bool playing;

        public event Action<Game> PlayClicked;
        public event Action<Game> RemoveClicked;

        public GameCard(Game g, bool isPlaying)
        {
            G = g;
            playing = isPlaying;
            name = Theme.MakeLabel(g.Name, 12f, Theme.Text, true, Theme.Card);
            line1 = Theme.MakeLabel("", 9.5f, Theme.Text2, false, Theme.Card);
            line2 = Theme.MakeLabel("", 9.5f, Theme.Text2, false, Theme.Card);
            Controls.Add(name);
            Controls.Add(line1);
            Controls.Add(line2);

            play = new FlatButton();
            play.Caption = "Play";
            play.Style = FlatButton.Kind.Primary;
            play.Click += delegate { Action<Game> a = PlayClicked; if (a != null) a(G); };
            Controls.Add(play);

            remove = new FlatButton();
            remove.Caption = "Remove";
            remove.Style = FlatButton.Kind.Ghost;
            remove.Click += delegate { Action<Game> a = RemoveClicked; if (a != null) a(G); };
            Controls.Add(remove);

            UpdateText();
        }

        void UpdateText()
        {
            line1.Text = "Played " + Fmt.Duration(G.TotalSec) + "   -   " + G.Sessions + (G.Sessions == 1 ? " session" : " sessions")
                + "   -   Last played " + Fmt.When(G.LastTicks);
            int n = Library.RecCountFor(G.Path);
            line2.Text = playing ? "Playing now" : (n == 0 ? "No recordings yet" : n + (n == 1 ? " recording" : " recordings"));
            line2.ForeColor = playing ? Theme.Green : Theme.Text2;
        }

        public void SetWidth(int w)
        {
            Width = w;
            Height = Theme.D(98);
            int ix = Theme.D(20) + Theme.D(56) + Theme.D(10);
            int bw = Theme.D(100);
            int textW = Math.Max(Theme.D(120), w - ix - bw * 2 - Theme.D(56));
            name.SetBounds(ix, Theme.D(14), textW, Theme.D(26));
            line1.SetBounds(ix, Theme.D(42), textW, Theme.D(20));
            line2.SetBounds(ix, Theme.D(64), textW, Theme.D(20));
            play.SetBounds(w - bw - Theme.D(20), Theme.D(30), bw, Theme.D(38));
            remove.SetBounds(w - bw * 2 - Theme.D(30), Theme.D(30), bw, Theme.D(38));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float s = Theme.F(52);
            RectangleF r = new RectangleF(Theme.F(20), (Height - s) / 2f, s, s);
            Theme.FillRound(g, Theme.Card2, r, Theme.F(12));
            Bitmap icon = AppIcons.Get(G.Path);
            if (icon != null)
            {
                float pad = Theme.F(8);
                g.DrawImage(icon, new RectangleF(r.X + pad, r.Y + pad, s - pad * 2, s - pad * 2));
            }
            else
            {
                string letter = string.IsNullOrEmpty(G.Name) ? "?" : G.Name.Substring(0, 1).ToUpperInvariant();
                Theme.DrawText(g, letter, Theme.Fnt(16f, true), Theme.Accent2, r, StringAlignment.Center, StringAlignment.Center);
            }
            if (playing)
            {
                using (SolidBrush b = new SolidBrush(Theme.Green))
                    g.FillEllipse(b, r.Right - Theme.F(6), r.Y - Theme.F(2), Theme.F(11), Theme.F(11));
            }
        }
    }

    /// <summary>Games: everything you played, with play time and a Play button.</summary>
    internal sealed class GamesPage : Page
    {
        readonly WinTimer tick = new WinTimer();

        Label title;
        Label subtitle;
        FlatButton addBtn;
        Card empty;
        Label emptyTitle;
        Label emptyText;
        readonly List<GameCard> cards = new List<GameCard>();
        string signature = "";

        public GamesPage()
        {
            title = AddLabel(this, "Games", 22f, Theme.Text, true, Theme.Bg);
            subtitle = AddLabel(this, "Games you play are found automatically. Press Play to launch one.", 10f, Theme.Text2, false, Theme.Bg);
            addBtn = new FlatButton();
            addBtn.Caption = "+  Add a game";
            addBtn.Style = FlatButton.Kind.Primary;
            addBtn.Under = Theme.Bg;
            addBtn.Click += delegate { AddGameByHand(); };
            Controls.Add(addBtn);

            empty = new Card();
            emptyTitle = Theme.MakeLabel("No games yet", 13f, Theme.Text, true, Theme.Card);
            emptyText = Theme.MakeLabel("Start a game from Steam, Epic, GOG or the Xbox app and it will show up here by itself. "
                + "Games installed somewhere else can be added with the button above.", 10f, Theme.Text2, false, Theme.Card);
            emptyText.AutoEllipsis = false;
            empty.Controls.Add(emptyTitle);
            empty.Controls.Add(emptyText);
            Controls.Add(empty);

            built = true;
            Rebuild(true);

            tick.Interval = 5000;
            tick.Tick += delegate { Rebuild(false); };
            Library.Changed += delegate { Ui.Post(delegate { if (Visible) Rebuild(false); }); };
        }

        public override void OnShow()
        {
            Rebuild(false);
            tick.Start();
        }

        public override void OnHide() { tick.Stop(); }

        void AddGameByHand()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Choose the game's .exe file";
                d.Filter = "Programs (*.exe)|*.exe";
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                Library.AddGame(d.FileName, GameTracker.GameName(d.FileName), true);
            }
            Rebuild(false);
        }

        void PlayGame(Game g)
        {
            try
            {
                if (!File.Exists(g.Path))
                {
                    MessageBox.Show(FindForm(), "RecSnap cannot find this game any more:\n" + g.Path, "RecSnap", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo(g.Path);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(g.Path);
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(FindForm(), "Could not start the game:\n" + ex.Message, "RecSnap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void RemoveGame(Game g)
        {
            DialogResult r = MessageBox.Show(FindForm(),
                "Remove \"" + g.Name + "\" from the list?\nYour recordings stay on disk. It comes back if you play it again.",
                "RecSnap", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes) Library.RemoveGame(g.Path);
            Rebuild(false);
        }

        void Rebuild(bool force)
        {
            if (!built) return;
            List<Game> games = Library.Games().OrderByDescending(g => g.LastTicks).ThenBy(g => g.Name).ToList();
            string playingPath = GameTracker.CurrentGamePath;
            string sig = string.Join("|", games.Select(g => g.Path + ":" + (g.TotalSec / 60) + ":" + g.Sessions + ":" + Library.RecCountFor(g.Path)))
                + "#" + playingPath;
            if (!force && sig == signature) return;
            signature = sig;

            SuspendLayout();
            foreach (GameCard c in cards)
            {
                Controls.Remove(c);
                c.Dispose();
            }
            cards.Clear();
            foreach (Game g in games)
            {
                bool isPlaying = playingPath != null && string.Equals(playingPath, g.Path, StringComparison.OrdinalIgnoreCase);
                GameCard c = new GameCard(g, isPlaying);
                c.PlayClicked += PlayGame;
                c.RemoveClicked += RemoveGame;
                Controls.Add(c);
                cards.Add(c);
            }
            empty.Visible = games.Count == 0;
            ResumeLayout(true);
            Relayout();
        }

        protected override void Relayout()
        {
            int pad = Theme.D(32);
            int cw = Math.Max(Theme.D(400), ClientSize.Width - pad * 2);
            int contentH = Theme.D(26) + Theme.D(42) + Theme.D(44)
                + (empty.Visible ? Theme.D(120) : 0)
                + cards.Count * (Theme.D(98) + Theme.D(12)) + Theme.D(24);
            ApplyLayout(delegate
            {
                int y = Theme.D(26);
                title.SetBounds(pad, y, cw - Theme.D(190), Theme.D(40));
                addBtn.SetBounds(pad + cw - Theme.D(170), y + Theme.D(2), Theme.D(170), Theme.D(38));
                y += Theme.D(42);
                subtitle.SetBounds(pad, y, cw, Theme.D(24));
                y += Theme.D(44);

                if (empty.Visible)
                {
                    empty.SetBounds(pad, y, cw, Theme.D(120));
                    emptyTitle.SetBounds(Theme.D(22), Theme.D(18), cw - Theme.D(44), Theme.D(28));
                    emptyText.SetBounds(Theme.D(22), Theme.D(52), cw - Theme.D(44), Theme.D(56));
                    y += Theme.D(120);
                }
                foreach (GameCard c in cards)
                {
                    c.SetWidth(cw);
                    c.Location = new Point(pad, y);
                    y += c.Height + Theme.D(12);
                }
            }, contentH);
        }
    }
}
