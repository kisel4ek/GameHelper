using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Эффекты экрана: цветокоррекция через аппаратную кривую гаммы.
    /// Раньше здесь была вкладка «Цвет» с полупрозрачной плёнкой поверх окна —
    /// она заменена на настоящий грейдинг без оверлеев.
    /// </summary>
    internal sealed class ScreenFilterPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly ActionButton _preset0;
        private readonly ActionButton _preset1;
        private readonly ActionButton _preset2;
        private readonly ActionButton _preset3;
        private readonly ActionButton _preset4;
        private readonly ActionButton _preset5;
        private readonly ActionButton _preset6;
        private readonly LabeledToggle _enabled;
        private readonly ChoiceRow _scope;
        private readonly LabeledSlider _brightness;
        private readonly LabeledSlider _contrast;
        private readonly LabeledSlider _gamma;
        private readonly LabeledSlider _shadows;
        private readonly LabeledSlider _highlights;
        private readonly LabeledSlider _temperature;
        private readonly LabeledSlider _tint;
        private readonly ActionButton _reset;
        private readonly ActionButton _compare;
        private readonly UiText _status;
        private bool _loading;

        public event EventHandler Changed;

        public ScreenFilterPage(AppPreferences prefs)
            : base("Эффекты", "Цветокоррекция экрана без внедрения в игру")
        {
            _prefs = prefs;
            _loading = true;

            _enabled = new LabeledToggle("Включить цветокоррекцию", _prefs.GradeEnabled);
            _enabled.SetBounds(34, 84, 604, 28);
            _enabled.ValueChanged += delegate
            {
                _prefs.GradeEnabled = _enabled.On;
                RefreshStatus();
                RaiseChanged();
            };
            Controls.Add(_enabled);

            _brightness = MakeSlider("Яркость", "%", -50, 50, _prefs.GradeBrightness, 122);
            _contrast = MakeSlider("Контраст", "%", -50, 50, _prefs.GradeContrast, 166);
            _gamma = MakeSlider("Гамма", "%", 50, 200, _prefs.GradeGamma, 210);
            _shadows = MakeSlider("Тени", "%", 0, 100, _prefs.GradeShadows, 254);
            _highlights = MakeSlider("Света", "%", 0, 100, _prefs.GradeHighlights, 298);
            _temperature = MakeSlider("Температура", "", -100, 100, _prefs.GradeTemperature, 342);
            _tint = MakeSlider("Оттенок", "", -100, 100, _prefs.GradeTint, 386);

            _reset = new ActionButton("Сбросить кривую", ActionKind.Soft);
            _reset.SetBounds(34, 438, 294, 38);
            _reset.Click += delegate { ApplyPreset(0, true); };
            Controls.Add(_reset);

            _compare = new ActionButton("Сравнить с оригиналом", ActionKind.Ghost);
            _compare.SetBounds(344, 438, 294, 38);
            _compare.MouseDown += delegate { ColorGrade.Restore(); _comparing = true; };
            _compare.MouseUp += delegate { _comparing = false; RaiseChanged(); };
            _compare.MouseLeave += delegate { if (_comparing) { _comparing = false; RaiseChanged(); } };
            Controls.Add(_compare);

            _status = new UiText("Подберите пресет или подстройте кривую вручную.");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 486, 604, 42);
            Controls.Add(_status);

            _preset0 = MakePresetButton(0, 82);
            _preset1 = MakePresetButton(1, 124);
            _preset2 = MakePresetButton(2, 166);
            _preset3 = MakePresetButton(3, 208);
            _preset4 = MakePresetButton(4, 250);
            _preset5 = MakePresetButton(5, 292);
            _preset6 = MakePresetButton(6, 334);

            _scope = new ChoiceRow("Область действия", new string[] { "Весь ПК", "Только выбранная игра" }, _prefs.GradeGameOnly ? 1 : 0);
            _scope.SetBounds(690, 384, 320, 34);
            _scope.ValueChanged += delegate
            {
                _prefs.GradeGameOnly = _scope.SelectedIndex == 1;
                RefreshStatus();
                RaiseChanged();
            };
            Controls.Add(_scope);

            _loading = false;
            RefreshStatus();
        }

        private bool _comparing;

        private LabeledSlider MakeSlider(string title, string suffix, int min, int max, int value, int y)
        {
            LabeledSlider slider = new LabeledSlider(title, suffix, min, max, value);
            slider.SetBounds(34, y, 604, 34);
            slider.ValueChanged += delegate
            {
                if (_loading) return;
                _prefs.GradeBrightness = _brightness.Value;
                _prefs.GradeContrast = _contrast.Value;
                _prefs.GradeGamma = _gamma.Value;
                _prefs.GradeShadows = _shadows.Value;
                _prefs.GradeHighlights = _highlights.Value;
                _prefs.GradeTemperature = _temperature.Value;
                _prefs.GradeTint = _tint.Value;
                _prefs.GradePreset = -1;
                RaiseChanged();
                Invalidate();
            };
            Controls.Add(slider);
            return slider;
        }

        private ActionButton MakePresetButton(int index, int y)
        {
            ActionButton button = new ActionButton(GradePreset.Names[index], ActionKind.Soft);
            button.SetBounds(690, y, 320, 34);
            button.Click += delegate { ApplyPreset(index, true); };
            Controls.Add(button);
            return button;
        }

        private void ApplyPreset(int index, bool applyNow)
        {
            GradePreset.Values v = GradePreset.Get(index);
            _prefs.GradePreset = index;
            _prefs.GradeBrightness = v.Brightness;
            _prefs.GradeContrast = v.Contrast;
            _prefs.GradeGamma = Math.Max(50, Math.Min(200, v.Gamma));
            _prefs.GradeShadows = v.Shadows;
            _prefs.GradeHighlights = v.Highlights;
            _prefs.GradeTemperature = v.Temperature;
            _prefs.GradeTint = v.Tint;
            _prefs.GradeEnabled = index != 0 ? true : _prefs.GradeEnabled;
            LoadValues();
            if (applyNow) RaiseChanged();
            Invalidate();
        }

        private void LoadValues()
        {
            _loading = true;
            _brightness.Value = _prefs.GradeBrightness;
            _contrast.Value = _prefs.GradeContrast;
            _gamma.Value = _prefs.GradeGamma;
            _shadows.Value = _prefs.GradeShadows;
            _highlights.Value = _prefs.GradeHighlights;
            _temperature.Value = _prefs.GradeTemperature;
            _tint.Value = _prefs.GradeTint;
            _enabled.SetOnSilent(_prefs.GradeEnabled);
            _scope.SetIndexSilent(_prefs.GradeGameOnly ? 1 : 0);
            _loading = false;
            RefreshStatus();
        }

        public void RefreshFromModel()
        {
            LoadValues();
            Invalidate();
        }

        public void RefreshStatus()
        {
            if (_status == null) return;
            string text;
            Color color;
            if (!_prefs.GradeEnabled)
            {
                text = "Кривая выключена — экран в исходном состоянии.";
                color = Theme.Muted;
            }
            else if (ColorGrade.Active)
            {
                text = "Кривая применена к дисплею" +
                    (_prefs.GradeGameOnly ? " и держится только при игре в фокусе." : ".") +
                    " Оверлеев и потери кадров нет.";
                color = Theme.Accent;
            }
            else
            {
                text = "Включено. Кривая применится, когда игра окажется в фокусе.";
                color = Theme.TextSoft;
            }
            _status.Text = text;
            _status.TextColor = color;
            _status.Invalidate();
        }

        private void RaiseChanged()
        {
            RefreshStatus();
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0f, 0f, Width, Height), Theme.Bg, Theme.BgDeep, 35f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF left = new RectangleF(16f, 8f, 640f, 650f);
            RectangleF right = new RectangleF(672f, 8f, 356f, 650f);
            DrawCard(g, left, "ЦВЕТОКОРРЕКЦИЯ", "Кривая гаммы видеокарты", Theme.Accent);
            DrawCard(g, right, "ПРЕСЕТЫ", "Готовый профиль", Theme.Accent);

            DrawCurvePreview(g, new RectangleF(34f, 540f, 604f, 58f));

            Theme.DrawText(g, "КАК ЭТО РАБОТАЕТ", Theme.Tiny, Theme.Accent, 690f, 434f);
            Theme.DrawText(g, "Кривая уходит прямо в видеокарту,", Theme.Small, Theme.TextSoft, 690f, 456f);
            Theme.DrawText(g, "поэтому нет ни оверлея, ни потери кадров.", Theme.Small, Theme.TextSoft, 690f, 474f);
            Theme.DrawText(g, "Работает в оконном и безрамочном режиме.", Theme.Small, Theme.TextSoft, 690f, 492f);

            Theme.DrawText(g, "ОГРАНИЧЕНИЯ", Theme.Tiny, Theme.MutedDim, 690f, 526f);
            Theme.DrawText(g, "Эксклюзивный fullscreen и HDR", Theme.Small, Theme.Muted, 690f, 548f);
            Theme.DrawText(g, "игнорируют таблицу гаммы.", Theme.Small, Theme.Muted, 690f, 566f);
            Theme.DrawText(g, "Motion blur и резкость требуют", Theme.Small, Theme.Muted, 690f, 584f);
            Theme.DrawText(g, "доступа к кадру внутри игры.", Theme.Small, Theme.Muted, 690f, 602f);
        }

        private void DrawCurvePreview(Graphics g, RectangleF rect)
        {
            ushort[] ramp = new ushort[768];
            ColorGrade.Build(_prefs.GradeBrightness, _prefs.GradeContrast, _prefs.GradeGamma,
                _prefs.GradeShadows, _prefs.GradeHighlights, _prefs.GradeTemperature, _prefs.GradeTint, ramp);

            using (Bitmap strip = new Bitmap(256, 1))
            {
                for (int i = 0; i < 256; i++)
                {
                    strip.SetPixel(i, 0, Color.FromArgb(ramp[i] / 256, ramp[i + 256] / 256, ramp[i + 512] / 256));
                }
                using (GraphicsPath path = Theme.RoundRect(rect, Theme.ControlRadius))
                {
                    Region old = g.Clip;
                    g.SetClip(path);
                    InterpolationMode oldMode = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(strip, rect);
                    g.InterpolationMode = oldMode;
                    g.Clip = old;
                    using (Pen pen = new Pen(Theme.BorderSoft, 1f)) g.DrawPath(pen, path);
                }
            }

            Theme.DrawText(g, "чёрный", Theme.MonoSmall, Theme.MutedDim, rect.X + 2f, rect.Y + rect.Height + 6f);
            Theme.DrawText(g, "белый", Theme.MonoSmall, Theme.MutedDim, rect.Right - 42f, rect.Y + rect.Height + 6f);
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            Invalidate(true);
        }
    }
}