using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal abstract class BufferedControl : Control
    {
        protected BufferedControl()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        /// <summary>
        /// Фон контрола не заливается квадратом: под ним уже нарисован родитель,
        /// поэтому углы скруглённых кнопок и капсул остаются чистыми.
        /// Цвет ControlBg считается «прозрачным» — это фон карточки, а не заливка.
        /// </summary>
        private Bitmap _backing;
        private string _backingKey;
        private Rectangle _backingBounds;

        /// <summary>Сброс фонового снапшота: следующий Prepare перестроит его
        /// по текущему состоянию родителя (нужно при движении specular-блика).</summary>
        internal void InvalidateBacking()
        {
            if (_backing == null) return;
            _backing.Dispose();
            _backing = null;
            _backingKey = null;
        }

        protected void Prepare(Graphics g)
        {
            Theme.Setup(g);
            if (BackColor.A == 255)
            {
                g.Clear(BackColor);
                return;
            }

            if (Parent == null) return;
            if (_backing == null || _backing.Width != Width || _backing.Height != Height ||
                _backingBounds != Bounds || _backingKey != Theme.CurrentKey)
            {
                RebuildBacking();
            }
            if (_backing != null) g.DrawImageUnscaled(_backing, 0, 0);
        }

        /// <summary>
        /// Прозрачный фон: снимаем копию родителя в свою область.
        /// Штатная прозрачность WinForms внутри двойной буферизации не работает
        /// и давала чёрные прямоугольники, поэтому рисуем родителя сами.
        /// </summary>
        private void RebuildBacking()
        {
            if (_backing != null)
            {
                _backing.Dispose();
                _backing = null;
            }
            if (Width <= 0 || Height <= 0) return;

            _backing = new Bitmap(Width, Height);
            using (Graphics bg = Graphics.FromImage(_backing))
            {
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                bg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                bg.TranslateTransform(-Left, -Top);
                using (PaintEventArgs pe = new PaintEventArgs(bg, new Rectangle(Left, Top, Width, Height)))
                {
                    InvokePaintBackground(Parent, pe);
                    InvokePaint(Parent, pe);
                }
            }

            _backingKey = Theme.CurrentKey;
            _backingBounds = Bounds;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _backing != null)
            {
                _backing.Dispose();
                _backing = null;
            }
            base.Dispose(disposing);
        }

        protected GraphicsPath CardPath(RectangleF rect, float radius)
        {
            return Theme.RoundRect(rect, radius);
        }

        protected void DrawCard(Graphics g, Color fill, Color border, float radius)
        {
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.DrawCardSurface(g, r, radius, 0f);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }
    }

    internal enum TitleIcon
    {
        Minimize,
        Close
    }

    internal sealed class IconButton : BufferedControl
    {
        private float _hover;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;
        private bool _pressed;
        private readonly PacedTimer _anim;
        public TitleIcon Kind;

        public IconButton(TitleIcon kind)
        {
            Kind = kind;
            Cursor = Cursors.Hand;
            Size = new Size(34, 30);
            TabStop = false;
            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
            Theme.ClipShape(this, Theme.RadiusSmall);
        }

        private void SetHover(bool value)
        {
            _hoverFrom = _hover;
            _hoverTo = value ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hover = _hoverTo;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            float t = Anim.Progress(_hoverStart, 130);
            _hover = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(t);
            if (t >= 1f)
            {
                _hover = _hoverTo;
                _anim.Stop();
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            SetHover(false);
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
                Control c = Parent;
                while (c != null && !(c is GamePage)) c = c.Parent;
                GamePage page = c as GamePage;
                if (page != null) page.RequestRipple(new RectangleF(Left, Top, Width, Height));
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            RectangleF bg = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            if (_hover > 0.01f || _pressed)
            {
                int hoverAlpha = (int)(48f * _hover);
                Color fill = Kind == TitleIcon.Close
                    ? Color.FromArgb(_pressed ? 74 : hoverAlpha, Theme.Danger)
                    : Color.FromArgb(_pressed ? 34 : (int)(22f * _hover), 255, 255, 255);
                using (GraphicsPath path = Theme.RoundRect(bg, Theme.RadiusSmall))
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }
            }

            Color glyph = Kind == TitleIcon.Close
                ? Theme.Mix(Theme.Muted, Theme.Danger, _hover)
                : Theme.Mix(Theme.Muted, Theme.TextSoft, _hover);
            using (Pen pen = new Pen(glyph, 1.5f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cx = Width / 2f;
                float cy = Height / 2f;
                if (Kind == TitleIcon.Minimize)
                {
                    g.DrawLine(pen, cx - 5f, cy + 1f, cx + 5f, cy + 1f);
                }
                else
                {
                    g.DrawLine(pen, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                    g.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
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

    internal sealed class AccentButton : BufferedControl
    {
        private bool _pressed;
        private bool _active;
        private float _hoverAmount;
        private float _hoverTarget;
        private readonly PacedTimer _anim;

        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        public AccentButton()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(220, 44);

            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
            Theme.ClipShape(this, 0f);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hoverTarget = 1f;
            if (!Anim.Smooth)
            {
                _hoverAmount = 1f;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled)
            {
                _anim.Start();
            }
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _pressed = false;
            _hoverTarget = 0f;
            if (!Anim.Smooth)
            {
                _hoverAmount = 0f;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled)
            {
                _anim.Start();
            }
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            _hoverAmount = Anim.Approach(_hoverAmount, _hoverTarget, 0.3f);
            bool settled = Math.Abs(_hoverTarget - _hoverAmount) < 0.001f;
            if (settled) _hoverAmount = _hoverTarget;
            Invalidate();
            if (settled) _anim.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            RectangleF r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);

            Color fill;
            Color border;
            Color text;
            if (_active)
            {
                fill = Theme.Mix(Theme.Alpha(Theme.Accent, 22), Theme.Alpha(Theme.Accent, 40), _hoverAmount);
                border = Theme.Alpha(Theme.Accent, 110);
                text = Theme.AccentBright;
            }
            else
            {
                fill = _pressed
                    ? Theme.Alpha(Theme.Accent, 54)
                    : Theme.Mix(Theme.Alpha(Theme.Accent, 28), Theme.Alpha(Theme.Accent, 48), _hoverAmount);
                border = Theme.Alpha(Theme.Accent, 120);
                text = Theme.AccentBright;
            }

            using (GraphicsPath path = Theme.RoundRect(r, Theme.Radius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (border.A > 0)
                {
                    using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
                }
            }

            string label = _active ? "Скрыть прицел" : "Показать прицел";
            SizeF textSize = g.MeasureString(label, Theme.Button);
            float totalWidth = 14f + 7f + textSize.Width;
            float startX = (Width - totalWidth) / 2f;
            float cy = Height / 2f;

            if (_active)
            {
                using (SolidBrush iconBrush = new SolidBrush(text))
                {
                    g.FillRectangle(iconBrush, startX + 1.5f, cy - 5f, 10f, 10f);
                }
            }
            else
            {
                using (SolidBrush iconBrush = new SolidBrush(text))
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(startX + 2f, cy - 6f),
                        new PointF(startX + 2f, cy + 6f),
                        new PointF(startX + 12f, cy)
                    };
                    g.FillPolygon(iconBrush, tri);
                }
            }

            using (SolidBrush textBrush = new SolidBrush(text))
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(label, Theme.Button, textBrush, startX + 21f, cy + 0.5f, sf);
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

    internal sealed class LinkButton : BufferedControl
    {
        private float _hover;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;
        private readonly PacedTimer _anim;
        public string Label = "СБРОС";

        public LinkButton()
        {
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
            Size = new Size(64, 24);
            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
        }

        private void SetHover(bool value)
        {
            _hoverFrom = _hover;
            _hoverTo = value ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hover = _hoverTo;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            float t = Anim.Progress(_hoverStart, 140);
            _hover = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(t);
            if (t >= 1f)
            {
                _hover = _hoverTo;
                _anim.Stop();
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            SetHover(false);
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Prepare(e.Graphics);
            Color color = Theme.Mix(Theme.Muted, Theme.Accent, _hover);
            Theme.DrawTextRight(e.Graphics, Label, Theme.Tiny, color, new RectangleF(0f, 0f, Width, Height));
            if (_hover > 0.01f)
            {
                using (Pen p = new Pen(Theme.Alpha(Theme.Accent, (int)(150f * _hover)), 1f))
                {
                    float textWidth = e.Graphics.MeasureString(Label, Theme.Tiny).Width;
                    e.Graphics.DrawLine(p, Width - textWidth, Height - 4f, Width, Height - 4f);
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

    internal sealed class ColorSwatch : BufferedControl
    {
        private float _hover;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;
        private readonly PacedTimer _anim;
        private bool _selected;
        private Color _color;
        private bool _custom;
        private Color _customColor;

        public Color SwatchColor { get { return _color; } }
        public bool IsCustom { get { return _custom; } }

        public ColorSwatch(Color color, bool custom)
        {
            _color = color;
            _custom = custom;
            _customColor = color;
            Cursor = Cursors.Hand;
            TabStop = false;
            Size = new Size(22, 22);
            BackColor = Color.Transparent;
            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
            Theme.ClipShape(this, 11f);
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            Invalidate();
        }

        public void SetCustomColor(Color color)
        {
            _customColor = color;
            if (_custom) Invalidate();
        }

        private void SetHover(bool value)
        {
            _hoverFrom = _hover;
            _hoverTo = value ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hover = _hoverTo;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            float t = Anim.Progress(_hoverStart, 130);
            _hover = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(t);
            if (t >= 1f)
            {
                _hover = _hoverTo;
                _anim.Stop();
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            SetHover(false);
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            float cx = Width / 2f;
            float cy = Height / 2f;

            if (_custom && !_selected)
            {
                using (SolidBrush b = new SolidBrush(Theme.SurfaceRaised))
                using (Pen p = new Pen(Theme.Mix(Theme.Border, Theme.Muted, _hover), 1f))
                {
                    g.FillEllipse(b, cx - 8f, cy - 8f, 16f, 16f);
                    g.DrawEllipse(p, cx - 8f, cy - 8f, 16f, 16f);
                }
                using (Pen plus = new Pen(Theme.Mix(Theme.Muted, Theme.Accent, _hover), 1.3f))
                {
                    plus.StartCap = LineCap.Round;
                    plus.EndCap = LineCap.Round;
                    g.DrawLine(plus, cx - 3f, cy, cx + 3f, cy);
                    g.DrawLine(plus, cx, cy - 3f, cx, cy + 3f);
                }
            }
            else
            {
                Color fill = _custom ? _customColor : _color;
                if (_selected || _hover > 0.01f)
                {
                    Color outerColor = _selected ? Theme.Accent : Theme.Alpha(Theme.Text, (int)(150f * _hover));
                    using (Pen outer = new Pen(outerColor, _selected ? 1.6f : 1f))
                    {
                        g.DrawEllipse(outer, cx - 9.5f, cy - 9.5f, 19f, 19f);
                    }
                }
                float swatchSize = 14f + 2f * _hover;
                float swatchOffset = swatchSize / 2f;
                using (SolidBrush b = new SolidBrush(fill))
                {
                    g.FillEllipse(b, cx - swatchOffset, cy - swatchOffset, swatchSize, swatchSize);
                }
                using (Pen edge = new Pen(Color.FromArgb(80, 255, 255, 255), 1f))
                {
                    g.DrawEllipse(edge, cx - swatchOffset, cy - swatchOffset, swatchSize, swatchSize);
                }
                if (_custom)
                {
                    using (Pen plus = new Pen(Color.FromArgb(175, 8, 12, 16), 1.3f))
                    {
                        plus.StartCap = LineCap.Round;
                        plus.EndCap = LineCap.Round;
                        g.DrawLine(plus, cx - 2f, cy, cx + 2f, cy);
                        g.DrawLine(plus, cx, cy - 2f, cx, cy + 2f);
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
}