using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    internal enum CircleGlyph
    {
        Plus,
        Send,
        Dots
    }

    /// <summary>
    /// Круглая кнопка композера: +, ↑ и скрытые ⋯.
    /// </summary>
    internal sealed class CircleButton : BufferedControl
    {
        private readonly PacedTimer _anim;
        private float _hover;
        private bool _hoverTarget;
        private bool _busy;

        public CircleGlyph Glyph = CircleGlyph.Plus;
        public bool Primary;
        public Color CircleColor = Color.FromArgb(38, 38, 50);

        public CircleButton(CircleGlyph glyph, bool primary)
        {
            Glyph = glyph;
            Primary = primary;
            Style = CircleButtonStyle.Flat;
            BackColor = Color.FromArgb(26, 26, 36);
            Cursor = Cursors.Hand;
            TabStop = false;
            Size = new Size(38, 38);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);

            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += delegate
            {
                _hover = Anim.Approach(_hover, _hoverTarget ? 1f : 0f, 0.3f);
                Invalidate();
                if (Math.Abs(_hover - (_hoverTarget ? 1f : 0f)) < 0.001f) _anim.Stop();
            };
        }

        public CircleButtonStyle Style { get; set; }

        public bool Busy
        {
            get { return _busy; }
            set
            {
                if (_busy == value) return;
                _busy = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hoverTarget = true;
            if (!Anim.Smooth) { _hover = 1f; Invalidate(); }
            else _anim.Start();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverTarget = false;
            if (!Anim.Smooth) { _hover = 0f; Invalidate(); }
            else _anim.Start();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            float size = Math.Min(Width, Height) - 2f;
            RectangleF circle = new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size);

            Color fill;
            Color glyphColor;
            if (Primary)
            {
                Color baseColor = Busy ? Color.FromArgb(24, 58, 74) : Theme.Accent;
                fill = Theme.Mix(baseColor, Theme.AccentBright, _hover * 0.6f);
                glyphColor = Busy ? Color.FromArgb(120, 140, 150) : Color.FromArgb(8, 14, 18);
            }
            else if (Glyph == CircleGlyph.Dots)
            {
                fill = Theme.Mix(BackColor, Color.FromArgb(48, 48, 64), _hover);
                glyphColor = Theme.Mix(Color.FromArgb(120, 124, 145), Color.FromArgb(210, 214, 235), _hover);
            }
            else
            {
                fill = Theme.Mix(CircleColor, Color.FromArgb(52, 52, 70), _hover);
                glyphColor = Theme.Mix(Color.FromArgb(190, 194, 214), Color.White, _hover);
            }

            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillEllipse(brush, circle);
            }

            using (Pen pen = new Pen(glyphColor, 1.9f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float cx = Width / 2f;
                float cy = Height / 2f;

                if (Glyph == CircleGlyph.Plus)
                {
                    g.DrawLine(pen, cx - 7f, cy, cx + 7f, cy);
                    g.DrawLine(pen, cx, cy - 7f, cx, cy + 7f);
                }
                else if (Glyph == CircleGlyph.Send)
                {
                    g.DrawLine(pen, cx, cy + 7f, cx, cy - 7f);
                    g.DrawLine(pen, cx - 6f, cy - 1f, cx, cy - 7f);
                    g.DrawLine(pen, cx + 6f, cy - 1f, cx, cy - 7f);
                }
                else
                {
                    using (SolidBrush dot = new SolidBrush(glyphColor))
                    {
                        g.FillEllipse(dot, cx - 8f, cy - 2f, 4f, 4f);
                        g.FillEllipse(dot, cx - 2f, cy - 2f, 4f, 4f);
                        g.FillEllipse(dot, cx + 4f, cy - 2f, 4f, 4f);
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _anim.Stop();
                _anim.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal enum CircleButtonStyle
    {
        Flat,
        Raised
    }
}
