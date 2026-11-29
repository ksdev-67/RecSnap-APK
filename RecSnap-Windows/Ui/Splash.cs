using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>The short animated start screen with the KS emblem.</summary>
    internal sealed class Splash : Form
    {
        readonly WinTimer timer = new WinTimer();
        readonly Stopwatch sw = new Stopwatch();

        public event Action Finished;

        public Splash()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Bg;
            Size = new Size(Theme.D(440), Theme.D(320));
            DoubleBuffered = true;
            Opacity = 0;
            timer.Interval = 15;
            timer.Tick += delegate { OnTick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.StyleWindow(Handle);
            sw.Start();
            timer.Start();
        }

        void OnTick()
        {
            double t = sw.ElapsedMilliseconds;
            double op = 1.0;
            if (t < 350) op = t / 350.0;
            else if (t > 1550) op = Math.Max(0.0, 1.0 - (t - 1550) / 350.0);
            Opacity = Math.Max(0.0, Math.Min(1.0, op));
            Invalidate();
            if (t >= 1900)
            {
                timer.Stop();
                Close();
                Action a = Finished;
                if (a != null) a();
            }
        }

        static float Fade(double t, double from, double to)
        {
            if (t <= from) return 0f;
            if (t >= to) return 1f;
            return (float)((t - from) / (to - from));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            double t = sw.ElapsedMilliseconds;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Bg);

            float cx = Width / 2f;
            float cy = Height * 0.40f;

            // soft blue glow behind the emblem
            float gr = Theme.F(150);
            RectangleF glow = new RectangleF(cx - gr, cy - gr, gr * 2f, gr * 2f);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(glow);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb((int)(70 * Fade(t, 0, 600)), Theme.Accent);
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, Theme.Accent) };
                    g.FillPath(pg, gp);
                }
            }

            // emblem: grows in with a little overshoot
            float u = Fade(t, 0, 700);
            float c1 = 1.70158f;
            float c3 = c1 + 1f;
            float ease = 1f + c3 * (float)Math.Pow(u - 1f, 3) + c1 * (float)Math.Pow(u - 1f, 2);
            float size = Theme.F(116) * (0.55f + 0.45f * ease);
            g.DrawImage(Theme.Logo, new RectangleF(cx - size / 2f, cy - size / 2f, size, size));

            // name and brand line
            float a1 = Fade(t, 250, 700);
            float a2 = Fade(t, 500, 950);
            Theme.DrawText(g, "RecSnap", Theme.Fnt(26f, true), Color.FromArgb((int)(255 * a1), Theme.Text),
                new RectangleF(0, Height * 0.66f + (1f - a1) * Theme.F(10), Width, Theme.F(46)), StringAlignment.Center, StringAlignment.Center);
            Theme.DrawText(g, "By KS", Theme.Fnt(11.5f, true), Color.FromArgb((int)(255 * a2), Theme.Accent2),
                new RectangleF(0, Height * 0.66f + Theme.F(46), Width, Theme.F(26)), StringAlignment.Center, StringAlignment.Center);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
