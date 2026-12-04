using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class ResolutionPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly List<DisplayMode> _modes;
        private readonly List<DisplayMode> _sizes = new List<DisplayMode>();
        private readonly DisplayMode _original;
        private readonly ChoiceRow _resolution;
        private readonly ChoiceRow _refresh;
        private readonly ActionButton _apply;
        private readonly ActionButton _restore;
        private readonly ActionButton _custom;
        private readonly ActionButton _browse;
        private readonly ActionButton _launch;
        private readonly ActionButton _stretch;
        private readonly ActionButton _restoreWindow;
        private readonly ActionButton _captureButton;
        private readonly UiText _captureStatus;
        private readonly UiText _windowStatus;
        private readonly WindowCaptureController _capture;
        private System.Windows.Forms.Timer _captureProcessWatcher;
        private readonly AppPicker _path;
        private readonly TextBox _args;
        private readonly UiText _current;
        private readonly UiText _status;
        private readonly ActionButton[] _aspects;
        private readonly List<ActionButton> _quick = new List<ActionButton>();
        private int _selectedSize = -1;
        private volatile bool _launching;
        private volatile bool _launchCancelled;

        public event EventHandler Changed;

        public ResolutionPage(AppPreferences prefs)
            : base("Разрешение", "Размер окна игры без смены режима Windows")
        {
            _prefs = prefs;
            _original = DisplayManager.GetCurrent();
            _modes = DisplayManager.GetModes();
            if (_modes.Count == 0 && _original.Width > 0) _modes.Add(_original);

            BuildSizes();
            _aspects = new ActionButton[4];
            string[] labels = new string[] { "4:3", "16:9", "16:10", "21:9" };
            float[] aspects = new float[] { 4f / 3f, 16f / 9f, 16f / 10f, 21f / 9f };
            for (int i = 0; i < 4; i++)
            {
                float aspect = aspects[i];
                string aspectLabel = labels[i];
                ActionButton b = new ActionButton(aspectLabel, ActionKind.Ghost);
                b.SetBounds(34 + i * 152, 108, 142, 34);
                b.Click += delegate
                {
                    DisplayMode m = DisplayManager.FindPreferred(aspect, _original.Height);
                    if (m == null)
                    {
                        SetStatus("На этом мониторе нет подходящего режима " + aspectLabel + ".", false);
                        return;
                    }
                    SelectMode(m);
                    SetStatus("Выбран режим " + m.Label + " (" + m.AspectLabel + ").", true);
                };
                _aspects[i] = b;
                Controls.Add(b);
            }

            string[] sizeOptions = new string[_sizes.Count];
            for (int i = 0; i < _sizes.Count; i++) sizeOptions[i] = _sizes[i].Width + " × " + _sizes[i].Height;
            _resolution = new ChoiceRow("Разрешение", sizeOptions, 0);
            _resolution.SetBounds(34, 158, 604, 34);
            _resolution.ValueChanged += delegate { OnSizeChanged(); };
            Controls.Add(_resolution);

            _refresh = new ChoiceRow("Частота", new string[] { "Авто" }, 0);
            _refresh.SetBounds(34, 202, 604, 34);
            _refresh.ValueChanged += delegate
            {
                _prefs.ResolutionRefresh = SelectedRefresh();
                UpdateCurrentLine();
                RaiseChanged();
            };
            Controls.Add(_refresh);

            _current = new UiText("Текущий режим: —");
            _current.TextFont = Theme.Body;
            _current.TextColor = Theme.Accent;
            _current.SetBounds(34, 250, 604, 24);
            Controls.Add(_current);

            _apply = new ActionButton("Применить к окну", ActionKind.Primary);
            _apply.SetBounds(34, 294, 250, 40);
            _apply.Click += delegate { ApplyToWindow(); };
            Controls.Add(_apply);

            _restore = new ActionButton("Вернуть размер", ActionKind.Ghost);
            _restore.SetBounds(292, 294, 160, 40);
            _restore.Click += delegate { RestoreGameWindow(); };
            Controls.Add(_restore);

            _custom = new ActionButton("Своё разрешение", ActionKind.Soft);
            _custom.SetBounds(460, 294, 178, 40);
            _custom.Click += delegate { ApplyCustomToWindow(); };
            Controls.Add(_custom);

            _status = new UiText("Выберите разрешение и нажмите «Применить к окну».");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 350, 604, 44);
            Controls.Add(_status);

            BuildQuickButtons();

            _path = new AppPicker();
            _path.SetBounds(690, 88, 242, 30);
            _path.SetPath(_prefs.ResolutionGamePath);
            _path.SelectionChanged += delegate
            {
                _prefs.ResolutionGamePath = _path.SelectedPath;
                SetStatus("Приложение выбрано. Можно запускать игру с режимом.", true);
                RaiseChanged();
            };
            Controls.Add(_path);

            _browse = new ActionButton("Обзор", ActionKind.Soft);
            _browse.SetBounds(942, 88, 68, 30);
            _browse.Click += delegate { BrowseGame(); };
            Controls.Add(_browse);

            _args = new TextBox();
            StyleBox(_args);
            _args.SetBounds(690, 148, 320, 28);
            _args.Text = _prefs.ResolutionArgs;
            _args.TextChanged += delegate { _prefs.ResolutionArgs = _args.Text; RaiseChanged(); };
            Controls.Add(_args);

            _launch = new ActionButton("Запустить игру с окном", ActionKind.Primary);
            _launch.SetBounds(690, 194, 320, 40);
            _launch.Click += delegate { LaunchGame(); };
            Controls.Add(_launch);

            _stretch = new ActionButton("Растянуть окно на экран", ActionKind.Primary);
            _stretch.SetBounds(690, 252, 320, 40);
            _stretch.Click += delegate { StretchGameWindow(); };
            Controls.Add(_stretch);

            _restoreWindow = new ActionButton("Вернуть окно", ActionKind.Ghost);
            _restoreWindow.SetBounds(690, 298, 320, 32);
            _restoreWindow.Click += delegate { RestoreGameWindow(); };
            Controls.Add(_restoreWindow);

            _windowStatus = new UiText("Обычный режим меняет только размер и рамку окна.");
            _windowStatus.TextFont = Theme.Tiny;
            _windowStatus.TextColor = Theme.Muted;
            _windowStatus.SetBounds(690, 338, 320, 52);
            Controls.Add(_windowStatus);

            _capture = new WindowCaptureController();
            _captureButton = new ActionButton("GPU-растяжение · Ctrl+Alt+S", ActionKind.Primary);
            _captureButton.SetBounds(690, 398, 320, 36);
            _captureButton.Click += delegate { ToggleCapture(); };
            Controls.Add(_captureButton);

            _captureStatus = new UiText("WGC + Direct3D 11 · click-through · Windows 10 1903+");
            _captureStatus.TextFont = Theme.Tiny;
            _captureStatus.TextColor = Theme.Muted;
            _captureStatus.SetBounds(690, 439, 320, 48);
            Controls.Add(_captureStatus);

            SelectInitialMode();
            UpdateCurrentLine();
        }

        private void BuildQuickButtons()
        {
            int[][] preferred = new int[][]
            {
                new int[] { 1920, 1080 },
                new int[] { 1600, 900 },
                new int[] { 1280, 720 },
                new int[] { 1440, 1080 },
                new int[] { 1680, 1050 },
                new int[] { 1280, 960 },
                new int[] { 1366, 768 },
                new int[] { 1024, 768 }
            };
            for (int i = 0; i < preferred.Length && _quick.Count < 8; i++)
            {
                DisplayMode mode = FindSize(preferred[i][0], preferred[i][1]);
                if (mode != null) AddQuickButton(mode);
            }
            for (int i = 0; i < _sizes.Count && _quick.Count < 8; i++)
            {
                if (!HasQuickButton(_sizes[i])) AddQuickButton(_sizes[i]);
            }
            for (int i = 0; i < _quick.Count; i++)
            {
                _quick[i].SetBounds(34 + (i % 4) * 151, 558 + (i / 4) * 34, 139, 28);
            }
        }

        private DisplayMode FindSize(int width, int height)
        {
            for (int i = 0; i < _sizes.Count; i++)
            {
                if (_sizes[i].Width == width && _sizes[i].Height == height) return _sizes[i];
            }
            return null;
        }

        private bool HasQuickButton(DisplayMode mode)
        {
            for (int i = 0; i < _quick.Count; i++)
            {
                if (_quick[i].Tag is DisplayMode)
                {
                    DisplayMode m = (DisplayMode)_quick[i].Tag;
                    if (m.Width == mode.Width && m.Height == mode.Height) return true;
                }
            }
            return false;
        }

        private void AddQuickButton(DisplayMode mode)
        {
            ActionButton b = new ActionButton(mode.Width + " × " + mode.Height, ActionKind.Ghost);
            b.Tag = mode;
            b.Click += delegate
            {
                SelectMode(mode);
                SetStatus("Выбран режим " + mode.Label + ". Нажмите «Применить сейчас».", true);
            };
            Controls.Add(b);
            _quick.Add(b);
        }

        private void BuildSizes()
        {
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < _modes.Count; i++)
            {
                DisplayMode m = _modes[i];
                string key = m.Width + "x" + m.Height;
                if (seen.Add(key)) _sizes.Add(m);
            }
            _sizes.Sort(delegate(DisplayMode a, DisplayMode b)
            {
                int c = b.Width.CompareTo(a.Width);
                return c != 0 ? c : b.Height.CompareTo(a.Height);
            });
        }

        private void SelectInitialMode()
        {
            int wantW = _prefs.ResolutionWidth;
            int wantH = _prefs.ResolutionHeight;
            DisplayMode target = null;
            for (int i = 0; i < _sizes.Count; i++)
            {
                if (_sizes[i].Width == wantW && _sizes[i].Height == wantH) { target = _sizes[i]; break; }
            }
            if (target == null)
            {
                for (int i = 0; i < _sizes.Count; i++)
                {
                    if (_sizes[i].Width == _original.Width && _sizes[i].Height == _original.Height) { target = _sizes[i]; break; }
                }
            }
            if (target == null) target = _sizes.Count > 0 ? _sizes[0] : _original;
            SelectMode(target);
        }

        private void SelectMode(DisplayMode mode)
        {
            if (mode == null) return;
            int idx = -1;
            for (int i = 0; i < _sizes.Count; i++)
            {
                if (_sizes[i].Width == mode.Width && _sizes[i].Height == mode.Height) { idx = i; break; }
            }
            if (idx < 0) return;
            _selectedSize = idx;
            _resolution.SetIndexSilent(idx);
            _prefs.ResolutionWidth = mode.Width;
            _prefs.ResolutionHeight = mode.Height;
            RebuildRefresh(mode);
            UpdateCurrentLine();
            RaiseChanged();
        }

        private void OnSizeChanged()
        {
            int idx = _resolution.SelectedIndex;
            if (idx < 0 || idx >= _sizes.Count) return;
            _selectedSize = idx;
            DisplayMode m = _sizes[idx];
            _prefs.ResolutionWidth = m.Width;
            _prefs.ResolutionHeight = m.Height;
            RebuildRefresh(m);
            UpdateCurrentLine();
            RaiseChanged();
        }

        private void RebuildRefresh(DisplayMode size)
        {
            List<int> rates = new List<int>();
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < _modes.Count; i++)
            {
                DisplayMode m = _modes[i];
                if (m.Width != size.Width || m.Height != size.Height) continue;
                if (m.Refresh <= 0) continue;
                if (seen.Add(m.Refresh)) rates.Add(m.Refresh);
            }
            rates.Sort(delegate(int a, int b) { return b.CompareTo(a); });
            string[] options = new string[rates.Count + 1];
            options[0] = "Авто";
            for (int i = 0; i < rates.Count; i++) options[i + 1] = rates[i] + " Гц";
            int selected = 0;
            if (_prefs.ResolutionRefresh > 0)
            {
                for (int i = 0; i < rates.Count; i++)
                {
                    if (rates[i] == _prefs.ResolutionRefresh) { selected = i + 1; break; }
                }
            }
            _refresh.SetOptions(options, selected);
            _refresh.Tag = rates;
        }

        private int SelectedRefresh()
        {
            List<int> rates = _refresh.Tag as List<int>;
            if (rates == null) return 0;
            int idx = _refresh.SelectedIndex;
            if (idx <= 0 || idx > rates.Count) return 0;
            return rates[idx - 1];
        }

        private int SelectedWidth()
        {
            if (_selectedSize >= 0 && _selectedSize < _sizes.Count) return _sizes[_selectedSize].Width;
            return _prefs.ResolutionWidth;
        }

        private int SelectedHeight()
        {
            if (_selectedSize >= 0 && _selectedSize < _sizes.Count) return _sizes[_selectedSize].Height;
            return _prefs.ResolutionHeight;
        }

        private void UpdateCurrentLine()
        {
            DisplayMode current = DisplayManager.GetCurrent();
            if (_current != null)
            {
                _current.Text = "Экран: " + current.Width + "×" + current.Height + " · " + current.Refresh + " Гц"
                    + "   →   окно игры: " + SelectedWidth() + "×" + SelectedHeight()
                    + " (режим Windows не меняется)";
            }
        }

        private IntPtr FindGameWindow()
        {
            string exe = _path.SelectedPath.Trim();
            if (!File.Exists(exe)) return IntPtr.Zero;
            return OpenAppService.FindWindowForPath(exe);
        }

        private void StretchGameWindow()
        {
            IntPtr hwnd = FindGameWindow();
            if (hwnd == IntPtr.Zero)
            {
                SetWindowStatus("Окно не найдено. Запустите игру в оконном или безрамочном режиме и выберите её .exe.", false);
                return;
            }

            string result = WindowStretch.StretchToMonitor(hwnd);
            bool ok = result.StartsWith("Окно растянуто", StringComparison.OrdinalIgnoreCase);
            SetWindowStatus(result, ok);
            if (ok) SetStatus("Окно игры растянуто без смены разрешения рабочего стола.", true);
        }

        private void RestoreGameWindow()
        {
            IntPtr hwnd = FindGameWindow();
            if (hwnd == IntPtr.Zero)
            {
                SetWindowStatus("Окно уже закрыто или не найдено.", false);
                return;
            }
            string result = WindowStretch.Restore(hwnd);
            SetWindowStatus(result, result.StartsWith("Исходный", StringComparison.OrdinalIgnoreCase));
        }

        private void SetWindowStatus(string text, bool accent)
        {
            if (_windowStatus == null) return;
            _windowStatus.Text = text;
            _windowStatus.TextColor = accent ? Theme.Accent : Theme.Warning;
            _windowStatus.Invalidate();
        }

        /// <summary>
        /// Применяет выбранный размер только к окну игры: режим рабочего стола
        /// не меняется, поэтому разрешение всего ПК остаётся прежним.
        /// </summary>
        private void ApplyToWindow()
        {
            if (_launching) return;

            int w = SelectedWidth();
            int h = SelectedHeight();
            if (w <= 0 || h <= 0) return;

            IntPtr hwnd = FindGameWindow();
            if (hwnd == IntPtr.Zero)
            {
                SetStatus("Окно игры не найдено. Запустите игру в оконном режиме и выберите её .exe.", false);
                SetWindowStatus("Размер окна не применён: игра не найдена.", false);
                return;
            }

            _prefs.ResolutionWidth = w;
            _prefs.ResolutionHeight = h;
            _prefs.ResolutionRefresh = SelectedRefresh();
            string result = WindowStretch.ApplySize(hwnd, w, h);
            bool ok = result.StartsWith("Окно игры выставлено", StringComparison.OrdinalIgnoreCase);
            SetWindowStatus(result, ok);
            SetStatus(ok ? "Окно игры " + w + " × " + h + ". Режим рабочего стола не менялся." : result, ok);
            UpdateCurrentLine();
            RaiseChanged();
        }

        private void ApplyCustomToWindow()
        {
            int width = _prefs.ResolutionWidth > 0 ? _prefs.ResolutionWidth : (_original != null ? _original.Width : 1440);
            int height = _prefs.ResolutionHeight > 0 ? _prefs.ResolutionHeight : (_original != null ? _original.Height : 1080);
            using (ResolutionCustomDialog dialog = new ResolutionCustomDialog(width, height, _prefs.ResolutionRefresh))
            {
                Form owner = FindForm();
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;

                IntPtr hwnd = FindGameWindow();
                if (hwnd == IntPtr.Zero)
                {
                    SetStatus("Окно игры не найдено. Запустите игру и повторите.", false);
                    return;
                }

                int w = dialog.WidthValue;
                int h = dialog.HeightValue;
                _prefs.ResolutionWidth = w;
                _prefs.ResolutionHeight = h;
                string result = WindowStretch.ApplySize(hwnd, w, h);
                bool ok = result.StartsWith("Окно игры выставлено", StringComparison.OrdinalIgnoreCase);
                SetWindowStatus(result, ok);
                SetStatus(ok ? "Окно игры " + w + " × " + h + ". Режим Windows не менялся." : result, ok);
                UpdateCurrentLine();
                RaiseChanged();
            }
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
                    _prefs.ResolutionGamePath = dialog.FileName;
                    RaiseChanged();
                }
            }
        }

        private void LaunchGame()
        {
            if (_launching) return;
            string exe = _path.SelectedPath.Trim();
            if (!File.Exists(exe))
            {
                SetStatus("Сначала выберите существующий .exe игры.", false);
                return;
            }
            int w = SelectedWidth();
            int h = SelectedHeight();
            _launching = true;
            _launchCancelled = false;
            _launch.EnabledLook = false;
            _launch.Caption = "Запуск...";
            _launch.Invalidate();
            SetStatus("Запускаю игру, режим рабочего стола не меняется...", true);
            string args = _args.Text.Trim();
            Thread thread = new Thread(delegate()
            {
                string error = null;
                string note = null;
                try
                {
                    ProcessStartInfo info = new ProcessStartInfo(exe);
                    info.Arguments = args;
                    info.UseShellExecute = true;
                    info.WorkingDirectory = Path.GetDirectoryName(exe);
                    Process p = Process.Start(info);
                    if (p != null)
                    {
                        if (_prefs.GraphicsHighPriority)
                        {
                            try { p.PriorityClass = ProcessPriorityClass.High; } catch { }
                        }

                        // Ждём окно игры и подгоняем под выбранный размер.
                        IntPtr hwnd = IntPtr.Zero;
                        for (int i = 0; i < 120 && !_launchCancelled; i++)
                        {
                            hwnd = OpenAppService.FindWindowForPath(exe);
                            if (hwnd != IntPtr.Zero) break;
                            if (p.HasExited) break;
                            Thread.Sleep(500);
                        }
                        if (hwnd != IntPtr.Zero) note = WindowStretch.ApplySize(hwnd, w, h);
                        else if (!_launchCancelled) note = "Игра запущена, но окно ещё не найдено. Нажмите «Применить к окну», когда оно откроется.";
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                string final;
                if (error != null) final = "Ошибка запуска: " + error;
                else if (_launchCancelled) final = "Запуск отменён.";
                else final = string.IsNullOrEmpty(note) ? "Игра запущена." : note;
                PostFinish(final);
            });
            thread.IsBackground = true;
            thread.Name = "GameHelper window launcher";
            thread.Start();
        }

        public void AbortLaunch()
        {
            _launchCancelled = true;
        }

        private void PostFinish(string text)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    _launching = false;
                    _launch.EnabledLook = true;
                    _launch.Caption = "Запустить игру с окном";
                    _launch.Invalidate();
                    SetStatus(text, text.IndexOf("Ошибка", StringComparison.OrdinalIgnoreCase) < 0);
                    UpdateCurrentLine();
                });
            }
            catch
            {
            }
        }

        private void SetStatus(string text, bool accent)
        {
            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)delegate { SetStatus(text, accent); });
                return;
            }
            _status.Text = text;
            _status.TextColor = accent ? Theme.Accent : Theme.Warning;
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
            DrawCard(g, left, "РЕЖИМ ЭКРАНА", "Системное разрешение", Theme.Accent);
            DrawCard(g, right, "ТОЛЬКО ДЛЯ ИГРЫ", "Запуск с профилем", Theme.Accent);

            Theme.DrawText(g, "БЫСТРЫЙ ВЫБОР ФОРМАТА", Theme.Tiny, Theme.MutedDim, 34f, 87f);

            Theme.DrawText(g, "Аргументы запуска (необязательно)", Theme.Tiny, Theme.MutedDim, 690f, 132f);

            Theme.DrawText(g, "РАСТЯЖЕНИЕ ОКНА", Theme.Tiny, Theme.Accent, 690f, 238f);
            Theme.DrawText(g, "WGC захватывает выбранное окно;", Theme.Tiny, Theme.Muted, 690f, 482f);
            Theme.DrawText(g, "D3D11 масштабирует кадр на монитор.", Theme.Tiny, Theme.Muted, 690f, 498f);

            RectangleF note = new RectangleF(690f, 510f, 320f, 112f);
            using (GraphicsPath p = Theme.RoundRect(note, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Warning, 15))) g.FillPath(b, p);
            Theme.DrawText(g, "ВАЖНО", Theme.Tiny, Theme.Warning, note.X + 12f, note.Y + 9f);
            Theme.DrawText(g, "Только оконный/безрамочный режим.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 27f);
            Theme.DrawText(g, "Overlay пропускает мышь и клавиатуру.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 43f);
            Theme.DrawText(g, "Координаты мыши не пересчитываются.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 59f);
            Theme.DrawText(g, "Windows и игровой процесс не меняются.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 75f);

            Theme.DrawText(g, "ИСХОДНЫЙ РЕЖИМ", Theme.Tiny, Theme.MutedDim, 34f, 416f);
            Theme.DrawText(g, _original.Width + " × " + _original.Height + "  ·  " + _original.Refresh + " Гц", Theme.BodyBold, Theme.TextSoft, 34f, 436f);
            if (_quick.Count > 0) Theme.DrawText(g, "ПОПУЛЯРНЫЕ РЕЖИМЫ", Theme.Tiny, Theme.MutedDim, 34f, 536f);
            Theme.DrawText(g, "Размер применяется только к окну игры.", Theme.Tiny, Theme.MutedDim, 34f, 470f);
            Theme.DrawText(g, "Рабочий стол и его режим не меняются,", Theme.Tiny, Theme.MutedDim, 34f, 486f);
            Theme.DrawText(g, "игра должна быть в оконном режиме.", Theme.Tiny, Theme.MutedDim, 34f, 502f);
        }

        public event EventHandler ShowResolutionRequested;

        public void ToggleCaptureHotkey()
        {
            if (_capture.IsRunning)
            {
                _capture.ToggleStretch();
                return;
            }
            if (_captureProcessWatcher != null) return;
            if (!Visible)
            {
                EventHandler handler = ShowResolutionRequested;
                if (handler != null) handler(this, EventArgs.Empty);
                return;
            }
            ToggleCapture();
        }

        private void ToggleCapture()
        {
            if (!Visible)
            {
                const string hint = "Откройте вкладку «Разрешение», чтобы управлять GPU-растяжением.";
                SetStatus(hint, false);
                return;
            }
            if (_capture.IsRunning)
            {
                string stopped = _capture.Stop();
                if (_captureProcessWatcher != null)
                {
                    _captureProcessWatcher.Stop();
                    _captureProcessWatcher.Dispose();
                    _captureProcessWatcher = null;
                }
                _captureButton.Caption = "GPU-растяжение · Ctrl+Alt+S";
                _captureButton.Invalidate();
                _captureStatus.Text = stopped;
                _captureStatus.TextColor = Theme.Muted;
                _captureStatus.Invalidate();
                SetStatus(stopped, true);
                return;
            }

            IntPtr hwnd = FindGameWindow();
            if (hwnd == IntPtr.Zero)
            {
                const string missing = "Окно игры не найдено. Запустите игру и выберите её .exe.";
                _captureStatus.Text = missing;
                _captureStatus.TextColor = Theme.Warning;
                SetStatus(missing, false);
                return;
            }

            string result = _capture.Start(hwnd);
            bool active = _capture.IsRunning;
            _captureProcessWatcher = null;
            _captureButton.Caption = active ? "Остановить GPU-растяжение" : "GPU-растяжение · Ctrl+Alt+S";
            _captureButton.Invalidate();
            _captureStatus.Text = active
                ? "Захват запускается..."
                : result;
            _captureStatus.TextColor = active ? Theme.Accent : Theme.Warning;
            _captureStatus.Invalidate();
            if (active && _capture.IsRunning)
            {
                _captureProcessWatcher = new System.Windows.Forms.Timer();
                _captureProcessWatcher.Interval = 500;
                _captureProcessWatcher.Tick += delegate
                {
                    if (!_capture.IsRunning)
                    {
                        int exitCode = _capture.ExitCode;
                        _captureProcessWatcher.Stop();
                        _captureProcessWatcher.Dispose();
                        _captureProcessWatcher = null;
                        _capture.Stop();
                        _captureButton.Caption = "GPU-растяжение · Ctrl+Alt+S";
                        _captureStatus.Text = exitCode == 3
                            ? "Требуется Windows 10 1903 (сборка 18362) или новее."
                            : "Модуль растяжения завершился при запуске (код " + exitCode + "). Проверьте оконный режим и Windows Graphics Capture.";
                        _captureStatus.TextColor = Theme.Warning;
                        _captureStatus.Invalidate();
                        return;
                    }
                    if (!_capture.IsReady) return;
                    bool stretched = _capture.StretchActive;
                    _captureButton.Caption = stretched
                        ? "Остановить GPU-растяжение"
                        : "Возобновить GPU-растяжение · Ctrl+Alt+S";
                    _captureStatus.Text = stretched
                        ? "Захват активен · Ctrl+Alt+S вкл./выкл. · Ctrl+Alt+Shift+S стоп"
                        : "Захват приостановлен · Ctrl+Alt+S возобновить · Ctrl+Alt+Shift+S стоп";
                    _captureStatus.TextColor = stretched ? Theme.Accent : Theme.Warning;
                    _captureButton.Invalidate();
                    _captureStatus.Invalidate();
                };
                _captureProcessWatcher.Start();
            }
            SetStatus(active ? "Запуск захвата Windows Graphics Capture..." : result, active);
        }

        public void StopCapture()
        {
            if (_captureProcessWatcher != null)
            {
                _captureProcessWatcher.Stop();
                _captureProcessWatcher.Dispose();
                _captureProcessWatcher = null;
            }
            if (_capture == null) return;
            if (_capture.IsRunning) _capture.Stop();
            _capture.Dispose();
            _captureButton.Caption = "GPU-растяжение · Ctrl+Alt+S";
            _captureButton.Invalidate();
            if (_captureStatus != null)
            {
                _captureStatus.Text = "Модуль растяжения остановлен.";
                _captureStatus.Invalidate();
            }
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _path.BackColor = Theme.SurfaceRaised;
            _path.ForeColor = Theme.Text;
            _args.BackColor = Theme.SurfaceRaised;
            _args.ForeColor = Theme.Text;
            Invalidate(true);
        }

    }
}
