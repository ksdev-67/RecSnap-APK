using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RecSnap
{
    /// <summary>Colours, fonts, scaling and a few drawing helpers shared by every screen.</summary>
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(9, 13, 24);
        public static readonly Color Surface = Color.FromArgb(15, 21, 38);
        public static readonly Color Card = Color.FromArgb(20, 28, 51);
        public static readonly Color Card2 = Color.FromArgb(28, 39, 70);
        public static readonly Color Stroke = Color.FromArgb(36, 49, 84);
        public static readonly Color Accent = Color.FromArgb(47, 128, 255);
        public static readonly Color Accent2 = Color.FromArgb(92, 160, 255);
        public static readonly Color Text = Color.FromArgb(242, 245, 255);
        public static readonly Color Text2 = Color.FromArgb(163, 174, 203);
        public static readonly Color Text3 = Color.FromArgb(107, 119, 150);
        public static readonly Color Red = Color.FromArgb(255, 59, 78);
        public static readonly Color Green = Color.FromArgb(46, 229, 157);

        static float scale = 1f;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static Bitmap logo;
        static Icon appIcon;

        public static void Init()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            }
            catch { scale = 1f; }
            if (scale < 1f) scale = 1f;
        }

        public static int D(int px) { return (int)Math.Round(px * scale); }
        public static float F(float px) { return px * scale; }

        public static Font Fnt(float pt, bool bold)
        {
            string key = pt.ToString("0.0") + (bold ? "b" : "r");
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", pt, FontStyle.Regular, GraphicsUnit.Point);
                fonts[key] = f;
            }
            return f;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        public static float Ease(float cur, float target, float k)
        {
            float d = target - cur;
            if (Math.Abs(d) < 0.004f) return target;
            return cur + d * k;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2f);
            if (rad < 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            float d = rad * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, Color c, RectangleF r, float radius, float width)
        {
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        public static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Alignment = h;
                sf.LineAlignment = v;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.DrawString(s, f, b, r, sf);
            }
        }

        public static Bitmap Logo
        {
            get
            {
                if (logo == null) logo = LoadBitmap("ks_brand.png");
                return logo;
            }
        }

        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null)
                {
                    try
                    {
                        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                            if (s != null) appIcon = new Icon(s);
                    }
                    catch { }
                    if (appIcon == null) appIcon = SystemIcons.Application;
                }
                return appIcon;
            }
        }

        static Bitmap LoadBitmap(string name)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) return new Bitmap(8, 8);
                    using (Image img = Image.FromStream(s)) return new Bitmap(img);
                }
            }
            catch { return new Bitmap(8, 8); }
        }

        public static Label MakeLabel(string text, float pt, Color color, bool bold, Color back)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = color;
            l.BackColor = back;
            l.Font = Fnt(pt, bold);
            l.AutoSize = false;
            l.AutoEllipsis = true;
            l.UseMnemonic = false;
            return l;
        }
    }

    /// <summary>The animated record / recording button and the little navigation icons, drawn with plain GDI+.</summary>
    internal static class Glyph
    {
        /// <summary>
        /// morph 0 = ready (red dot), 1 = recording (stop square). pulse is a running clock in seconds.
        /// working = true draws a spinner (starting or saving).
        /// </summary>
        public static void RecordButton(Graphics g, RectangleF r, float morph, float pulse, bool working, float spin, float hover)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float R = Math.Min(r.Width, r.Height) / 2f;

            if (morph > 0.01f && !working)
            {
                float k = (float)((Math.Sin(pulse * 4.2) + 1.0) / 2.0);
                float pr = R * (0.88f + 0.12f * k);
                using (Pen pen = new Pen(Color.FromArgb((int)(110 * morph * (1f - k * 0.55f)), Theme.Red), R * 0.09f))
                    g.DrawEllipse(pen, cx - pr, cy - pr, pr * 2f, pr * 2f);
            }

            float body = R * 0.80f;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 14, 21, 40)))
                g.FillEllipse(b, cx - body, cy - body, body * 2f, body * 2f);

            Color ring = Theme.Mix(Theme.Mix(Theme.Accent, Theme.Accent2, hover), Theme.Red, morph);
            using (Pen pen = new Pen(ring, R * 0.075f))
                g.DrawEllipse(pen, cx - body, cy - body, body * 2f, body * 2f);

            if (working)
            {
                float sr = body * 0.52f;
                using (Pen faint = new Pen(Color.FromArgb(60, Theme.Accent2), R * 0.09f))
                    g.DrawEllipse(faint, cx - sr, cy - sr, sr * 2f, sr * 2f);
                using (Pen arc = new Pen(Theme.Accent2, R * 0.09f))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    g.DrawArc(arc, cx - sr, cy - sr, sr * 2f, sr * 2f, spin, 100f);
                }
                return;
            }

            float half = Theme.Lerp(body * 0.50f, body * 0.34f, morph);
            float corner = Theme.Lerp(half, body * 0.12f, morph);
            RectangleF inner = new RectangleF(cx - half, cy - half, half * 2f, half * 2f);
            Color fill = Theme.Mix(Theme.Red, Color.FromArgb(255, 110, 120), hover * 0.35f);
            Theme.FillRound(g, fill, inner, corner);
        }

        /// <summary>kind: home, games, video, settings</summary>
        public static void Nav(Graphics g, string kind, RectangleF r, Color c, float width)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(c, width))
            using (SolidBrush br = new SolidBrush(c))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                Func<float, float> X = fx => r.X + r.Width * fx;
                Func<float, float> Y = fy => r.Y + r.Height * fy;

                if (kind == "home")
                {
                    g.DrawLines(pen, new PointF[] { new PointF(X(0.10f), Y(0.50f)), new PointF(X(0.50f), Y(0.13f)), new PointF(X(0.90f), Y(0.50f)) });
                    g.DrawLines(pen, new PointF[] { new PointF(X(0.20f), Y(0.44f)), new PointF(X(0.20f), Y(0.88f)), new PointF(X(0.80f), Y(0.88f)), new PointF(X(0.80f), Y(0.44f)) });
                    g.DrawLines(pen, new PointF[] { new PointF(X(0.42f), Y(0.88f)), new PointF(X(0.42f), Y(0.62f)), new PointF(X(0.58f), Y(0.62f)), new PointF(X(0.58f), Y(0.88f)) });
                }
                else if (kind == "games")
                {
                    RectangleF body = new RectangleF(X(0.05f), Y(0.26f), r.Width * 0.90f, r.Height * 0.52f);
                    using (GraphicsPath p = Theme.Round(body, r.Height * 0.24f)) g.DrawPath(pen, p);
                    g.DrawLine(pen, X(0.26f), Y(0.43f), X(0.26f), Y(0.61f));
                    g.DrawLine(pen, X(0.17f), Y(0.52f), X(0.35f), Y(0.52f));
                    float dot = r.Width * 0.045f;
                    g.FillEllipse(br, X(0.68f) - dot, Y(0.45f) - dot, dot * 2f, dot * 2f);
                    g.FillEllipse(br, X(0.78f) - dot, Y(0.58f) - dot, dot * 2f, dot * 2f);
                }
                else if (kind == "video")
                {
                    RectangleF body = new RectangleF(X(0.08f), Y(0.20f), r.Width * 0.84f, r.Height * 0.60f);
                    using (GraphicsPath p = Theme.Round(body, r.Height * 0.12f)) g.DrawPath(pen, p);
                    g.FillPolygon(br, new PointF[] { new PointF(X(0.42f), Y(0.36f)), new PointF(X(0.42f), Y(0.64f)), new PointF(X(0.65f), Y(0.50f)) });
                }
                else
                {
                    float[] ys = new float[] { 0.25f, 0.50f, 0.75f };
                    float[] ks = new float[] { 0.68f, 0.30f, 0.56f };
                    for (int i = 0; i < 3; i++)
                    {
                        float kx = X(ks[i]);
                        float ky = Y(ys[i]);
                        float gap = r.Width * 0.11f;
                        g.DrawLine(pen, X(0.08f), ky, kx - gap, ky);
                        g.DrawLine(pen, kx + gap, ky, X(0.92f), ky);
                        g.DrawEllipse(pen, kx - gap * 0.75f, ky - gap * 0.75f, gap * 1.5f, gap * 1.5f);
                    }
                }
            }
        }
    }
}
