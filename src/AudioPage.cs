using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class AudioPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly LabeledToggle _enabled;
        private readonly ChoiceRow _source;
        private readonly ChoiceRow _target;
        private readonly ChoiceRow _preset;
        private readonly LabeledSlider _sharpness;
        private readonly LabeledSlider _bass;
        private readonly LabeledSlider _volume;
        private readonly ActionButton _start;
        private readonly ActionButton _stop;
        private readonly ActionButton _test;
        private readonly UiText _status;
        private readonly Timer _meter;
        private string[] _inputs = new string[0];
        private string[] _outputs = new string[0];
        private bool _updating;

        public event EventHandler Changed;

        public AudioPage(AppPreferences prefs)
            : base("Звук", "Свой DSP вместо Equalizer APO")
        {
            _prefs = prefs;

            _enabled = new LabeledToggle("Обработка звука включена", _prefs.AudioEnhancerEnabled);
            _enabled.SetBounds(34, 88, 604, 28);
            _enabled.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioEnhancerEnabled = _enabled.On;
                if (!_enabled.On) AudioRouter.Shared.Stop();
                RefreshStatus();
                RaiseChanged();
            };
            Controls.Add(_enabled);

            _inputs = AudioDevices.Inputs();
            _outputs = AudioDevices.Outputs();
            if (string.IsNullOrEmpty(_prefs.AudioSource) && _inputs.Length > 0) _prefs.AudioSource = _inputs[0];
            if (string.IsNullOrEmpty(_prefs.AudioTarget) && _outputs.Length > 0)
            {
                string system = AudioDevices.DefaultOutput();
                _prefs.AudioTarget = AudioDevices.IndexOf(_outputs, system) >= 0 ? system : _outputs[0];
            }
            _source = new ChoiceRow("Источник · откуда берём звук", DeviceNames(_inputs), SelectDevice(_inputs, _prefs.AudioSource));
            _source.SetBounds(34, 126, 604, 34);
            _source.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioSource = _inputs[_source.SelectedIndex];
                RestartIfRunning();
                RaiseChanged();
            };
            Controls.Add(_source);

            _target = new ChoiceRow("Выход · куда отдаём обработанное", DeviceNames(_outputs), SelectDevice(_outputs, _prefs.AudioTarget));
            _target.SetBounds(34, 174, 604, 34);
            _target.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioTarget = _outputs[_target.SelectedIndex];
                RestartIfRunning();
                RaiseChanged();
            };
            Controls.Add(_target);

            _preset = new ChoiceRow("Пресет", AudioPresetWriter.PresetNames, _prefs.AudioPreset);
            _preset.SetBounds(34, 222, 604, 34);
            _preset.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioPreset = _preset.SelectedIndex;
                if (_prefs.AudioPreset != 3) ApplyPresetValues(_prefs.AudioPreset);
                Retune();
                Invalidate();
                RaiseChanged();
            };
            Controls.Add(_preset);

            _sharpness = new LabeledSlider("Резкость", " / 10", 0, 10, _prefs.AudioSharpness);
            _sharpness.SetBounds(34, 276, 604, 34);
            _sharpness.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioSharpness = _sharpness.Value;
                _prefs.AudioPreset = 3;
                _preset.SetIndexSilent(3);
                Retune();
                Invalidate();
                RaiseChanged();
            };
            Controls.Add(_sharpness);

            _bass = new LabeledSlider("Бас", " дБ", -6, 6, _prefs.AudioBass);
            _bass.SetBounds(34, 330, 604, 34);
            _bass.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioBass = _bass.Value;
                _prefs.AudioPreset = 3;
                _preset.SetIndexSilent(3);
                Retune();
                Invalidate();
                RaiseChanged();
            };
            Controls.Add(_bass);

            _volume = new LabeledSlider("Громкость", " дБ", -12, 0, _prefs.AudioVolume);
            _volume.SetBounds(34, 384, 604, 34);
            _volume.ValueChanged += delegate
            {
                if (_updating) return;
                _prefs.AudioVolume = _volume.Value;
                Retune();
                Invalidate();
                RaiseChanged();
            };
            Controls.Add(_volume);

            _start = new ActionButton("Запустить обработку", ActionKind.Primary);
            _start.SetBounds(34, 438, 294, 40);
            _start.Click += delegate { StartEngine(); };
            Controls.Add(_start);

            _stop = new ActionButton("Остановить", ActionKind.Soft);
            _stop.SetBounds(344, 438, 294, 40);
            _stop.Click += delegate
            {
                AudioRouter.Shared.Stop();
                RefreshStatus();
                Invalidate();
            };
            Controls.Add(_stop);

            _test = new ActionButton("Проверка фильтров", ActionKind.Ghost);
            _test.SetBounds(690, 470, 320, 34);
            _test.Click += delegate { RunSelfTest(); };
            Controls.Add(_test);

            _status = new UiText("");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 492, 604, 52);
            Controls.Add(_status);

            _meter = new Timer();
            _meter.Interval = 350;
            _meter.Tick += delegate
            {
                if (AudioRouter.Shared.Running) Invalidate();
            };
            _meter.Start();

            RefreshStatus();
        }

        private static string[] DeviceNames(string[] devices)
        {
            if (devices != null && devices.Length > 0) return devices;
            return new string[] { "устройства не найдены" };
        }

        private static int SelectDevice(string[] devices, string name)
        {
            if (devices == null || devices.Length == 0) return 0;
            int index = AudioDevices.IndexOf(devices, name);
            return index >= 0 ? index : 0;
        }

        public void RefreshFromModel()
        {
            _updating = true;
            _enabled.SetOnSilent(_prefs.AudioEnhancerEnabled);
            _preset.SetIndexSilent(_prefs.AudioPreset);
            _sharpness.Value = _prefs.AudioSharpness;
            _bass.Value = _prefs.AudioBass;
            _volume.Value = _prefs.AudioVolume;
            ReloadDevices();
            _updating = false;
            RefreshStatus();
            Invalidate(true);
        }

        private void ReloadDevices()
        {
            _inputs = AudioDevices.Inputs();
            _outputs = AudioDevices.Outputs();
            _source.SetOptions(DeviceNames(_inputs), SelectDevice(_inputs, _prefs.AudioSource));
            _target.SetOptions(DeviceNames(_outputs), SelectDevice(_outputs, _prefs.AudioTarget));
        }

        private void Retune()
        {
            if (!AudioRouter.Shared.Running) return;
            AudioRouter.Shared.Retune(_prefs.AudioPreset, _prefs.AudioSharpness, _prefs.AudioBass, _prefs.AudioVolume);
        }

        private void RestartIfRunning()
        {
            if (!AudioRouter.Shared.Running) return;
            StartEngine();
        }

        private void StartEngine()
        {            if (!_prefs.AudioEnhancerEnabled)
            {
                SetStatus("Сначала включите «Обработка звука включена».", Theme.Warning);
                return;
            }
            bool started = AudioRouter.Shared.Start(_prefs.AudioSource, _prefs.AudioTarget,
                _prefs.AudioPreset, _prefs.AudioSharpness, _prefs.AudioBass, _prefs.AudioVolume);
            if (!started)
            {
                SetStatus(AudioRouter.Shared.LastError, Theme.Warning);
                Invalidate();
                return;
            }
            _prefs.AudioSource = AudioRouter.Shared.Source;
            _prefs.AudioTarget = AudioRouter.Shared.Target;
            RaisedChangedSilent();
            RefreshStatus();
            Invalidate();
        }

        private void RaisedChangedSilent()
        {
            EventHandler handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void RunSelfTest()
        {
            string result = AudioRouter.SelfTest(_prefs.AudioPreset, _prefs.AudioSharpness, _prefs.AudioBass, _prefs.AudioVolume);
            SetStatus("АЧХ пресета: " + result + ".", Theme.Accent);
        }

        private void ApplyPresetValues(int preset)
        {
            int sharpness;
            int bass;
            int volume;
            AudioPresetWriter.PresetValues(preset, out sharpness, out bass, out volume);
            _updating = true;
            _sharpness.Value = sharpness;
            _bass.Value = bass;
            _volume.Value = volume;
            _prefs.AudioSharpness = sharpness;
            _prefs.AudioBass = bass;
            _prefs.AudioVolume = volume;
            _updating = false;
            Retune();
        }

        private void RefreshStatus()
        {
            if (!AudioRouter.Shared.Running)
            {
                SetStatus("Обработка остановлена. Выберите устройства и нажмите «Запустить обработку».", Theme.Muted);
                return;
            }
            string text = "Идёт: " + AudioRouter.Shared.Source + " → " + AudioRouter.Shared.Target + " · " +
                AudioRouter.Shared.Rate.ToString(CultureInfo.InvariantCulture) + " Гц · буфер " +
                ((int)(AudioRouter.Shared.BufferFrames * 1000.0 / Math.Max(1, AudioRouter.Shared.Rate))).ToString(CultureInfo.InvariantCulture) + " мс.";
            if (string.Equals(AudioRouter.Shared.Source, AudioRouter.Shared.Target, StringComparison.OrdinalIgnoreCase))
                text += " Источник и выход совпадают — будет слышно дважды.";
            string src = AudioRouter.Shared.Source.ToLowerInvariant();
            if (src.IndexOf("микрофон") >= 0 || src.IndexOf("microphone") >= 0 || src.IndexOf("вход") >= 0 || src.IndexOf("line in") >= 0)
                text += " Источник похож на микрофон: для звука игры нужен виртуальный кабель.";
            SetStatus(text, Theme.Accent);
        }

        private void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.TextColor = color;
            _status.Invalidate();
        }

        private void RaiseChanged()
        {
            EventHandler handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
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
            DrawCard(g, left, "ЗВУК", "Свой DSP вместо Equalizer APO", Theme.Accent);
            DrawCard(g, right, "АЧХ", "Что делает пресет", Theme.Accent);

            RectangleF note = new RectangleF(34f, 552f, 604f, 92f);
            using (GraphicsPath p = Theme.RoundRect(note, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Accent, 10))) g.FillPath(b, p);
            Theme.DrawText(g, "КАК ЭТО РАБОТАЕТ", Theme.Tiny, Theme.Accent, note.X + 12f, note.Y + 10f);
            Theme.DrawText(g, "1. Источник — виртуальный кабель или Stereo Mix.", Theme.Small, Theme.TextSoft, note.X + 12f, note.Y + 30f);
            Theme.DrawText(g, "2. Игра выводит звук в кабель, обработанная копия идёт в наушники.", Theme.Small, Theme.TextSoft, note.X + 12f, note.Y + 48f);
            Theme.DrawText(g, "3. Equalizer APO и драйверы не нужны: фильтры считает GameHelper.", Theme.Small, Theme.TextSoft, note.X + 12f, note.Y + 66f);

            DrawCurve(g);
            DrawLevel(g, new RectangleF(690f, 330f, 320f, 12f));
            Theme.DrawText(g, "УРОВЕНЬ НА ВЫХОДЕ", Theme.Tiny, Theme.Accent, 690f, 312f);
            Theme.DrawText(g, "ЧТО НАСТРАИВАЕТСЯ", Theme.Tiny, Theme.Accent, 690f, 366f);
            Theme.DrawText(g, "пресет: шаги, выстрелы, тихий фон", Theme.Small, Theme.TextSoft, 690f, 386f);
            Theme.DrawText(g, "резкость 0–10: подъём 2–5 кГц", Theme.Small, Theme.TextSoft, 690f, 406f);
            Theme.DrawText(g, "бас -6…+6 дБ · громкость -12…0 дБ", Theme.Small, Theme.TextSoft, 690f, 426f);
            Theme.DrawText(g, "лимитер: мягкое ограничение на 0.8", Theme.Small, Theme.TextSoft, 690f, 446f);

            RectangleF caveat = new RectangleF(690f, 524f, 320f, 116f);
            using (GraphicsPath p = Theme.RoundRect(caveat, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Accent, 14))) g.FillPath(b, p);
            Theme.DrawText(g, "БЕЗ APO", Theme.Tiny, Theme.Accent, caveat.X + 12f, caveat.Y + 10f);
            Theme.DrawText(g, "Windows не отдаёт системный звук", Theme.Tiny, Theme.TextSoft, caveat.X + 12f, caveat.Y + 32f);
            Theme.DrawText(g, "напрямую: нужен кабель или второй", Theme.Tiny, Theme.TextSoft, caveat.X + 12f, caveat.Y + 50f);
            Theme.DrawText(g, "выход. Это ограничение системы, а", Theme.Tiny, Theme.TextSoft, caveat.X + 12f, caveat.Y + 68f);
            Theme.DrawText(g, "не GameHelper. Античит не затронут.", Theme.Tiny, Theme.TextSoft, caveat.X + 12f, caveat.Y + 86f);
        }

        private void DrawLevel(Graphics g, RectangleF bar)
        {
            using (GraphicsPath p = Theme.RoundRect(bar, 6f))
            using (SolidBrush b = new SolidBrush(Theme.BgDeep)) g.FillPath(b, p);
            float level = AudioRouter.Shared.Level * 3.2f;
            if (level > 1f) level = 1f;
            if (level < 0.002f) level = 0.002f;
            RectangleF filled = new RectangleF(bar.X + 1f, bar.Y + 1f, (bar.Width - 2f) * level, bar.Height - 2f);
            using (GraphicsPath p = Theme.RoundRect(filled, 5f))
            using (LinearGradientBrush b = new LinearGradientBrush(filled, Theme.Accent, Theme.AccentBright, 0f)) g.FillPath(b, p);
            string text = AudioRouter.Shared.Running
                ? (20.0 * Math.Log10(Math.Max(0.0001, AudioRouter.Shared.Level))).ToString("0.0", CultureInfo.InvariantCulture) + " дБ · " + AudioRouter.Shared.Frames.ToString(CultureInfo.InvariantCulture) + " кадров"
                : "нет сигнала";
            Theme.DrawText(g, text, Theme.Tiny, Theme.MutedDim, bar.X, bar.Bottom + 4f);
        }

        private void DrawCurve(Graphics g)
        {
            RectangleF plot = new RectangleF(690f, 96f, 320f, 200f);
            using (GraphicsPath p = Theme.RoundRect(plot, Theme.CardRadius))
            using (SolidBrush fill = new SolidBrush(Theme.BgDeep))
            using (Pen border = new Pen(Theme.BorderSoft, 1f))
            {
                g.FillPath(fill, p);
                g.DrawPath(border, p);
            }

            float left = plot.X + 12f;
            float right = plot.Right - 12f;
            float top = plot.Y + 18f;
            float bottom = plot.Bottom - 22f;
            using (Pen grid = new Pen(Theme.Alpha(Theme.Border, 110), 1f))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = top + (bottom - top) * i / 4f;
                    g.DrawLine(grid, left, y, right, y);
                }
            }

            int preset = _prefs.AudioPreset;
            int sharp = _prefs.AudioSharpness;
            int bass = _prefs.AudioBass;
            int volume = _prefs.AudioVolume;
            PointF[] points = new PointF[64];
            for (int i = 0; i < points.Length; i++)
            {
                double frequency = 20.0 * Math.Pow(1000.0, i / (double)(points.Length - 1));
                double gain = volume;
                gain += BassCurve(frequency, bass, preset);
                gain += PeakCurve(frequency, 2600.0, sharp * 0.9, 1.1);
                gain += PeakCurve(frequency, 4300.0, sharp * 0.55, 1.2);
                if (preset == 1)
                {
                    gain += PeakCurve(frequency, 1000.0, -2, 1.0);
                    gain += PeakCurve(frequency, 2800.0, 1 + sharp * 0.3, 1.1);
                }
                if (preset == 2) gain += PeakCurve(frequency, 5200.0, 1 + sharp * 0.25, 1.3);
                double normalized = Math.Max(-12.0, Math.Min(12.0, gain));
                float x = left + (right - left) * i / (float)(points.Length - 1);
                float y = (top + bottom) / 2f - (float)(normalized / 12.0) * ((bottom - top) / 2f);
                points[i] = new PointF(x, y);
            }

            using (Pen curve = new Pen(Theme.Accent, 2f))
            {
                curve.StartCap = LineCap.Round;
                curve.EndCap = LineCap.Round;
                g.DrawLines(curve, points);
            }
            Theme.DrawText(g, "20 Гц", Theme.Tiny, Theme.MutedDim, plot.X + 10f, plot.Bottom - 18f);
            Theme.DrawText(g, "1 кГц", Theme.Tiny, Theme.MutedDim, plot.X + 140f, plot.Bottom - 18f);
            Theme.DrawText(g, "20 кГц", Theme.Tiny, Theme.MutedDim, plot.Right - 52f, plot.Bottom - 18f);
        }

        private static double BassCurve(double frequency, int bass, int preset)
        {
            if (bass == 0) return 0;
            double amount = bass;
            if (preset == 1) amount += 4;
            if (preset == 2) amount -= 3;
            return amount / (1.0 + Math.Pow(frequency / 180.0, 2.0));
        }

        private static double PeakCurve(double frequency, double center, double gain, double q)
        {
            if (gain == 0) return 0;
            double octaves = Math.Log(frequency / center, 2.0) * q;
            return gain / (1.0 + octaves * octaves);
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            Invalidate(true);
        }
    }
}
