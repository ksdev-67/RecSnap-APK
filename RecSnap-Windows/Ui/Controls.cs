using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace RecSnap
{
    /// <summary>
    /// Base for the custom controls: double buffered, and an animation timer that only runs while
    /// something is moving, so an idle window uses no CPU.
    /// </summary>
    internal abstract class FxControl : Control
    {
        readonly WinTimer timer = new WinTimer();

        protected FxControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            timer.Interval = 15;
            timer.Tick += delegate
            {
                if (!Step()) timer.Stop();
                Invalidate();
            };
        }

        /// <summary>Move the animation one step. Return true while it still needs more steps.</summary>
        protected abstract bool Step();

        protected void Animate()
        {
            if (!IsDisposed && !timer.Enabled) timer.Start();
        }

        protected void StopAnimating() { timer.Stop(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class FlatButton : FxControl
    {
        public enum Kind { Primary, Soft, Danger, Ghost }

        public Kind Style = Kind.Soft;
        public string Caption = "";
        public Color Under = Theme.Card;     // colour behind the button (card or page colour)

        float hov;
        float press;
        bool isHover;
        bool isDown;

        public FlatButton()
        {
            Cursor = Cursors.Hand;
            Font = Theme.Fnt(9.5f, true);
            Height = Theme.D(38);
            Width = Theme.D(110);
        }

        protected override void OnMouseEnter(EventArgs e) { isHover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { isHover = false; isDown = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { isDown = true; Animate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { isDown = false; Animate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override bool Step()
        {
            hov = Theme.Ease(hov, isHover ? 1f : 0f, 0.28f);
            press = Theme.Ease(press, isDown ? 1f : 0f, 0.4f);
            return hov != (isHover ? 1f : 0f) || press != (isDown ? 1f : 0f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Under);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color baseC;
            Color hoverC;
            Color textC = Theme.Text;
            bool border = false;
            switch (Style)
            {
                case Kind.Primary: baseC = Theme.Accent; hoverC = Theme.Accent2; break;
                case Kind.Danger: baseC = Color.FromArgb(58, 24, 36); hoverC = Color.FromArgb(120, 34, 52); textC = Color.FromArgb(255, 150, 160); break;
                case Kind.Ghost: baseC = Under; hoverC = Theme.Card2; textC = Theme.Text2; border = true; break;
                default: baseC = Theme.Card2; hoverC = Color.FromArgb(40, 54, 94); break;
            }
            Color fill = Theme.Mix(baseC, hoverC, hov);
            if (press > 0f) fill = Theme.Mix(fill, Color.Black, 0.18f * press);
            if (!Enabled) { fill = Theme.Mix(fill, Under, 0.55f); textC = Theme.Text3; }

            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(g, fill, r, Theme.F(10));
            if (border) Theme.StrokeRound(g, Theme.Stroke, r, Theme.F(10), 1f);
            Theme.DrawText(g, Caption, Font, textC, new RectangleF(0, 0, Width, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    internal sealed class Segmented : FxControl
    {
        string[] items = new string[0];
        int sel;
        float pos;

        public Color Under = Theme.Card;
        public event Action<int> Changed;

        public Segmented()
        {
            Cursor = Cursors.Hand;
            Height = Theme.D(40);
            Font = Theme.Fnt(9.5f, true);
        }

        public void Setup(string[] labels, int selected)
        {
            items = labels;
            sel = Math.Max(0, Math.Min(labels.Length - 1, selected));
            pos = sel;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (items.Length == 0 || e.Button != MouseButtons.Left) return;
            int i = (int)(e.X / (Width / (float)items.Length));
            if (i < 0) i = 0;
            if (i >= items.Length) i = items.Length - 1;
            if (i == sel) return;
            sel = i;
            Animate();
            Action<int> a = Changed;
            if (a != null) a(sel);
        }

        protected override bool Step()
        {
            pos = Theme.Ease(pos, sel, 0.25f);
            return pos != sel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Under);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(g, Theme.Surface, track, Theme.F(11));
            Theme.StrokeRound(g, Theme.Stroke, track, Theme.F(11), 1f);
            if (items.Length == 0) return;

            float cw = (Width - 8f) / items.Length;
            RectangleF hi = new RectangleF(4f + pos * cw, 4f, cw, Height - 8f);
            Theme.FillRound(g, Theme.Accent, hi, Theme.F(8));

            for (int i = 0; i < items.Length; i++)
            {
                float d = Math.Min(1f, Math.Abs(pos - i));
                Color c = Theme.Mix(Theme.Text, Theme.Text2, d);
                Theme.DrawText(g, items[i], Font, c, new RectangleF(4f + i * cw, 0, cw, Height), StringAlignment.Center, StringAlignment.Center);
            }
        }
    }

    internal sealed class ToggleSwitch : FxControl
    {
        bool on;
        float knob;

        public Color Under = Theme.Card;
        public event Action<bool> Changed;

        public ToggleSwitch()
        {
            Cursor = Cursors.Hand;
            Width = Theme.D(50);
            Height = Theme.D(28);
        }

        public bool On
        {
            get { return on; }
            set { on = value; knob = value ? 1f : 0f; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            on = !on;
            Animate();
            Action<bool> a = Changed;
            if (a != null) a(on);
        }

        protected override bool Step()
        {
            knob = Theme.Ease(knob, on ? 1f : 0f, 0.3f);
            return knob != (on ? 1f : 0f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Under);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(g, Theme.Mix(Color.FromArgb(44, 56, 92), Theme.Accent, knob), r, r.Height / 2f);
            float d = Height - 8f;
            float x = 4f + knob * (Width - 8f - d);
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, x, 4f, d, d);
        }
    }

    /// <summary>A rounded card. Children (labels, buttons) are placed on top of it.</summary>
    internal class Card : Panel
    {
        public Color Fill = Theme.Card;
        public float Radius = 14f;

        public Card()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(g, Fill, r, Theme.F(Radius));
            Theme.StrokeRound(g, Theme.Stroke, r, Theme.F(Radius), 1f);
            base.OnPaint(e);
        }
    }

    /// <summary>The big round record button on the Home screen.</summary>
    internal sealed class RecordButtonControl : FxControl
    {
        public Color Under = Theme.Card;

        float morph;
        float hover;
        float clock;
        float spin;
        bool isHover;

        public RecordButtonControl()
        {
            Cursor = Cursors.Hand;
            Width = Theme.D(130);
            Height = Theme.D(130);
        }

        protected override void OnMouseEnter(EventArgs e) { isHover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { isHover = false; Animate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) Recorder.Toggle();
        }

        /// <summary>Called when the recording state changes.</summary>
        public void StateChanged() { Animate(); Invalidate(); }

        protected override bool Step()
        {
            RecState st = Recorder.State;
            morph = Theme.Ease(morph, st == RecState.Recording ? 1f : 0f, 0.22f);
            hover = Theme.Ease(hover, isHover ? 1f : 0f, 0.25f);
            clock += 0.015f;
            spin += 9f;
            bool busy = st == RecState.Recording || st == RecState.Starting || st == RecState.Saving;
            if (busy) return true;
            return morph != 0f || hover != (isHover ? 1f : 0f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Under);
            RecState st = Recorder.State;
            bool working = st == RecState.Starting || st == RecState.Saving;
            float m = st == RecState.Recording ? Math.Max(morph, 0.001f) : morph;
            Glyph.RecordButton(e.Graphics, new RectangleF(2, 2, Width - 4, Height - 4), m, clock, working, spin, hover);
        }
    }

    /// <summary>One entry of the left navigation bar.</summary>
    internal sealed class NavItem : FxControl
    {
        public string Caption = "";
        public string Icon = "home";
        public bool Selected;

        float sel;
        float hov;
        bool isHover;

        public NavItem()
        {
            Cursor = Cursors.Hand;
            Height = Theme.D(46);
            Font = Theme.Fnt(10.5f, true);
        }

        public void SetSelected(bool v) { Selected = v; Animate(); }

        protected override void OnMouseEnter(EventArgs e) { isHover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { isHover = false; Animate(); base.OnMouseLeave(e); }

        protected override bool Step()
        {
            sel = Theme.Ease(sel, Selected ? 1f : 0f, 0.25f);
            hov = Theme.Ease(hov, isHover ? 1f : 0f, 0.3f);
            return sel != (Selected ? 1f : 0f) || hov != (isHover ? 1f : 0f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF r = new RectangleF(Theme.F(10), Theme.F(3), Width - Theme.F(20), Height - Theme.F(6));
            Color bg = Theme.Mix(Theme.Surface, Theme.Card2, Math.Max(sel, hov * 0.55f));
            Theme.FillRound(g, bg, r, Theme.F(11));

            if (sel > 0.01f)
            {
                float h = Theme.F(20) * sel;
                Theme.FillRound(g, Theme.Accent2, new RectangleF(Theme.F(10), (Height - h) / 2f, Theme.F(3.5f), h), Theme.F(2));
            }

            Color c = Theme.Mix(Theme.Text3, Theme.Accent2, sel);
            float ic = Theme.F(22);
            Glyph.Nav(g, Icon, new RectangleF(Theme.F(26), (Height - ic) / 2f, ic, ic), c, Theme.F(1.8f));
            Theme.DrawText(g, Caption, Font, Theme.Mix(Theme.Text2, Theme.Text, Math.Max(sel, hov)),
                new RectangleF(Theme.F(58), 0, Width - Theme.F(66), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }
}
