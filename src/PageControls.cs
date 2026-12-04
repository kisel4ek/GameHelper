using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Поля ввода рисуются без рамки, поэтому им нужен тёмный фон и отступ
    /// текста от края: иначе поле сливается с карточкой и выглядит пустым.
    /// </summary>
    internal static class FieldInset
    {
        private const int EmSetMargins = 0xD3;
        private const int EcLeftMargin = 0x0001;
        private const int EcRightMargin = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public static void Apply(TextBox box)
        {
            if (box == null) return;
            if (box.IsHandleCreated) Inset(box);
            box.HandleCreated += delegate { Inset(box); };
        }

        private static void Inset(TextBox box)
        {
            try
            {
                IntPtr margins = (IntPtr)((10 << 16) | 10);
                SendMessage(box.Handle, EmSetMargins, (IntPtr)(EcLeftMargin | EcRightMargin), margins);
            }
            catch
            {
            }
        }
    }

    internal enum ActionKind
    {
        Primary,
        Ghost,
        Soft,
        Danger
    }

    internal sealed class ActionButton : BufferedControl
    {
        private const int HoverMs = 140;
        private const int PressInMs = 80;
        private const int PressOutMs = 210;

        private readonly PacedTimer _anim;
        private float _hover;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;

        private float _press;
        private float _pressFrom;
        private float _pressTo;
        private int _pressStart;
        private bool _pressed;
        private int _shineStart = -10000;

        private string _caption = "Кнопка";

        public string Caption
        {
            get { return _caption; }
            set
            {
                _caption = value ?? string.Empty;
                if (Text != _caption) Text = _caption;
                Invalidate();
            }
        }

        public ActionKind Kind = ActionKind.Primary;
        public bool ShowPlay = false;
        public bool EnabledLook = true;

        public ActionButton(string caption, ActionKind kind)
        {
            Caption = caption;
            Text = caption;
            Kind = kind;
            BackColor = Color.Transparent;
            Height = 36;
            Cursor = Cursors.Hand;
            TabStop = true;
            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
            // Углы пилюли никогда не рисуются: Region отсекает всё вне формы.
            Theme.ClipShape(this, 0f);
        }

        public void SetHover(bool hover)
        {
            // Блик-полоса перезапускается каждый раз, когда курсор приходит
            // «с улицы» — на уже подсвеченной кнопке повторно не бьёт.
            if (hover && _hover < 0.05f) _shineStart = Environment.TickCount;
            _hoverFrom = _hover;
            _hoverTo = hover ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hover = _hoverTo;
                Invalidate();
                return;
            }
            if (!_anim.Enabled) _anim.Start();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!_pressed) SetHover(false);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                NotifyPagePress();
                _pressed = true;
                SetPress(1f, PressInMs);
            }
            base.OnMouseDown(e);
        }

        /// <summary>Кнопка сообщает странице о нажатии — та запускает волну.</summary>
        private void NotifyPagePress()
        {
            Control c = Parent;
            while (c != null && !(c is GamePage)) c = c.Parent;
            GamePage page = c as GamePage;
            if (page != null) page.RequestRipple(new RectangleF(Left, Top, Width, Height));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_pressed)
            {
                _pressed = false;
                SetPress(0f, PressOutMs);
            }
            base.OnMouseUp(e);
        }

        private void SetPress(float target, int ms)
        {
            _pressFrom = _press;
            _pressTo = target;
            _pressStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _press = target;
                Invalidate();
                return;
            }
            if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;

            float ht = Anim.Progress(_hoverStart, HoverMs);
            _hover = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(ht);
            if (ht < 1f) moving = true;
            else _hover = _hoverTo;

            float pt = Anim.Progress(_pressStart, _pressed ? PressInMs : PressOutMs);
            float eased = _pressed ? Anim.EaseOutCubic(pt) : Anim.EaseOutBack(pt);
            _press = _pressFrom + (_pressTo - _pressFrom) * eased;
            if (pt < 1f) moving = true;
            else _press = _pressTo;

            Invalidate();
            if (!moving) _anim.Stop();
        }

        /// <summary>КАПС-подписи приводим к Sentence case в одном месте:
        /// все кнопки приложения звучат одинаково, строки вызова не трогаем.</summary>
        private static string Display(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            bool hasLetter = false, allCaps = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!char.IsLetter(c)) continue;
                hasLetter = true;
                if (char.IsLower(c)) { allCaps = false; break; }
            }
            if (!hasLetter || !allCaps) return s;
            string lower = s.ToLowerInvariant();
            return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        }

        private string Shown()
        {
            return Display(Caption);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);

            float press = Math.Max(0f, Math.Min(1f, _press));
            float inset = press * 2f;
            RectangleF r = new RectangleF(
                1f + inset,
                1f + inset,
                Width - 2f - inset * 2f,
                Height - 2f - inset * 2f);
            if (r.Width < 6f || r.Height < 6f)
            {
                r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            }

            // Кнопка-капсула: радиус считается от высоты, а не берётся фиксированным.
            float buttonRadius = Height / 2f;

            Color text;
            if (!EnabledLook)
            {
                Theme.DrawCardSurface(g, r, buttonRadius, 0f);
                text = Theme.MutedDim;
            }
            else if (Kind == ActionKind.Primary)
            {
                Color fill = Theme.Mix(Theme.Accent, Theme.AccentBright, 0.10f + _hover * 0.14f);
                using (GraphicsPath path = Theme.RoundRect(r, buttonRadius))
                using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
                using (GraphicsPath path = Theme.RoundRect(r, buttonRadius))
                using (Pen edge = new Pen(Theme.Alpha(Color.White, 54), 1f)) g.DrawPath(edge, path);
                if (_hover > 0.01f)
                {
                    using (GraphicsPath path = Theme.RoundRect(r, buttonRadius))
                    using (SolidBrush gloss = new SolidBrush(Color.FromArgb((int)(18f * _hover), Color.White)))
                        g.FillPath(gloss, path);
                }
                DrawShine(g, r, buttonRadius);
                text = Theme.IsLight ? Color.White : Theme.BgDeep;
            }
            else
            {
                Color fill;
                if (Kind == ActionKind.Danger)
                    fill = Theme.Mix(Theme.SurfaceRaised, Theme.Alpha(Theme.Danger, 36), 0.34f + _hover * 0.36f);
                else
                    fill = Theme.Mix(Theme.Alpha(Theme.SurfaceRaised, Kind == ActionKind.Ghost ? 165 : 226), Theme.SurfaceHover, 0.25f + _hover * 0.65f);
                using (GraphicsPath p = Theme.RoundRect(r, buttonRadius))
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                Color border = Kind == ActionKind.Danger
                    ? Theme.Alpha(Theme.Danger, 80 + (int)(_hover * 55f))
                    : Theme.Alpha(Theme.Border, 165 + (int)(_hover * 55f));
                using (GraphicsPath p = Theme.RoundRect(r, buttonRadius))
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
                if (Kind != ActionKind.Danger)
                {
                    // Зеркальный блик по верхней грани стеклянной кнопки.
                    using (GraphicsPath p = Theme.RoundRect(r, buttonRadius))
                    using (LinearGradientBrush edge = new LinearGradientBrush(
                        new RectangleF(r.X, r.Y, r.Width, Math.Max(2f, r.Height)),
                        Color.FromArgb(66, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    using (Pen pen = new Pen(edge, 1f))
                        g.DrawPath(pen, p);
                }
                text = Kind == ActionKind.Danger ? Theme.Danger : Theme.Text;
            }

            // Иконка и подпись центрируются вместе.
            float iconW = ShowPlay ? 10f : 0f;
            float gap = ShowPlay ? 9f : 0f;
            string shown = Shown();
            SizeF ts = g.MeasureString(shown, Theme.BodyBold);
            float total = iconW + gap + ts.Width;
            float startX = Math.Max(8f, (Width - total) / 2f);
            float cy = Height / 2f + press * 0.8f;

            if (ShowPlay)
            {
                using (SolidBrush b = new SolidBrush(text))
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(startX, cy - 5.5f),
                        new PointF(startX, cy + 5.5f),
                        new PointF(startX + iconW, cy)
                    };
                    g.FillPolygon(b, tri);
                }
            }

            using (SolidBrush tb = new SolidBrush(text))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(shown, Theme.BodyBold, tb, startX + iconW + gap, cy, sf);
            }
        }

        /// <summary>Световая полоса пробегает по кнопке после наведения.</summary>
        private void DrawShine(Graphics g, RectangleF r, float radius)
        {
            if (r.Width < 40f) return;
            int age = Environment.TickCount - _shineStart;
            const int ShineMs = 620;
            if (age < 0 || age > ShineMs) return;
            float t = age / (float)ShineMs;
            float eased = Anim.EaseOutCubic(t);
            float bandW = Math.Max(70f, r.Width * 0.5f);
            float cx = r.X - bandW + (r.Width + bandW * 2f) * eased;
            int peak = (int)(52f * (1f - t) * Math.Min(1f, _hover * 2f));
            if (peak <= 0) return;
            RectangleF bandRect = new RectangleF(cx - bandW / 2f, r.Y - 2f, bandW, r.Height + 4f);
            using (GraphicsPath clipPath = Theme.RoundRect(r, radius))
            {
                g.SetClip(clipPath);
                using (LinearGradientBrush band = new LinearGradientBrush(bandRect,
                    Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                {
                    System.Drawing.Drawing2D.ColorBlend blend = new System.Drawing.Drawing2D.ColorBlend(3);
                    blend.Colors = new Color[]
                    {
                        Color.FromArgb(0, 255, 255, 255),
                        Color.FromArgb(peak, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    blend.Positions = new float[] { 0f, 0.5f, 1f };
                    band.InterpolationColors = blend;
                    g.FillRectangle(band, bandRect);
                }
                g.ResetClip();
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

    internal sealed class UiText : BufferedControl
    {
        public Font TextFont = Theme.Body;
        public Color TextColor = Theme.TextSoft;
        public ContentAlignment Align = ContentAlignment.MiddleLeft;
        public bool Wrap = true;
        public int LineGap = 0;

        // Круглая подложка вместо квадратного фона (например, поле «СТАТУС»).
        public bool Plate = false;
        public float PlateRadius = 10f;
        public Color PlateColor = Theme.ControlBg;
        public float PlatePad = 16f;

        private Rectangle _plateClipBounds;

        public UiText(string text)
        {
            Text = text;
            Height = 20;
            TabStop = false;
        }

        public void Set(string text, Font font, Color color)
        {
            Text = text;
            TextFont = font;
            TextColor = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);

            float pad = 0f;
            if (Plate)
            {
                if (_plateClipBounds != Bounds)
                {
                    _plateClipBounds = Bounds;
                    Theme.ClipShape(this, PlateRadius);
                }
                RectangleF area = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (GraphicsPath path = Theme.RoundRect(area, PlateRadius))
                {
                    using (SolidBrush fill = new SolidBrush(PlateColor)) g.FillPath(fill, path);
                    using (Pen pen = new Pen(Theme.BorderSoft, 1f)) g.DrawPath(pen, path);
                }
                pad = PlatePad;
            }

            using (SolidBrush b = new SolidBrush(TextColor))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                if (Wrap) sf.FormatFlags = 0;
                else sf.FormatFlags = StringFormatFlags.NoWrap;
                if (Align == ContentAlignment.MiddleCenter || Align == ContentAlignment.TopCenter || Align == ContentAlignment.BottomCenter) sf.Alignment = StringAlignment.Center;
                else if (Align == ContentAlignment.MiddleRight || Align == ContentAlignment.TopRight || Align == ContentAlignment.BottomRight) sf.Alignment = StringAlignment.Far;
                if (Align == ContentAlignment.MiddleLeft || Align == ContentAlignment.MiddleCenter || Align == ContentAlignment.MiddleRight) sf.LineAlignment = StringAlignment.Center;
                else if (Align == ContentAlignment.BottomLeft || Align == ContentAlignment.BottomCenter || Align == ContentAlignment.BottomRight) sf.LineAlignment = StringAlignment.Far;
                g.DrawString(Text ?? "", TextFont, b, new RectangleF(pad, 0f, Width - pad * 2f, Height), sf);
            }
        }
    }

    /// <summary>
    /// Контейнер страниц. Сам рисует фон и кадры перехода,
    /// поэтому при смене вкладки не нужно скрывать дочернее окно — нет моргания.
    /// </summary>
    internal sealed class PageHost : BufferedControl
    {
        public Bitmap ShotOld;
        public Bitmap ShotNew;
        public float Progress = 1f;
        public bool Sliding;

        public PageHost()
        {
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0f, 0f, Width, Height), Theme.Bg, Theme.BgDeep, 90f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            if (!Sliding || ShotOld == null || ShotNew == null) return;

            // Уходит: тает и слегка уплывает вверх. Приходит: проявляется,
            // поднимаясь на своё место — страницы «пролистываются», как стекло.
            float eased = Anim.EaseOutCubic(Progress);
            int dyNew = (int)Math.Round(14f * (1f - eased));
            int dyOld = (int)Math.Round(-10f * eased);
            int alphaOld = (int)(255f * (1f - eased * eased));
            DrawShot(g, ShotOld, dyOld, alphaOld);
            DrawShot(g, ShotNew, dyNew, (int)(255 * eased));
        }

        private void DrawShot(Graphics g, Bitmap shot, int dy, int alpha)
        {
            if (shot == null || alpha <= 0) return;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Min(1f, alpha / 255f);
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(shot, new Rectangle(0, dy, shot.Width, shot.Height),
                    0, 0, shot.Width, shot.Height, GraphicsUnit.Pixel, ia);
            }
        }
    }

    internal abstract class GamePage : BufferedControl
    {
        public string PageTitle;
        public string PageSubtitle;

        // Specular-блик рисует сама страница, а при его движении сбрасываются
        // снапшоты фона только у контролов, попавших в пятно — иначе блик
        // «запекается» в фон и оставляет шлейфы.
        private const float SpecRadius = 58f;

        private float _specAlpha;
        private RectangleF _hotCard;
        private RectangleF _blobRect;
        private int _specLastTick;
        private PacedTimer _specTimer;
        private bool _specSuppressed;

        // Волна от нажатия кнопки: кольцо летит от центра кнопки во все стороны,
        // огонёк при этом коротко разгорается шире.
        private const int RippleMs = 660;
        private int _rippleStart;
        private int _boostStart;
        private RectangleF _rippleSource;
        private RectangleF _rippleCard;

        protected GamePage(string title, string subtitle)
        {
            PageTitle = title;
            PageSubtitle = subtitle;
            BackColor = Theme.Bg;
            TabStop = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            _glassRects.Clear();
            // Свет тянется за курсором по фону страницы — карточки рисуются
            // поверх полупрозрачным стеклом, поэтому свет сквозь них виден.
            if (Visible && !DesignMode)
            {
                CursorLight.Draw(e.Graphics, this, 26, 46f, 16, 34f);
            }
        }

        protected void DrawCard(Graphics g, RectangleF rect, string kicker, string title, Color? accent)
        {
            Theme.Setup(g);
            if (!rect.IntersectsWith(g.VisibleClipBounds)) return; // дешёвая перерисовка снапшотов детей
            _glassRects.Add(rect);
            EnsureSpecTimer();
            PointF? hot = null;
            if (!_specSuppressed)
            {
                try
                {
                    Point p = PointToClient(Cursor.Position);
                    if (rect.Contains(new PointF(p.X, p.Y))) hot = new PointF(p.X, p.Y);
                }
                catch { }
            }
            SpecRing ring = default(SpecRing);
            float scale = 1f;
            if (!_specSuppressed)
            {
                scale = BlobScale();
                float rt = _rippleStart > 0 ? Anim.Progress(_rippleStart, RippleMs) : 1f;
                if (_rippleStart > 0 && rt < 1f && !_rippleCard.IsEmpty &&
                    rect.IntersectsWith(_rippleCard))
                {
                    PointF c = new PointF(
                        _rippleSource.X + _rippleSource.Width / 2f,
                        _rippleSource.Y + _rippleSource.Height / 2f);
                    float maxDist = 0f;
                    float[] cx = new float[] { _rippleCard.Left, _rippleCard.Right };
                    float[] cy = new float[] { _rippleCard.Top, _rippleCard.Bottom };
                    for (int i = 0; i < 2; i++)
                        for (int j = 0; j < 2; j++)
                        {
                            float dx = cx[i] - c.X, dy = cy[j] - c.Y;
                            maxDist = Math.Max(maxDist, (float)Math.Sqrt(dx * dx + dy * dy));
                        }
                    ring.Center = c;
                    ring.Radius = 6f + (maxDist * 0.72f + 16f) * Anim.EaseSmooth(rt);
                    ring.Alpha = 1f - rt;
                }
            }
            Theme.DrawCardSurface(g, rect, Theme.CardRadius, 0f, hot,
                _specSuppressed ? 0f : _specAlpha, scale, ring);
            float x = rect.X + 22f;
            float y = rect.Y + 20f;
            if (!string.IsNullOrEmpty(kicker))
            {
                Theme.DrawText(g, kicker.ToUpperInvariant(), Theme.Section, accent.HasValue ? accent.Value : Theme.MutedDim, x, y);
                y += 20f;
            }
            if (!string.IsNullOrEmpty(title))
            {
                Theme.DrawText(g, title, Theme.CardTitle, Theme.Text, x, y - 2f);
            }
        }

        private void EnsureSpecTimer()
        {
            if (_specTimer == null)
            {
                _specTimer = new PacedTimer();
                _specTimer.Interval = Anim.FrameMs;
                _specTimer.Tick += OnSpecTick;
            }
            if (Visible && !_specSuppressed && !_specTimer.Enabled) _specTimer.Start();
        }

        private RectangleF BlobRect()
        {
            try
            {
                Point p = PointToClient(Cursor.Position);
                float rad = Math.Min(SpecRadius, Math.Min(_hotCard.Width, _hotCard.Height) * 0.5f);
                return new RectangleF(p.X - rad, p.Y - rad, rad * 2f, rad * 2f);
            }
            catch
            {
                return RectangleF.Empty;
            }
        }

        private void OnSpecTick(object sender, EventArgs e)
        {
            if (_specSuppressed) return;

            RectangleF hit = RectangleF.Empty;
            try
            {
                Point p = PointToClient(Cursor.Position);
                for (int i = 0; i < _glassRects.Count; i++)
                {
                    if (_glassRects[i].Contains(new PointF(p.X, p.Y))) { hit = _glassRects[i]; break; }
                }
            }
            catch { }

            bool cardChanged = hit != _hotCard;
            RectangleF oldCard = _hotCard;
            _hotCard = hit;

            float target = _hotCard.IsEmpty ? 0f : 1f;
            int now = Environment.TickCount;
            float dt = _specLastTick == 0 ? (float)Anim.FrameMs : (now - _specLastTick);
            _specLastTick = now;
            if (dt > 120f) dt = 120f;
            float next = Anim.ApproachFactor(_specAlpha, target, Anim.Factor(dt, 0.22f));

            RectangleF blob = _hotCard.IsEmpty ? RectangleF.Empty : BlobRect();
            bool blobMoved = blob != _blobRect;
            RectangleF dirty = RectangleF.Union(_blobRect, blob);
            if (cardChanged)
            {
                dirty = RectangleF.Union(dirty, oldCard);
                dirty = RectangleF.Union(dirty, hit);
            }
            _blobRect = blob;
            bool alphaChanged = next != _specAlpha;
            _specAlpha = next;

            // Волна: считаем кольцо, добавляем его полосу в область перерисовки.
            float rippleT = _rippleStart > 0 ? Anim.Progress(_rippleStart, RippleMs) : 1f;
            bool rippleActive = _rippleStart > 0 && rippleT < 1f;
            if (rippleActive)
            {
                RectangleF band = RippleBand(rippleT);
                if (!band.IsEmpty) dirty = dirty.IsEmpty ? band : RectangleF.Union(dirty, band);
            }
            else if (_rippleStart > 0)
            {
                _rippleStart = 0;
            }
            bool boosting = _boostStart > 0 && Anim.Progress(_boostStart, 340) < 1f;

            // Перерисовка только при реальных изменениях: движении пятна,
            // смене карточки, анимации альфы, волне или расширении пятна.
            if (!alphaChanged && !cardChanged && !blobMoved && !rippleActive && !boosting) return;
            Rectangle dr = Rectangle.Round(dirty);
            if (dr.Width <= 0 || dr.Height <= 0) return;
            Invalidate(dr);
            RefreshChildren(dr);
            // Хвост света за курсором живёт на фоне страницы — двигаем его каждый кадр.
            Rectangle lightDirty = CursorLight.DirtyRect(this, 50f);
            if (!lightDirty.IsEmpty) Invalidate(lightDirty);
        }

        /// <summary>Полоса кольца для текущего кадра волны.</summary>
        private RectangleF RippleBand(float t)
        {
            if (_rippleCard.IsEmpty) return RectangleF.Empty;
            PointF c = new PointF(
                _rippleSource.X + _rippleSource.Width / 2f,
                _rippleSource.Y + _rippleSource.Height / 2f);
            float maxDist = 0f;
            float[] cornersX = new float[] { _rippleCard.Left, _rippleCard.Right };
            float[] cornersY = new float[] { _rippleCard.Top, _rippleCard.Bottom };
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    float dx = cornersX[i] - c.X, dy = cornersY[j] - c.Y;
                    maxDist = Math.Max(maxDist, (float)Math.Sqrt(dx * dx + dy * dy));
                }
            float r = 6f + (maxDist * 0.72f + 16f) * Anim.EaseSmooth(t);
            const float band = 18f;
            return new RectangleF(c.X - r - band, c.Y - r - band, (r + band) * 2f, (r + band) * 2f);
        }

        /// <summary>Сбрасывает фон и перерисовывает детей в области движения блика.</summary>
        private void RefreshChildren(Rectangle dirty)
        {
            dirty.Inflate(2, 2);
            for (int i = 0; i < Controls.Count; i++)
            {
                Control c = Controls[i];
                Rectangle cb = c.Bounds;
                if (!cb.IntersectsWith(dirty)) continue;
                BufferedControl bc = c as BufferedControl;
                if (bc != null) bc.InvalidateBacking();
                Rectangle local = new Rectangle(dirty.X - c.Left, dirty.Y - c.Top, dirty.Width, dirty.Height);
                local.Intersect(new Rectangle(0, 0, c.Width, c.Height));
                if (local.Width > 0 && local.Height > 0) c.Invalidate(local);
            }
        }

        /// <summary>Волна от нажатой кнопки: центр — кнопка, карточка — та, где она лежит.</summary>
        public void RequestRipple(RectangleF source)
        {
            _specLastTick = Environment.TickCount; // сброс dt: первый кадр волны без скачка

            if (_specSuppressed || !Visible) return;
            _rippleSource = source;
            _rippleCard = RectangleF.Empty;
            for (int i = 0; i < _glassRects.Count; i++)
            {
                if (_glassRects[i].IntersectsWith(source)) { _rippleCard = _glassRects[i]; break; }
            }
            if (_rippleCard.IsEmpty && !_hotCard.IsEmpty) _rippleCard = _hotCard;
            if (_rippleCard.IsEmpty) return;
            _rippleStart = Environment.TickCount;
            _boostStart = _rippleStart;
            EnsureSpecTimer();
        }

        private float BlobScale()
        {
            if (_boostStart <= 0) return 1f;
            float t = Anim.Progress(_boostStart, 460);
            if (t >= 1f) { _boostStart = 0; return 1f; }
            float sine = (float)Math.Sin(Math.PI * t); // мягкий подъём и спад без излома
            return 1f + 0.32f * sine;
        }

        /// <summary>Отключает блики (например, на время захвата страницы для слайда).</summary>
        public void SuppressSpecular(bool value)
        {
            _specSuppressed = value;
            if (value && _specAlpha > 0f)
            {
                Rectangle old = Rectangle.Round(_blobRect.IsEmpty ? _hotCard : RectangleF.Union(_blobRect, _hotCard));
                _specAlpha = 0f;
                _blobRect = RectangleF.Empty;
                if (old.Width > 0 && old.Height > 0) { Invalidate(old); RefreshChildren(old); }
            }
            if (!value && Visible) EnsureSpecTimer();
        }

        // Список стеклянных карточек текущего прохода отрисовки (для попадания курсора).
        private readonly List<RectangleF> _glassRects = new List<RectangleF>();

        protected override void Dispose(bool disposing)
        {
            if (disposing && _specTimer != null)
            {
                _specTimer.Stop();
                _specTimer.Dispose();
                _specTimer = null;
            }
            base.Dispose(disposing);
        }

            protected void DrawNote(Graphics g, string text, RectangleF rect)
        {
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Warning, 18)))
            using (GraphicsPath p = Theme.RoundRect(rect, Theme.ControlRadius)) g.FillPath(b, p);
            Theme.DrawText(g, text, Theme.Small, Theme.Muted, rect.X + 12f, rect.Y + 7f);
        }

        protected void StyleBox(TextBox box)
        {
            box.BorderStyle = BorderStyle.None;
            // Стеклянный тон как у пилюль ChoiceRow — поле не выглядит чёрной дырой.
            box.BackColor = Theme.SurfaceRaised;
            box.ForeColor = Theme.Text;
            box.Font = Theme.Body;
            box.Margin = new Padding(0);
            FieldInset.Apply(box);
            RoundControl(box);
        }

        /// <summary>Скругление 10 px для полей ввода через Region — без кастомной отрисовки.</summary>
        protected static void RoundControl(Control control)
        {
            EventHandler apply = delegate
            {
                if (control.Width <= 0 || control.Height <= 0) return;
                float radius = Math.Min(Theme.ControlRadius, Math.Min(control.Width, control.Height) / 2f - 2f);
                if (radius < 2f) return;
                using (GraphicsPath path = Theme.RoundRect(
                    new RectangleF(0f, 0f, control.Width, control.Height), radius))
                {
                    control.Region = new Region(path);
                }
            };
            control.Resize += apply;
            apply(control, EventArgs.Empty);
        }

        public virtual void ApplyPalette()
        {
            BackColor = Theme.Bg;
            Invalidate(true);
        }
    }
}
