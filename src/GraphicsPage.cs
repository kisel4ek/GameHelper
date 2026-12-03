using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class GraphicsPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly AppPicker _path;
        private readonly ActionButton _browse;
        private readonly ActionButton _apply;
        private readonly ActionButton _launch;
        private readonly ActionButton _windowsApply;
        private readonly ActionButton _openGraphics;
        private readonly ActionButton _openMode;
        private readonly ActionButton _hags;
        private readonly LabeledToggle _fs;
        private readonly LabeledToggle _gpu;
        private readonly LabeledToggle _priority;
        private readonly LabeledToggle _gameMode;
        private readonly LabeledToggle _dvr;
        private readonly UiText _status;

        public event EventHandler Changed;

        public GraphicsPage(AppPreferences prefs)
            : base("Графика", "Профиль Windows для выбранной игры")
        {
            _prefs = prefs;

            _path = new AppPicker();
            _path.SetBounds(34, 88, 468, 30);
            _path.SetPath(_prefs.GraphicsGamePath);
            _path.SelectionChanged += delegate
            {
                _prefs.GraphicsGamePath = _path.SelectedPath;
                SetStatus("Приложение выбрано. Можно применить профиль.", true);
                RaiseChanged();
            };
            Controls.Add(_path);

            _browse = new ActionButton("Обзор .exe", ActionKind.Soft);
            _browse.SetBounds(514, 88, 124, 28);
            _browse.Click += delegate { BrowseGame(); };
            Controls.Add(_browse);

            _fs = new LabeledToggle("Отключить оптимизацию полноэкранного режима", _prefs.GraphicsDisableFullscreenOpt);
            _fs.SetBounds(34, 136, 604, 28);
            _fs.ValueChanged += delegate { _prefs.GraphicsDisableFullscreenOpt = _fs.On; RaiseChanged(); };
            Controls.Add(_fs);

            _gpu = new LabeledToggle("Высокий приоритет GPU для игры", _prefs.GraphicsHighGpu);
            _gpu.SetBounds(34, 174, 604, 28);
            _gpu.ValueChanged += delegate { _prefs.GraphicsHighGpu = _gpu.On; RaiseChanged(); };
            Controls.Add(_gpu);

            _priority = new LabeledToggle("Высокий приоритет процесса при запуске", _prefs.GraphicsHighPriority);
            _priority.SetBounds(34, 212, 604, 28);
            _priority.ValueChanged += delegate { _prefs.GraphicsHighPriority = _priority.On; RaiseChanged(); };
            Controls.Add(_priority);

            _apply = new ActionButton("Применить профиль", ActionKind.Primary);
            _apply.SetBounds(34, 260, 294, 40);
            _apply.Click += delegate { ApplyProfile(); };
            Controls.Add(_apply);

            _launch = new ActionButton("Запустить игру", ActionKind.Soft);
            _launch.SetBounds(344, 260, 294, 40);
            _launch.ShowPlay = true;
            _launch.Click += delegate { LaunchGame(); };
            Controls.Add(_launch);

            _status = new UiText("Выберите открытое приложение или укажите .exe вручную.");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 316, 604, 48);
            Controls.Add(_status);

            _gameMode = new LabeledToggle("Игровой режим Windows", _prefs.GraphicsGameMode);
            _gameMode.SetBounds(690, 98, 320, 28);
            _gameMode.ValueChanged += delegate { _prefs.GraphicsGameMode = _gameMode.On; RaiseChanged(); };
            Controls.Add(_gameMode);

            _dvr = new LabeledToggle("Отключить Game DVR", _prefs.GraphicsDisableDvr);
            _dvr.SetBounds(690, 136, 320, 28);
            _dvr.ValueChanged += delegate { _prefs.GraphicsDisableDvr = _dvr.On; RaiseChanged(); };
            Controls.Add(_dvr);

            _windowsApply = new ActionButton("Применить к Windows", ActionKind.Primary);
            _windowsApply.SetBounds(690, 182, 320, 38);
            _windowsApply.Click += delegate { ApplyWindows(); };
            Controls.Add(_windowsApply);

            _openGraphics = new ActionButton("Параметры графики Windows", ActionKind.Ghost);
            _openGraphics.SetBounds(690, 228, 320, 34);
            _openGraphics.Click += delegate { GraphicsTools.OpenGraphicsSettings(); };
            Controls.Add(_openGraphics);

            _openMode = new ActionButton("Настройки игрового режима", ActionKind.Ghost);
            _openMode.SetBounds(690, 270, 320, 34);
            _openMode.Click += delegate { GraphicsTools.OpenGameModeSettings(); };
            Controls.Add(_openMode);

            _hags = new ActionButton(HagsCaption(), ActionKind.Soft);
            _hags.SetBounds(690, 596, 320, 34);
            _hags.Click += delegate
            {
                string result = GraphicsTools.ToggleHags();
                _hags.Caption = HagsCaption();
                _hags.Invalidate();
                SetStatus(result, result.IndexOf("Нужны", StringComparison.OrdinalIgnoreCase) < 0);
            };
            Controls.Add(_hags);
        }

        private static string HagsCaption()
        {
            return GraphicsTools.HagsEnabled() ? "HAGS: включён · выключить" : "HAGS: выключен · включить";
        }

        private void BrowseGame()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите .exe игры";
                dialog.Filter = "Игры (*.exe)|*.exe|Все файлы (*.*)|*.*";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _path.SetPath(dialog.FileName);
                    _prefs.GraphicsGamePath = dialog.FileName;
                    SetStatus("EXE выбран вручную. Можно применить профиль.", true);
                    RaiseChanged();
                }
            }
        }

        private void ApplyProfile()
        {
            string result = GraphicsTools.ApplyProfile(_path.SelectedPath.Trim(), _fs.On, _gpu.On);
            SetStatus(result, result.StartsWith("Профиль"));
            RaiseChanged();
        }

        private void ApplyWindows()
        {
            string a = GraphicsTools.SetGameMode(_gameMode.On);
            string b = GraphicsTools.SetGameDvr(_dvr.On);
            SetStatus(a + " " + b, true);
            RaiseChanged();
        }

        private void LaunchGame()
        {
            string exe = _path.SelectedPath.Trim();
            if (!File.Exists(exe))
            {
                SetStatus("Сначала выберите .exe игры.", false);
                return;
            }
            string profile = GraphicsTools.ApplyProfile(exe, _fs.On, _gpu.On);
            string run = GraphicsTools.Launch(exe, "", _priority.On);
            SetStatus(profile + " " + run, run.StartsWith("Игра"));
        }

        private void SetStatus(string text, bool feature)
        {
            _status.Text = text;
            _status.TextColor = feature ? Theme.Accent : Theme.Warning;
            _status.Invalidate();
        }

        private void RaiseChanged()
        {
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
            DrawCard(g, left, "ПРОФИЛЬ ИГРЫ", "Флаги Windows и запуск", Theme.Accent);
            DrawCard(g, right, "WINDOWS-ГРАФИКА", "Игровой режим и запись", Theme.Accent);

            Theme.DrawText(g, "ИГРА ИЗ ОТКРЫТЫХ ПРИЛОЖЕНИЙ", Theme.Tiny, Theme.MutedDim, 34f, 72f);

            RectangleF note = new RectangleF(34f, 376f, 604f, 136f);
            using (GraphicsPath p = Theme.RoundRect(note, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Accent, 10))) g.FillPath(b, p);
            Theme.DrawText(g, "ЧТО МЕНЯЕТСЯ", Theme.Tiny, Theme.Accent, note.X + 12f, note.Y + 10f);
            Theme.DrawText(g, "Оптимизация полного экрана, GPU и приоритет —", Theme.Small, Theme.Muted, note.X + 12f, note.Y + 30f);
            Theme.DrawText(g, "флаги Windows и запуска. Внутриигровые", Theme.Small, Theme.Muted, note.X + 12f, note.Y + 46f);
            Theme.DrawText(g, "настройки графики так не меняются.", Theme.Small, Theme.Muted, note.X + 12f, note.Y + 62f);
            Theme.DrawText(g, "После смены режимов перезапустите игру.", Theme.Tiny, Theme.MutedDim, note.X + 12f, note.Y + 88f);
            Theme.DrawText(g, "Некоторые игры и античиты игнорируют флаги.", Theme.Tiny, Theme.MutedDim, note.X + 12f, note.Y + 104f);

            Theme.DrawText(g, "GPU: " + TrimGpu(GraphicsTools.GpuName()), Theme.Tiny, Theme.MutedDim, 690f, 310f);
            Theme.DrawText(g, "HAGS меняется для всей Windows и требует перезагрузки.", Theme.Tiny, Theme.MutedDim, 690f, 636f);
            Theme.DrawText(g, "ЧТО ЭТО ДАЁТ", Theme.Tiny, Theme.Accent, 690f, 330f);
            Theme.DrawText(g, "Меньше полноэкранных оптимизаций.", Theme.Small, Theme.TextSoft, 690f, 350f);
            Theme.DrawText(g, "Дискретная GPU вместо встроенной.", Theme.Small, Theme.TextSoft, 690f, 372f);
            Theme.DrawText(g, "Игре достаётся больше CPU.", Theme.Small, Theme.TextSoft, 690f, 394f);
            Theme.DrawText(g, "Game DVR не пишет фон.", Theme.Small, Theme.TextSoft, 690f, 416f);

            RectangleF caveat = new RectangleF(690f, 464f, 320f, 112f);
            using (GraphicsPath p = Theme.RoundRect(caveat, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Warning, 15))) g.FillPath(b, p);
            Theme.DrawText(g, "БЕЗОПАСНОСТЬ", Theme.Tiny, Theme.Warning, caveat.X + 12f, caveat.Y + 10f);
            Theme.DrawText(g, "GameHelper не внедряется в игру", Theme.Tiny, Theme.Muted, caveat.X + 12f, caveat.Y + 30f);
            Theme.DrawText(g, "и не обходит античит.", Theme.Tiny, Theme.Muted, caveat.X + 12f, caveat.Y + 46f);
            Theme.DrawText(g, "Используйте разрешённые настройки.", Theme.Tiny, Theme.Muted, caveat.X + 12f, caveat.Y + 62f);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_hags != null && !_hags.IsDisposed)
            {
                _hags.Caption = HagsCaption();
                _hags.Invalidate();
            }
            Invalidate();
        }

        private static string TrimGpu(string name)
        {
            if (string.IsNullOrEmpty(name)) return "не определён";
            return name.Length > 46 ? name.Substring(0, 44) + "…" : name;
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _path.BackColor = Theme.SurfaceRaised;
            _path.ForeColor = Theme.Text;
            Invalidate(true);
        }
    }
}
