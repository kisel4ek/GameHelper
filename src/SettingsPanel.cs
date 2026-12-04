using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class LabeledSlider : BufferedControl
    {
        private readonly int _min;
        private int _max;
        private int _step;
        private int _value;
        private bool _dragging;
        private bool _hover;
        private float _hoverAmount;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;
        private readonly PacedTimer _anim;
        private readonly string _title;
        private readonly string _suffix;

        public event EventHandler ValueChanged;

        public LabeledSlider(string title, string suffix, int min, int max, int value)
        {
            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
            _title = title;
            _suffix = suffix;
            _min = min;
            _max = Math.Max(min + 1, max);
            _step = 1;
            _value = Math.Max(min, Math.Min(max, value));
            BackColor = Color.Transparent;
            Height = 34;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public int Minimum { get { return _min; } }

        public int Maximum
        {
            get { return _max; }
            set { _max = Math.Max(_min + 1, value); if (_value > _max) Value = _max; Invalidate(); }
        }

        public int Step
        {
            get { return _step; }
            set { _step = Math.Max(1, value); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(_min, Math.Min(_max, value));
                if (_step > 1)
                {
                    v = _min + (int)Math.Round((v - _min) / (double)_step) * _step;
                    v = Math.Max(_min, Math.Min(_max, v));
                }
                if (v == _value) return;
                _value = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Ширина подписи: длинные названия (например, «Масштаб картинки»)
        /// задают её вручную, иначе подпись подрезается дорожкой.</summary>
        public float LabelWidth = 106f;

        private RectangleF TrackRect
        {
            get
            {
                float left = Math.Max(106f, LabelWidth);
                float right = Width - 49f;
                return new RectangleF(left, Height / 2f - 1.5f, Math.Max(20f, right - left), 3f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);

            Theme.DrawText(g, _title, Theme.Small, Theme.Mix(Theme.Muted, Theme.TextSoft, _hoverAmount), 0f, Height / 2f - 9f);
            RectangleF t = TrackRect;

            using (GraphicsPath basePath = Theme.RoundRect(t, t.Height / 2f))
            using (SolidBrush baseBrush = new SolidBrush(Color.FromArgb(44, 46, 51)))
            {
                g.FillPath(baseBrush, basePath);
            }

            float ratio = (_value - _min) / (float)(_max - _min);
            float thumbX = t.X + ratio * (t.Width - 1f);
            if (thumbX > t.X + 1f)
            {
                RectangleF fill = new RectangleF(t.X, t.Y, Math.Max(2f, thumbX - t.X), t.Height);
                using (GraphicsPath fillPath = Theme.RoundRect(fill, fill.Height / 2f))
                using (LinearGradientBrush fillBrush = Theme.AccentBrush(fill, 0f))
                {
                    g.FillPath(fillBrush, fillPath);
                }
            }

            // Кружок ползунка плавно растёт на 2 px под курсором.
            float knobSize = 12f + 2f * _hoverAmount;
            float knobX = thumbX - knobSize / 2f;
            float knobY = Height / 2f - knobSize / 2f;
            if (_hoverAmount > 0.02f)
            {
                Theme.DrawGlow(g, new RectangleF(knobX, knobY, knobSize, knobSize), knobSize / 2f,
                    Theme.Accent, (int)(70f * _hoverAmount), 4f);
            }
            using (SolidBrush knobBrush = new SolidBrush(Color.White))
            {
                g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
            }
            using (Pen edge = new Pen(_hoverAmount > 0.02f ? Theme.Alpha(Theme.AccentBright, 200) : Theme.Bg, _hoverAmount > 0.02f ? 2f : 1f))
            {
                g.DrawEllipse(edge, knobX, knobY, knobSize, knobSize);
            }

            string text = _value.ToString() + _suffix;
            Theme.DrawTextRight(g, text, Theme.MonoSmall, Theme.Mix(Theme.Muted, Theme.Text, _dragging ? 1f : _hoverAmount), new RectangleF(Width - 46f, Height / 2f - 9f, 46f, 20f));
        }

        private void SetHover(bool on)
        {
            _hover = on;
            _hoverFrom = _hoverAmount;
            _hoverTo = on ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hoverAmount = _hoverTo;
                Invalidate();
                return;
            }
            if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            float t = Anim.Progress(_hoverStart, 130);
            _hoverAmount = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(t);
            Invalidate();
            if (t >= 1f)
            {
                _hoverAmount = _hoverTo;
                _anim.Stop();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            SetHover(true);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!_dragging) SetHover(false);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                SetByMouse(e.X);
            }
            base.OnMouseDown(e);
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

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetByMouse(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        private void SetByMouse(int x)
        {
            RectangleF t = TrackRect;
            float ratio = (x - t.X) / Math.Max(1f, t.Width);
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            Value = _min + (int)Math.Round(ratio * (_max - _min));
        }
    }

    internal sealed class LabeledToggle : BufferedControl
    {
        private bool _on;
        private float _hoverAmount;
        private float _hoverFrom;
        private float _hoverTo;
        private int _hoverStart;
        private float _knob;
        private float _knobTarget;
        private readonly string _title;
        private readonly PacedTimer _anim;
        public event EventHandler ValueChanged;

        public LabeledToggle(string title, bool on)
        {
            _title = title;
            _on = on;
            _knob = on ? 1f : 0f;
            _knobTarget = _knob;
            BackColor = Color.Transparent;
            Height = 28;
            TabStop = false;
            Cursor = Cursors.Hand;

            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
        }

        private int _knobStart;
        private float _knobFrom;

        public bool On
        {
            get { return _on; }
            set
            {
                if (_on == value) return;
                _on = value;
                _knobFrom = _knob;
                _knobTarget = value ? 1f : 0f;
                _knobStart = Environment.TickCount;
                if (!Anim.Smooth)
                {
                    _knob = _knobTarget;
                    _hoverAmount = _hoverTo;
                    _anim.Stop();
                }
                else if (!_anim.Enabled)
                {
                    _anim.Start();
                }
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public void SetOnSilent(bool value)
        {
            _on = value;
            _knob = value ? 1f : 0f;
            _knobTarget = _knob;
            _anim.Stop();
            Invalidate();
        }

        private void SetHover(bool value)
        {
            _hoverFrom = _hoverAmount;
            _hoverTo = value ? 1f : 0f;
            _hoverStart = Environment.TickCount;
            if (!Anim.Smooth)
            {
                _hoverAmount = _hoverTo;
                _anim.Stop();
                Invalidate();
            }
            else if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            if (Math.Abs(_knob - _knobTarget) > 0.001f)
            {
                // EaseOutBack даёт лёгкий пружинный проскок бегунка.
                float t = Anim.Progress(_knobStart, 220);
                float eased = Anim.EaseOutBack(t);
                if (eased > 1.04f) eased = 1.04f;
                if (eased < 0f) eased = 0f;
                _knob = _knobFrom + (_knobTarget - _knobFrom) * eased;
                if (_knob > 1f) _knob = 1f;
                if (t >= 1f) _knob = _knobTarget;
                else moving = true;
            }

            float ht = Anim.Progress(_hoverStart, 140);
            _hoverAmount = _hoverFrom + (_hoverTo - _hoverFrom) * Anim.EaseOutQuad(ht);
            if (ht >= 1f) _hoverAmount = _hoverTo;
            else moving = true;

            Invalidate();
            if (!moving) _anim.Stop();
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

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) On = !On;
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            Theme.DrawText(g, _title, Theme.Body, Theme.Mix(Theme.Muted, Theme.TextSoft, _hoverAmount), 0f, Height / 2f - 9f);

            RectangleF track = new RectangleF(Width - 36f, Height / 2f - 9f, 36f, 18f);

            // Включённый тумблер мягко светится акцентом — видно издалека.
            if (_knob > 0.05f)
            {
                Theme.DrawGlow(g, track, 9f, Theme.AccentTo, (int)(52f * _knob), 8f);
            }

            // Цвет перетекает от Surface к акценту вместе с бегунком.
            Color fill = Theme.Mix(Theme.SurfaceRaised, Theme.AccentFrom, _knob);
            if (_hoverAmount > 0f) fill = Theme.Mix(fill, Color.White, 0.06f * _hoverAmount);
            using (GraphicsPath path = Theme.RoundRect(track, 9f))
            {
                using (SolidBrush b = new SolidBrush(fill))
                {
                    g.FillPath(b, path);
                }
                if (_knob > 0.05f)
                {
                    using (SolidBrush tint = new SolidBrush(Color.FromArgb((int)(150f * _knob), Theme.AccentTo)))
                    {
                        g.FillPath(tint, path);
                    }
                }
                using (Pen pen = new Pen(Color.FromArgb(_knob > 0.5f ? 90 : 24, 255, 255, 255), 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            float knobSize = 12f + _knob * 1.5f;
            float knobX = track.X + 3f + _knob * (track.Width - knobSize - 4f);
            RectangleF knobRect = new RectangleF(knobX, track.Y + (track.Height - knobSize) / 2f, knobSize, knobSize);
            using (SolidBrush knob = new SolidBrush(Color.White))
            {
                g.FillEllipse(knob, knobRect);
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

    /// <summary>
    /// Строка бинда: клик по строке переводит её в режим записи — следующая
    /// клавиша или кнопка мыши становится биндом. Без модальных окон: нажатия
    /// ловит сама строка (GetAsyncKeyState, 60 кадров/с), поэтому режим работает
    /// независимо от фокуса. ЛКМ/ПКМ записываются только по самой строке,
    /// остальные клавиши — при курсоре над окном приложения, Mouse 4/5 — глобально.
    /// Правый клик по строке вне записи — сброс бинда.
    /// </summary>
    internal sealed class BindRow : BufferedControl
    {
        private readonly string _title;
        private readonly string _captureTitle;
        private HoldHidePreset _preset;
        private int _vk;
        private bool _hover;
        private bool _capturing;
        private int _captureWarm;
        private readonly PacedTimer _cap;

        public event EventHandler BindChanged;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT p);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        public BindRow(string title, string captureTitle, HoldHidePreset preset, int vk)
        {
            _title = title;
            _captureTitle = captureTitle;
            _preset = preset;
            _vk = vk;
            BackColor = Color.Transparent;

            _cap = new PacedTimer();
            _cap.Interval = Anim.FrameMs;
            _cap.Tick += OnCapPoll;
        }

        public void Init(HoldHidePreset preset, int vk)
        {
            _preset = preset;
            _vk = vk;
            _capturing = false;
            _cap.Stop();
            Invalidate();
        }

        public HoldHidePreset Preset { get { return _preset; } }
        public int Vk { get { return _vk; } }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_capturing)
            {
                // Клик в режиме записи: ЛКМ/ПКМ по строке — записать её как бинд,
                // клик мимо строки — отмена.
                if (e.Button == MouseButtons.Left) CaptureVk(0x01);
                else if (e.Button == MouseButtons.Right) CaptureVk(0x02);
                else CancelCapture();
            }
            else
            {
                if (e.Button == MouseButtons.Left) StartCapture();
                else if (e.Button == MouseButtons.Right) Clear();
            }
            base.OnMouseUp(e);
        }

        private void StartCapture()
        {
            _capturing = true;
            _captureWarm = Environment.TickCount + 350; // клик-инициатор не должен записаться
            _cap.Start();
            Invalidate();
        }

        private void CancelCapture()
        {
            _capturing = false;
            _cap.Stop();
            Invalidate();
        }

        private void CaptureVk(int vk)
        {
            _capturing = false;
            _cap.Stop();
            _preset = HoldHidePreset.Custom;
            _vk = vk;
            Invalidate();
            Raise();
        }

        private void Clear()
        {
            _preset = HoldHidePreset.Off;
            _vk = 0;
            Invalidate();
            Toast.Show("Бинд сброшен");
            Raise();
        }

        private void Raise()
        {
            if (BindChanged != null) BindChanged(this, EventArgs.Empty);
        }

        /// <summary>Опрос нажатий в режиме записи.</summary>
        private void OnCapPoll(object sender, EventArgs e)
        {
            if (Disposing || IsDisposed || !_capturing) return;
            if (Environment.TickCount < _captureWarm) return;

            POINT cur = new POINT();
            GetCursorPos(out cur);

            Form form = FindForm();
            Rectangle formBounds = form != null ? form.Bounds : Rectangle.Empty;
            Rectangle rowBounds = Rectangle.Empty;
            if (Parent != null)
            {
                Point tl = Parent.PointToScreen(Location);
                rowBounds = new Rectangle(tl.X, tl.Y, Width, Height);
            }
            bool overRow = rowBounds.Contains(cur.X, cur.Y);
            bool overApp = formBounds.Contains(cur.X, cur.Y);

            // Esc — отмена (курсор над приложением).
            if (overApp && (GetAsyncKeyState(0x1B) & 0x8000) != 0)
            {
                CancelCapture();
                return;
            }

            // ЛКМ/ПКМ: только по самой строке.
            if (overRow)
            {
                if ((GetAsyncKeyState(0x01) & 0x8000) != 0) { CaptureVk(0x01); return; }
                if ((GetAsyncKeyState(0x02) & 0x8000) != 0) { CaptureVk(0x02); return; }
            }

            // Средняя и боковые кнопки мыши — явное намерение, ловим глобально.
            if ((GetAsyncKeyState(0x04) & 0x8000) != 0) { CaptureVk(0x04); return; }
            if ((GetAsyncKeyState(0x05) & 0x8000) != 0) { CaptureVk(0x05); return; }
            if ((GetAsyncKeyState(0x06) & 0x8000) != 0) { CaptureVk(0x06); return; }

            // Клавиатура — только когда курсор над окном приложения:
            // набор текста в других программах не забивает бинд.
            if (overApp)
            {
                for (int vk = 0x08; vk <= 0xFE; vk++)
                {
                    if (IsSkipped(vk)) continue;
                    if ((GetAsyncKeyState(vk) & 0x8000) != 0) { CaptureVk(vk); return; }
                }
            }
        }

        private static bool IsSkipped(int vk)
        {
            if (vk <= 0x02) return true;                 // ЛКМ/ПКМ обрабатываются отдельно
            if (vk >= 0x10 && vk <= 0x14) return true;   // модификаторы
            if (vk >= 0x5B && vk <= 0x5C) return true;   // Win
            if (vk >= 0xA0 && vk <= 0xA5) return true;   // Shift/Ctrl/Alt слева и справа
            if (vk >= 0xE0 && vk <= 0xE8) return true;   // резервные
            return false;
        }

        public string Label()
        {
            if (_capturing) return "Нажми клавишу...";
            if (_preset == HoldHidePreset.Custom) return KeyCaptureDialog.Name(_vk);
            switch (_preset)
            {
                case HoldHidePreset.F9: return "F9";
                case HoldHidePreset.F7: return "F7";
                case HoldHidePreset.RightAlt: return "Right Alt";
                case HoldHidePreset.Mouse4: return "Mouse 4";
                case HoldHidePreset.Mouse5: return "Mouse 5";
            }
            return "Выключено";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            Theme.DrawText(g, _title, Theme.Body, _hover || _capturing ? Theme.TextSoft : Theme.Muted, 0f, Height / 2f - 9f);

            RectangleF pill = new RectangleF(Math.Max(96f, Width * 0.42f) + 6f, 3f, Width - Math.Max(96f, Width * 0.42f) - 6f, Height - 6f);
            Color fill = _capturing ? Theme.SurfaceHover : (_hover ? Theme.SurfaceHover : Theme.SurfaceRaised);
            using (GraphicsPath path = Theme.RoundRect(pill, Theme.RadiusSmall))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
                using (Pen pen = new Pen(_capturing ? Theme.Accent : (_hover ? Theme.Border : Theme.BorderSoft), _capturing ? 1.6f : 1f))
                    g.DrawPath(pen, path);
            }
            bool bound = _preset != HoldHidePreset.Off;
            Theme.DrawTextCentered(g, Label(), Theme.MonoBold, _capturing ? Theme.Accent : (_hover ? Theme.Text : (bound ? Theme.TextSoft : Theme.Muted)),
                new RectangleF(pill.X + 16f, pill.Y, pill.Width - 32f, pill.Height));
        }
    }

    internal sealed class ChoiceRow : BufferedControl
    {
        private readonly string _title;
        private string[] _options;
        private int _index;
        private bool _hover;
        public event EventHandler ValueChanged;

        public ChoiceRow(string title, string[] options, int index)
        {
            _title = title;
            _options = options != null && options.Length > 0 ? options : new string[] { "" };
            _index = Math.Max(0, Math.Min(_options.Length - 1, index));
            BackColor = Color.Transparent;
            Height = 34;
            TabStop = false;
            Cursor = Cursors.Hand;
        }

        public int SelectedIndex
        {
            get { return _index; }
            set
            {
                int next = Math.Max(0, Math.Min(_options.Length - 1, value));
                if (_index == next) return;
                _index = next;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public void SetIndexSilent(int index)
        {
            _index = Math.Max(0, Math.Min(_options.Length - 1, index));
            Invalidate();
        }

        /// <summary>Заменяет подпись одной опции (например, «Своё...» → «F8»).</summary>
        public void SetOptionText(int index, string text)
        {
            if (index < 0 || index >= _options.Length || string.IsNullOrEmpty(text)) return;
            string[] copy = (string[])_options.Clone();
            copy[index] = text;
            _options = copy;
            Invalidate();
        }

        public void SetOptions(string[] options, int index)
        {
            if (options == null || options.Length == 0) return;
            _options = options;
            SetIndexSilent(index);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        /// <summary>
        /// Ширина колонки подписи: раньше было жёстко 98 px, и длинные подписи
        /// уходили под плашку значения и обрезались.
        /// </summary>
        private float LabelWidth()
        {
            return Math.Min(238f, Math.Max(96f, Width * 0.42f));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                float lw = LabelWidth();
                if (e.X >= lw + 6f)
                {
                    int mid = (int)(lw + 6f + (Width - lw - 6f) / 2f);
                    SelectedIndex += e.X < mid ? -1 : 1;
                    if (_index < 0) SelectedIndex = _options.Length - 1;
                    if (_index >= _options.Length) SelectedIndex = 0;
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            Theme.DrawText(g, _title, Theme.Body, _hover ? Theme.TextSoft : Theme.Muted, 0f, Height / 2f - 9f);

            float labelW = LabelWidth();
            RectangleF pill = new RectangleF(labelW + 6f, 3f, Width - labelW - 6f, Height - 6f);
            Color fill = _hover ? Theme.SurfaceHover : Theme.SurfaceRaised;
            using (GraphicsPath path = Theme.RoundRect(pill, Theme.RadiusSmall))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
                using (Pen pen = new Pen(_hover ? Theme.Border : Theme.BorderSoft, 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            using (Pen chevron = new Pen(_hover ? Theme.Accent : Theme.MutedDim, 1.4f))
            {
                chevron.StartCap = LineCap.Round;
                chevron.EndCap = LineCap.Round;
                float cy = Height / 2f;
                g.DrawLine(chevron, pill.X + 10f, cy - 3f, pill.X + 7f, cy);
                g.DrawLine(chevron, pill.X + 7f, cy, pill.X + 10f, cy + 3f);
                g.DrawLine(chevron, pill.Right - 10f, cy - 3f, pill.Right - 7f, cy);
                g.DrawLine(chevron, pill.Right - 7f, cy, pill.Right - 10f, cy + 3f);
            }

            string text = _options[_index];
            Theme.DrawTextCentered(g, text, Theme.MonoBold, _hover ? Theme.Text : Theme.TextSoft,
                new RectangleF(pill.X + 16f, pill.Y, pill.Width - 32f, pill.Height));
        }
    }

    internal sealed class SettingsPanel : BufferedControl
    {
        private const int TabCount = 5;
        private const int TabWidth = 82;
        private const int TabGap = 16;

        private readonly CrosshairSettings _settings;
        private readonly AppPreferences _prefs;

        private readonly LabeledSlider _size;
        private readonly LabeledSlider _thickness;
        private readonly LabeledSlider _gap;
        private readonly LabeledSlider _opacity;
        private readonly LabeledSlider _outlineWidth;
        private readonly LabeledSlider _dotSize;
        private readonly LabeledSlider _scale;
        private readonly LabeledSlider _rotation;
        private readonly LabeledSlider _glowStrength;
        private readonly LabeledSlider _offsetX;
        private readonly LabeledSlider _offsetY;

        private readonly LabeledToggle _outline;
        private readonly LabeledToggle _dot;
        private readonly LabeledToggle _glow;
        private readonly LabeledToggle _roundCaps;
        private readonly LabeledToggle _keepOnTop;
        private readonly LabeledToggle _startWithWindows;
        private readonly LabeledToggle _showOnStart;

        private readonly LinkButton _imagePick;
        private readonly LinkButton _imageClear;
        private readonly LabeledSlider _imageScale;

        private readonly ChoiceRow _mode;
        private readonly ChoiceRow _monitor;
        private readonly ChoiceRow _hotkey;
        private readonly BindRow _holdHide;
        private readonly BindRow _hideToggle;

        private readonly LinkButton _reset;
        private readonly ColorSwatch[] _swatches;
        private readonly ColorSwatch _customSwatch;
        private readonly PacedTimer _tabAnim;
        private int _activeTab;
        private int _hoverTab = -1;
        private float _tabVisual;
        private float _tabTarget;
        private bool _updating;

        public event EventHandler SettingsChanged;
        public event EventHandler ResetRequested;
        public event EventHandler PreferencesChanged;

        public SettingsPanel(CrosshairSettings settings, AppPreferences prefs)
        {
            _settings = settings;
            _prefs = prefs;
            BackColor = Theme.Bg;
            Size = new Size(590, 256);

            _size = new LabeledSlider("Размер", " px", 4, 40, settings.Size);
            _thickness = new LabeledSlider("Толщина", " px", 1, 5, settings.Thickness);
            _gap = new LabeledSlider("Зазор", " px", 0, 12, settings.Gap);
            _opacity = new LabeledSlider("Видимость", "%", 30, 100, settings.Opacity);
            _outlineWidth = new LabeledSlider("Контур", " px", 1, 5, settings.OutlineWidth);
            _dotSize = new LabeledSlider("Точка", " px", 1, 8, settings.DotSize);
            _scale = new LabeledSlider("Масштаб", "%", 50, 200, settings.Scale);
            _rotation = new LabeledSlider("Поворот", "°", 0, 359, settings.Rotation);
            _glowStrength = new LabeledSlider("Сила", "%", 0, 100, settings.GlowStrength);
            _offsetX = new LabeledSlider("Сдвиг X", " px", -300, 300, prefs.OffsetX);
            _offsetY = new LabeledSlider("Сдвиг Y", " px", -300, 300, prefs.OffsetY);

            _outline = new LabeledToggle("Обводка", settings.Outline);
            _dot = new LabeledToggle("Точка в центре", settings.ShowDot);
            _glow = new LabeledToggle("Свечение", settings.Glow);
            _roundCaps = new LabeledToggle("Круглые концы", settings.RoundCaps);
            _keepOnTop = new LabeledToggle("Удерживать поверх", prefs.KeepOnTop);
            _startWithWindows = new LabeledToggle("Запуск с Windows", prefs.StartWithWindows);
            _showOnStart = new LabeledToggle("Прицел при старте", prefs.ShowOverlayOnStart);

            _imagePick = new LinkButton();
            _imagePick.Label = "ВЫБРАТЬ PNG";
            _imageClear = new LinkButton();
            _imageClear.Label = "УБРАТЬ";
            _imageScale = new LabeledSlider("Масштаб картинки", "%", 25, 300, settings.ImageScale);
            _imageScale.LabelWidth = 150f;

            _mode = new ChoiceRow("Режим", new string[] { "Компактный", "Полный экран", "Авто" }, (int)prefs.Mode);
            _monitor = new ChoiceRow("Экран", GetMonitorOptions(), prefs.MonitorIndex);
            _hotkey = new ChoiceRow("Клавиша", new string[] { "Ctrl + Alt + X", "F8", "Insert", "Ctrl + Alt + C" }, (int)prefs.Hotkey);
            _holdHide = new BindRow("Удержание — скрыть", "БИНД: УДЕРЖАНИЕ — СКРЫТЬ", prefs.HoldHide, prefs.HoldHideCustomVk);
            _hideToggle = new BindRow("Нажатие — скрыть прицел", "БИНД: НАЖАТИЕ — СКРЫТЬ ПРИЦЕЛ", prefs.HideToggle, prefs.HideToggleCustomVk);

            _reset = new LinkButton();
            _reset.Label = "СБРОС";

            _swatches = new ColorSwatch[]
            {
                new ColorSwatch(Theme.SwatchWhite, false),
                new ColorSwatch(Theme.SwatchMint, false),
                new ColorSwatch(Theme.SwatchYellow, false),
                new ColorSwatch(Theme.SwatchCyan, false),
                new ColorSwatch(Theme.SwatchPink, false),
                new ColorSwatch(Theme.SwatchOrange, false)
            };
            _customSwatch = new ColorSwatch(settings.Color, true);

            Controls.Add(_size);
            Controls.Add(_thickness);
            Controls.Add(_gap);
            Controls.Add(_opacity);
            Controls.Add(_outlineWidth);
            Controls.Add(_dotSize);
            Controls.Add(_scale);
            Controls.Add(_rotation);
            Controls.Add(_glowStrength);
            Controls.Add(_offsetX);
            Controls.Add(_offsetY);
            Controls.Add(_outline);
            Controls.Add(_dot);
            Controls.Add(_glow);
            Controls.Add(_roundCaps);
            Controls.Add(_keepOnTop);
            Controls.Add(_startWithWindows);
            Controls.Add(_showOnStart);
            Controls.Add(_imagePick);
            Controls.Add(_imageClear);
            Controls.Add(_imageScale);
            Controls.Add(_mode);
            Controls.Add(_monitor);
            Controls.Add(_hotkey);
            Controls.Add(_holdHide);
            Controls.Add(_hideToggle);
            Controls.Add(_reset);
            for (int i = 0; i < _swatches.Length; i++) Controls.Add(_swatches[i]);
            Controls.Add(_customSwatch);

            _size.ValueChanged += OnSliderChanged;
            _thickness.ValueChanged += OnSliderChanged;
            _gap.ValueChanged += OnSliderChanged;
            _opacity.ValueChanged += OnSliderChanged;
            _outlineWidth.ValueChanged += OnSliderChanged;
            _dotSize.ValueChanged += OnSliderChanged;
            _scale.ValueChanged += OnSliderChanged;
            _rotation.ValueChanged += OnSliderChanged;
            _glowStrength.ValueChanged += OnSliderChanged;
            _offsetX.ValueChanged += OnSliderChanged;
            _offsetY.ValueChanged += OnSliderChanged;
            _outline.ValueChanged += OnToggleChanged;
            _dot.ValueChanged += OnToggleChanged;
            _glow.ValueChanged += OnToggleChanged;
            _roundCaps.ValueChanged += OnToggleChanged;
            _keepOnTop.ValueChanged += OnPreferenceToggleChanged;
            _startWithWindows.ValueChanged += OnPreferenceToggleChanged;
            _showOnStart.ValueChanged += OnPreferenceToggleChanged;
            _imagePick.Click += delegate { PickImage(); };
            _imageClear.Click += delegate { ClearImage(); };
            _imageScale.ValueChanged += OnSliderChanged;
            _mode.ValueChanged += OnChoiceChanged;
            _monitor.ValueChanged += OnChoiceChanged;
            _hotkey.ValueChanged += OnChoiceChanged;
            _holdHide.BindChanged += OnBindChanged;
            _hideToggle.BindChanged += OnBindChanged;
            _reset.Click += delegate { if (ResetRequested != null) ResetRequested(this, EventArgs.Empty); };
            for (int i = 0; i < _swatches.Length; i++)
            {
                ColorSwatch sw = _swatches[i];
                sw.Click += delegate { ChooseColor(sw.SwatchColor); };
            }
            _customSwatch.Click += OnCustomColorClick;

            _tabAnim = new PacedTimer();
            _tabAnim.Interval = 15;
            _tabAnim.Tick += OnTabAnimTick;

            RefreshFromModel();
            SetActiveTab(0, false);
            LayoutChildren();
        }

        public int ActiveTab { get { return _activeTab; } }

        public void SetActiveTab(int index, bool animate)
        {
            int next = Math.Max(0, Math.Min(TabCount - 1, index));
            _activeTab = next;
            _tabTarget = next;
            if (animate)
            {
                if (!_tabAnim.Enabled) _tabAnim.Start();
            }
            else
            {
                _tabVisual = next;
                _tabAnim.Stop();
            }
            LayoutChildren();
            Invalidate();
        }

        public void RefreshFromModel()
        {
            _updating = true;
            _size.Value = _settings.Size;
            _thickness.Value = _settings.Thickness;
            _gap.Value = _settings.Gap;
            _opacity.Value = _settings.Opacity;
            _outlineWidth.Value = _settings.OutlineWidth;
            _dotSize.Value = _settings.DotSize;
            _scale.Value = _settings.Scale;
            _rotation.Value = _settings.Rotation;
            _glowStrength.Value = _settings.GlowStrength;
            _outline.SetOnSilent(_settings.Outline);
            _dot.SetOnSilent(_settings.ShowDot);
            _glow.SetOnSilent(_settings.Glow);
            _roundCaps.SetOnSilent(_settings.RoundCaps);

            _offsetX.Value = _prefs.OffsetX;
            _offsetY.Value = _prefs.OffsetY;
            _keepOnTop.SetOnSilent(_prefs.KeepOnTop);
            _startWithWindows.SetOnSilent(_prefs.StartWithWindows);
            _showOnStart.SetOnSilent(_prefs.ShowOverlayOnStart);
            _imageScale.Value = _settings.ImageScale;
            _mode.SetIndexSilent((int)_prefs.Mode);
            _hotkey.SetIndexSilent((int)_prefs.Hotkey);
            _holdHide.Init(_prefs.HoldHide, _prefs.HoldHideCustomVk);
            _hideToggle.Init(_prefs.HideToggle, _prefs.HideToggleCustomVk);
            RefreshMonitorOptions();
            RefreshColorSelection();
            _updating = false;
            LayoutChildren();
            Invalidate();
        }

        private void RefreshMonitorOptions()
        {
            Screen[] screens = Screen.AllScreens;
            string[] options = new string[Math.Max(1, screens.Length)];
            for (int i = 0; i < options.Length; i++)
            {
                if (screens.Length == 0)
                {
                    options[i] = "Основной";
                }
                else
                {
                    string prefix = i == 0 ? "Основной · " : "Экран " + (i + 1) + " · ";
                    options[i] = prefix + screens[i].Bounds.Width + "×" + screens[i].Bounds.Height;
                }
            }
            int index = Math.Max(0, Math.Min(options.Length - 1, _prefs.MonitorIndex));
            _monitor.SetOptions(options, index);
        }

        private static string[] GetMonitorOptions()
        {
            Screen[] screens = Screen.AllScreens;
            string[] options = new string[Math.Max(1, screens.Length)];
            for (int i = 0; i < options.Length; i++)
            {
                options[i] = screens.Length == 0
                    ? "Основной"
                    : (i == 0 ? "Основной · " : "Экран " + (i + 1) + " · ") +
                      screens[i].Bounds.Width + "×" + screens[i].Bounds.Height;
            }
            return options;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_size == null || _thickness == null || _gap == null || _opacity == null ||
                _outline == null || _dot == null || _reset == null || _swatches == null || _customSwatch == null)
            {
                return;
            }

            _reset.SetBounds(Width - 86, 9, 64, 24);

            bool page0 = _activeTab == 0;
            bool page1 = _activeTab == 1;
            bool page2 = _activeTab == 2;
            bool page3 = _activeTab == 3;
            bool page4 = _activeTab == 4;

            _size.Visible = page0;
            _thickness.Visible = page0;
            _gap.Visible = page0;
            _opacity.Visible = page0;
            _outline.Visible = page0;
            _dot.Visible = page0;
            for (int i = 0; i < _swatches.Length; i++) _swatches[i].Visible = page0;
            _customSwatch.Visible = page0;

            _outlineWidth.Visible = page1;
            _dotSize.Visible = page1;
            _scale.Visible = page1;
            _rotation.Visible = page1;
            _glow.Visible = page1;
            _glowStrength.Visible = page1;
            _roundCaps.Visible = page1;

            _mode.Visible = page2;
            _monitor.Visible = page2;
            _offsetX.Visible = page2;
            _offsetY.Visible = page2;
            _keepOnTop.Visible = page2;

            _hotkey.Visible = page3;
            bool bindPages = page0 || page3;
            _holdHide.Visible = bindPages;
            _hideToggle.Visible = bindPages;
            _startWithWindows.Visible = page3;
            _showOnStart.Visible = page3;

            _imagePick.Visible = page4;
            _imageClear.Visible = page4;
            _imageScale.Visible = page4;

            if (page0)
            {
                int width = Math.Max(280, Width - 248);
                _size.SetBounds(20, 54, width, 34);
                _thickness.SetBounds(20, 92, width, 34);
                _gap.SetBounds(20, 130, width, 34);
                _opacity.SetBounds(20, 168, width, 34);

                int sx = Width - 202;
                _outline.SetBounds(sx, 110, 182, 28);
                _dot.SetBounds(sx, 144, 182, 28);
                for (int i = 0; i < _swatches.Length; i++)
                {
                    _swatches[i].SetBounds(sx + i * 26, 66, 22, 22);
                }
                _customSwatch.SetBounds(sx + _swatches.Length * 26, 66, 22, 22);
            }
            else if (page1)
            {
                _outlineWidth.SetBounds(20, 54, 280, 34);
                _dotSize.SetBounds(20, 92, 280, 34);
                _scale.SetBounds(20, 130, 280, 34);
                _rotation.SetBounds(20, 168, 280, 34);

                _glow.SetBounds(316, 54, 254, 28);
                _glowStrength.SetBounds(316, 88, 254, 34);
                _roundCaps.SetBounds(316, 126, 254, 28);
            }
            else if (page2)
            {
                _mode.SetBounds(20, 54, 550, 34);
                _monitor.SetBounds(20, 92, 550, 34);
                _offsetX.SetBounds(20, 130, 270, 34);
                _offsetY.SetBounds(300, 130, 270, 34);
                _keepOnTop.SetBounds(20, 170, 270, 28);
            }
            else if (page3)
            {
                _hotkey.SetBounds(20, 54, 550, 34);
                _holdHide.SetBounds(20, 92, 550, 34);
                _hideToggle.SetBounds(20, 130, 550, 34);
                _startWithWindows.SetBounds(20, 170, 270, 28);
                _showOnStart.SetBounds(20, 200, 270, 28);
            }
            if (page0)
            {
                // Пустое место под слайдерами вкладки «Прицел»: бинды скрытия прицела.
                _holdHide.SetBounds(20, 250, 550, 30);
                _hideToggle.SetBounds(20, 288, 550, 30);
            }
            else
            {
                _imagePick.SetBounds(20, 54, 120, 24);
                _imageClear.SetBounds(148, 54, 72, 24);
                _imageScale.SetBounds(20, 94, 540, 34);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            DrawCard(g, Theme.Surface, Theme.BorderSoft, 6f);
            DrawTabs(g);

            if (_activeTab == 0)
            {
                int dividerX = Width - 214;
                using (Pen line = new Pen(Theme.BorderSoft, 1f))
                {
                    g.DrawLine(line, dividerX, 48f, dividerX, 202f);
                }
                Theme.DrawText(g, "ЦВЕТ", Theme.Tiny, Theme.MutedDim, Width - 202f, 48f);
                using (Pen line = new Pen(Theme.BorderSoft, 1f))
                {
                    g.DrawLine(line, Width - 202f, 94f, Width - 20f, 94f);
                }
                Theme.DrawText(g, "Совет: включите обводку.", Theme.Tiny, Theme.MutedDim, Width - 202f, 182f);
            }
            else if (_activeTab == 1)
            {
                using (Pen line = new Pen(Theme.BorderSoft, 1f))
                {
                    g.DrawLine(line, 304f, 48f, 304f, 202f);
                }
                Theme.DrawText(g, "Свечение помогает", Theme.Tiny, Theme.MutedDim, 316f, 166f);
                Theme.DrawText(g, "на тёмном фоне.", Theme.Tiny, Theme.MutedDim, 316f, 178f);
            }
            else if (_activeTab == 2)
            {
                Theme.DrawText(g, "Полный экран — для безрамочного режима.", Theme.Tiny, Theme.MutedDim, 20f, 204f);
                Theme.DrawText(g, "В эксклюзивном fullscreen игра может перекрывать оверлей.", Theme.Tiny, Theme.MutedDim, 20f, 216f);
            }
            else if (_activeTab == 3)
            {
                Theme.DrawText(g, "Автозапуск добавляет приложение", Theme.Tiny, Theme.MutedDim, 20f, 236f);
                Theme.DrawText(g, "в автозагрузку Windows.", Theme.Tiny, Theme.MutedDim, 20f, 248f);
            }
            else
            {
                Theme.DrawText(g, "PNG или ICO с прозрачным фоном", Theme.Tiny, Theme.MutedDim, 20f, 138f);
                string name = string.IsNullOrEmpty(_settings.ImagePath) ? "Картинка не выбрана" : Path.GetFileName(_settings.ImagePath);
                Theme.DrawText(g, name, Theme.Tiny, string.IsNullOrEmpty(_settings.ImagePath) ? Theme.MutedDim : Theme.Accent, 20f, 154f);
                Theme.DrawText(g, "Картинка заменяет форму прицела.", Theme.Tiny, Theme.MutedDim, 20f, 176f);
            }

            Theme.DrawText(g, "Настройки сохраняются автоматически", Theme.Tiny, Theme.MutedDim, 20f, 232f);
        }

        private void DrawTabs(Graphics g)
        {
            using (Pen baseLine = new Pen(Theme.Border, 1f))
            {
                g.DrawLine(baseLine, 0f, 44f, Width, 44f);
            }

            for (int i = 0; i < TabCount; i++)
            {
                RectangleF tab = new RectangleF(20 + i * (TabWidth + TabGap), 9f, TabWidth, 35f);
                bool active = i == _activeTab;
                bool hover = i == _hoverTab;
                Theme.DrawTextCentered(
                    g,
                    TabLabel(i),
                    Theme.Tiny,
                    active ? Theme.Text : (hover ? Theme.TextSoft : Theme.Muted),
                    tab);
            }

            float x = 20f + _tabVisual * (TabWidth + TabGap);
            using (Pen underline = new Pen(Theme.Accent, 2f))
            {
                g.DrawLine(underline, x, 43f, x + TabWidth, 43f);
            }
        }

        private static string TabLabel(int index)
        {
            switch (index)
            {
                case 1: return "ЭФФЕКТЫ";
                case 2: return "ЭКРАН";
                case 3: return "ИГРА";
                case 4: return "СВОЁ";
                default: return "ПРИЦЕЛ";
            }
        }

        private void OnTabAnimTick(object sender, EventArgs e)
        {
            _tabVisual += (_tabTarget - _tabVisual) * 0.28f;
            bool settled = Math.Abs(_tabTarget - _tabVisual) < 0.006f;
            if (settled) _tabVisual = _tabTarget;
            Invalidate();
            if (settled) _tabAnim.Stop();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.X >= 20 && e.Y >= 6 && e.Y <= 44)
            {
                int index = (e.X - 20) / (TabWidth + TabGap);
                if (index >= 0 && index < TabCount && e.X <= 20 + TabCount * (TabWidth + TabGap))
                {
                    SetActiveTab(index, true);
                    return;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = -1;
            if (e.X >= 20 && e.Y >= 6 && e.Y <= 44)
            {
                int index = (e.X - 20) / (TabWidth + TabGap);
                if (index >= 0 && index < TabCount) hover = index;
            }
            if (hover != _hoverTab)
            {
                _hoverTab = hover;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverTab = -1;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        private void OnSliderChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _settings.Size = _size.Value;
            _settings.Thickness = _thickness.Value;
            _settings.Gap = _gap.Value;
            _settings.Opacity = _opacity.Value;
            _settings.OutlineWidth = _outlineWidth.Value;
            _settings.DotSize = _dotSize.Value;
            _settings.Scale = _scale.Value;
            _settings.Rotation = _rotation.Value;
            _settings.GlowStrength = _glowStrength.Value;
            _settings.ImageScale = _imageScale.Value;
            _prefs.OffsetX = _offsetX.Value;
            _prefs.OffsetY = _offsetY.Value;
            RaiseChanged();
        }

        private void OnToggleChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _settings.Outline = _outline.On;
            _settings.ShowDot = _dot.On;
            _settings.Glow = _glow.On;
            _settings.RoundCaps = _roundCaps.On;
            RaiseChanged();
        }

        private void OnPreferenceToggleChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _prefs.KeepOnTop = _keepOnTop.On;
            _prefs.StartWithWindows = _startWithWindows.On;
            _prefs.ShowOverlayOnStart = _showOnStart.On;
            RaisePreferencesChanged();
        }

        private void OnChoiceChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _prefs.Mode = (OverlayMode)_mode.SelectedIndex;
            _prefs.MonitorIndex = _monitor.SelectedIndex;
            _prefs.Hotkey = (HotkeyPreset)_hotkey.SelectedIndex;
            RaisePreferencesChanged();
        }

        private void OnBindChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            bool holdChanged = _holdHide.Preset != _prefs.HoldHide || _holdHide.Vk != _prefs.HoldHideCustomVk;
            bool toggleChanged = _hideToggle.Preset != _prefs.HideToggle || _hideToggle.Vk != _prefs.HideToggleCustomVk;
            _prefs.HoldHide = _holdHide.Preset;
            _prefs.HoldHideCustomVk = _holdHide.Vk;
            _prefs.HideToggle = _hideToggle.Preset;
            _prefs.HideToggleCustomVk = _hideToggle.Vk;
            if (holdChanged) Toast.Show("Бинд записан: " + _holdHide.Label());
            if (toggleChanged) Toast.Show("Бинд записан: " + _hideToggle.Label());
            RaisePreferencesChanged();
        }

        private void PickImage()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Своя картинка прицела";
                dialog.Filter = "Изображения (*.png;*.ico;*.bmp;*.gif)|*.png;*.ico;*.bmp;*.gif|Все файлы (*.*)|*.*";
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                _settings.ImagePath = dialog.FileName;
                _settings.ImageScale = _imageScale.Value;
                _settings.Sanitize();
                _imageScale.Value = _settings.ImageScale;
                RaiseChanged();
            }
        }

        private void ClearImage()
        {
            _settings.ImagePath = "";
            RaiseChanged();
        }

        private void ChooseColor(Color color)
        {
            _settings.Color = Color.FromArgb(255, color.R, color.G, color.B);
            RefreshColorSelection();
            RaiseChanged();
        }

        private void OnCustomColorClick(object sender, EventArgs e)
        {
            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = _settings.Color;
                dialog.AnyColor = true;
                if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    _customSwatch.SetCustomColor(dialog.Color);
                    _settings.Color = Color.FromArgb(255, dialog.Color.R, dialog.Color.G, dialog.Color.B);
                    RefreshColorSelection();
                    RaiseChanged();
                }
            }
        }

        private void RefreshColorSelection()
        {
            bool matched = false;
            for (int i = 0; i < _swatches.Length; i++)
            {
                bool same = SameColor(_swatches[i].SwatchColor, _settings.Color);
                _swatches[i].SetSelected(same);
                if (same) matched = true;
            }
            _customSwatch.SetCustomColor(_settings.Color);
            _customSwatch.SetSelected(!matched);
        }

        private static bool SameColor(Color a, Color b)
        {
            return a.R == b.R && a.G == b.G && a.B == b.B;
        }

        private void RaiseChanged()
        {
            Invalidate();
            if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
        }

        private void RaisePreferencesChanged()
        {
            Invalidate();
            if (PreferencesChanged != null) PreferencesChanged(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tabAnim.Stop();
                _tabAnim.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
