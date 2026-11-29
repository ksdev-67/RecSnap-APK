using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace RecSnap
{
    /// <summary>One recording in the list: thumbnail, details and buttons.</summary>
    internal sealed class RecCard : Card
    {
        public readonly string FilePath;
        readonly string durText;
        readonly Label title;
        readonly Label line1;
        readonly Label line2;
        readonly FlatButton play;
        readonly FlatButton folder;
        readonly FlatButton delete;

        public event Action<RecCard> PlayClicked;
        public event Action<RecCard> FolderClicked;
        public event Action<RecCard> DeleteClicked;

        public RecCard(string path, Rec r)
        {
            FilePath = path;
            FileInfo fi = new FileInfo(path);
            DateTime when = fi.CreationTime;
            string name = "Recording";
            string meta = Fmt.Size(fi.Length);
            durText = "";
            if (r != null)
            {
                name = string.IsNullOrEmpty(r.Game) ? "Recording" : r.Game;
                if (r.Ticks > 0) when = new DateTime(r.Ticks, DateTimeKind.Utc).ToLocalTime();
                if (r.DurSec > 0) durText = Fmt.Clock(r.DurSec);
                List<string> parts = new List<string>();
                if (r.H > 0) parts.Add(r.H + "p");
                if (r.Fps > 0) parts.Add(r.Fps + " fps");
                if (!string.IsNullOrEmpty(r.Codec)) parts.Add(r.Codec);
                parts.Add(Fmt.Size(fi.Length));
                meta = string.Join("   -   ", parts);
            }

            title = Theme.MakeLabel(name, 12f, Theme.Text, true, Theme.Card);
            line1 = Theme.MakeLabel(Fmt.DateTimeText(when) + (durText.Length > 0 ? "   -   " + durText : ""), 9.5f, Theme.Text2, false, Theme.Card);
            line2 = Theme.MakeLabel(meta, 9.5f, Theme.Text2, false, Theme.Card);
            Controls.Add(title);
            Controls.Add(line1);
            Controls.Add(line2);

            play = new FlatButton();
            play.Caption = "Play";
            play.Style = FlatButton.Kind.Primary;
            play.Click += delegate { Action<RecCard> a = PlayClicked; if (a != null) a(this); };
            Controls.Add(play);

            folder = new FlatButton();
            folder.Caption = "Show in folder";
            folder.Click += delegate { Action<RecCard> a = FolderClicked; if (a != null) a(this); };
            Controls.Add(folder);

            delete = new FlatButton();
            delete.Caption = "Delete";
            delete.Style = FlatButton.Kind.Danger;
            delete.Click += delegate { Action<RecCard> a = DeleteClicked; if (a != null) a(this); };
            Controls.Add(delete);
        }

        public void SetWidth(int w)
        {
            Width = w;
            Height = Theme.D(130);
            int tx = Theme.D(12) + Theme.D(160) + Theme.D(18);
            int tw = Math.Max(Theme.D(120), w - tx - Theme.D(20));
            title.SetBounds(tx, Theme.D(12), tw, Theme.D(26));
            line1.SetBounds(tx, Theme.D(40), tw, Theme.D(20));
            line2.SetBounds(tx, Theme.D(60), tw, Theme.D(20));
            int by = Theme.D(90);
            play.SetBounds(tx, by, Theme.D(90), Theme.D(32));
            folder.SetBounds(tx + Theme.D(98), by, Theme.D(130), Theme.D(32));
            delete.SetBounds(tx + Theme.D(236), by, Theme.D(90), Theme.D(32));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            float tw = Theme.F(160);
            float th = Theme.F(90);
            RectangleF r = new RectangleF(Theme.F(12), (Height - th) / 2f, tw, th);
            Bitmap bmp = Thumbs.Get(FilePath, delegate { if (!IsDisposed) Invalidate(); });
            using (GraphicsPath p = Theme.Round(r, Theme.F(10)))
            {
                GraphicsState st = g.Save();
                g.SetClip(p);
                if (bmp != null) g.DrawImage(bmp, r);
                else
                {
                    using (SolidBrush b = new SolidBrush(Theme.Card2)) g.FillRectangle(b, r);
                }
                g.Restore(st);
            }

            // little play badge
            float d = Theme.F(30);
            RectangleF badge = new RectangleF(r.X + (tw - d) / 2f, r.Y + (th - d) / 2f, d, d);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 8, 12, 24))) g.FillEllipse(b, badge);
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillPolygon(b, new PointF[] {
                    new PointF(badge.X + d * 0.40f, badge.Y + d * 0.30f),
                    new PointF(badge.X + d * 0.40f, badge.Y + d * 0.70f),
                    new PointF(badge.X + d * 0.72f, badge.Y + d * 0.50f) });

            if (durText.Length > 0)
            {
                Font f = Theme.Fnt(8.5f, true);
                SizeF sz = g.MeasureString(durText, f);
                RectangleF tag = new RectangleF(r.Right - sz.Width - Theme.F(14), r.Bottom - Theme.F(24), sz.Width + Theme.F(8), Theme.F(18));
                Theme.FillRound(g, Color.FromArgb(190, 8, 12, 24), tag, Theme.F(5));
                Theme.DrawText(g, durText, f, Color.White, tag, StringAlignment.Center, StringAlignment.Center);
            }
            Theme.StrokeRound(g, Theme.Stroke, r, Theme.F(10), 1f);
        }
    }

    /// <summary>Recordings: every video in Videos\RecSnap\Gaming Recodings, newest first.</summary>
    internal sealed class RecordingsPage : Page
    {
        Label title;
        Label subtitle;
        FlatButton openBtn;
        Card empty;
        Label emptyTitle;
        Label emptyText;
        readonly List<RecCard> cards = new List<RecCard>();
        string signature = "";

        public RecordingsPage()
        {
            title = AddLabel(this, "Recordings", 22f, Theme.Text, true, Theme.Bg);
            subtitle = AddLabel(this, "", 10f, Theme.Text2, false, Theme.Bg);
            openBtn = new FlatButton();
            openBtn.Caption = "Open folder";
            openBtn.Under = Theme.Bg;
            openBtn.Click += delegate { OpenFolder(null); };
            Controls.Add(openBtn);

            empty = new Card();
            emptyTitle = Theme.MakeLabel("No recordings yet", 13f, Theme.Text, true, Theme.Card);
            emptyText = Theme.MakeLabel("Press the record hotkey, or push the mouse to the screen edge and click the red button. "
                + "Your videos will appear here.", 10f, Theme.Text2, false, Theme.Card);
            emptyText.AutoEllipsis = false;
            empty.Controls.Add(emptyTitle);
            empty.Controls.Add(emptyText);
            Controls.Add(empty);

            built = true;
            Rebuild(true);

            Recorder.Saved += delegate (Rec r) { Ui.Post(delegate { Rebuild(false); }); };
            Library.Changed += delegate { Ui.Post(delegate { if (Visible) Rebuild(false); }); };
        }

        public override void OnShow() { Rebuild(false); }

        void OpenFolder(string selectFile)
        {
            try
            {
                if (selectFile != null) Process.Start("explorer.exe", "/select,\"" + selectFile + "\"");
                else Process.Start(new ProcessStartInfo(Paths.Recordings) { UseShellExecute = true });
            }
            catch { }
        }

        void PlayVideo(RecCard c)
        {
            try { Process.Start(new ProcessStartInfo(c.FilePath) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                MessageBox.Show(FindForm(), "Could not open the video:\n" + ex.Message, "RecSnap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void DeleteVideo(RecCard c)
        {
            DialogResult r = MessageBox.Show(FindForm(),
                "Delete this recording?\n" + Path.GetFileName(c.FilePath) + "\n\nThis removes the file from your PC.",
                "RecSnap", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;
            try
            {
                File.Delete(c.FilePath);
                Library.RemoveRec(Path.GetFileName(c.FilePath));
            }
            catch (Exception ex)
            {
                MessageBox.Show(FindForm(), "Could not delete the file:\n" + ex.Message, "RecSnap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            Rebuild(false);
        }

        void Rebuild(bool force)
        {
            if (!built) return;
            List<FileInfo> files = new List<FileInfo>();
            try
            {
                foreach (string f in Directory.GetFiles(Paths.Recordings, "*.mp4")) files.Add(new FileInfo(f));
            }
            catch { }
            files = files.OrderByDescending(f => f.CreationTimeUtc).ToList();

            string sig = string.Join("|", files.Select(f => f.Name + ":" + f.Length));
            if (!force && sig == signature) return;
            signature = sig;

            SuspendLayout();
            foreach (RecCard c in cards)
            {
                Controls.Remove(c);
                c.Dispose();
            }
            cards.Clear();
            foreach (FileInfo fi in files)
            {
                RecCard c = new RecCard(fi.FullName, Library.FindRec(fi.Name));
                c.PlayClicked += PlayVideo;
                c.FolderClicked += delegate (RecCard x) { OpenFolder(x.FilePath); };
                c.DeleteClicked += DeleteVideo;
                Controls.Add(c);
                cards.Add(c);
            }
            empty.Visible = files.Count == 0;
            long total = files.Sum(f => f.Length);
            subtitle.Text = files.Count == 0
                ? "Saved to Videos \\ " + Paths.RootFolder + " \\ " + Paths.SubFolder
                : files.Count + (files.Count == 1 ? " recording" : " recordings") + "   -   " + Fmt.Size(total)
                    + "   -   Videos \\ " + Paths.RootFolder + " \\ " + Paths.SubFolder;
            ResumeLayout(true);
            Relayout();
        }

        protected override void Relayout()
        {
            int pad = Theme.D(32);
            int cw = Math.Max(Theme.D(400), ClientSize.Width - pad * 2);
            int contentH = Theme.D(26) + Theme.D(42) + Theme.D(44)
                + (empty.Visible ? Theme.D(120) : 0)
                + cards.Count * (Theme.D(130) + Theme.D(12)) + Theme.D(24);
            ApplyLayout(delegate
            {
                int y = Theme.D(26);
                title.SetBounds(pad, y, cw - Theme.D(170), Theme.D(40));
                openBtn.SetBounds(pad + cw - Theme.D(150), y + Theme.D(2), Theme.D(150), Theme.D(38));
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
                foreach (RecCard c in cards)
                {
                    c.SetWidth(cw);
                    c.Location = new Point(pad, y);
                    y += c.Height + Theme.D(12);
                }
            }, contentH);
        }
    }
}
