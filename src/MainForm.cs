using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameHelper
{
    internal sealed class MainForm : Form
    {
        private const int SidebarWidth = 196;
        private const int HeaderHeight = 68;
        private const int PropertyTabsHeight = 28;
        // Вкладки живут в верхней строке шапки, справа от заголовка страницы.
        private const float TabBandTop = 20f;
        private const float TabBandLeft = 154f;
        private const int FooterHeight = 52;
        private const int HotkeyId = 0x4D;
        private const int MacroHotkeyId = 0x60;
        private const int HudHotkeyId = 0x4F;
        private const int CaptureToggleHotkeyId = 0x71;
        private const int CaptureStopHotkeyId = 0x72;
        private const int MenuHotkeyId = 0x73;      // Ctrl+Alt+M — показать/скрыть панель
        private const int CycleHotkeyId = 0x74;     // Ctrl+Alt+V — следующий прицел
        private const int WM_HOTKEY = 0x0312;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int WM_XBUTTONDOWN = 0x020B;

        private readonly CrosshairSettings _settings;
        private readonly AppPreferences _prefs;
        private readonly Dictionary<string, CrosshairSettings> _presets;
        private string _selectedId;

        private readonly CrosshairPage _crosshairPage;
        private readonly MacroPage _macroPage;
        private readonly ResolutionPage _resolutionPage;
        private readonly GraphicsPage _graphicsPage;
        private readonly OptimizationPage _optimizationPage;
        private readonly HudPage _hudPage;
        private readonly ScreenFilterPage _filterPage;
        private readonly AudioPage _audioPage;
        private readonly ProfilesPage _profilesPage;
        private readonly SettingsPage _settingsPage;
        private readonly AiPage _aiPage;
        private readonly Timer _gameTimer;
        private readonly Timer _holdTimer;
        private PacedTimer _toastTimer;
        private readonly List<ToastItem> _toasts = new List<ToastItem>();
        private PacedTimer _pulseTimer;   // медленная «дыхательная» подсветка
        private PacedTimer _revealTimer;  // каскадное появление пунктов меню
        private int _revealStart;
        private string _titlePrev = "";
        private int _titleStart;
        private ToolStripMenuItem _trayProfiles;
        private ToolStripMenuItem _trayPanel;
        private bool _trayExplained;
        private bool _holdKeyDown;
        private bool _holdHidden;
        private bool _toggleKeyDown;
        private bool _toggleHidden; // прицел скрыт по отдельной клавише-переключателю
        private string _activeGame = "";
        private PinOverlay _pinOverlay;
        private readonly Timer _updateTimer;
        private UpdateInfo _updateInfo;
        private bool _updateBusy;
        private int _updatePercent;
        private string _updateError = "";

        // Кнопка «обновить всем» живёт в сайдбаре: только для владельца.
        private bool _sidebarActionHover;
        private bool _publishBusy;
        private int _publishState;
        private string _publishNote = "";
        private long _publishSent;
        private long _publishTotal;
        private Timer _publishReset;

        private Bitmap _backdrop;
        private string _backdropKey = "";
        private int _uiFrames;
        private int _uiFps;
        private int _uiPaintMs;
        private long _paintTicks;
        private int _paintSamples;
        private long _uiFpsMark = Environment.TickCount;
        private readonly List<GameProfile> _profiles;
        private readonly GameProfileWatcher _profileWatcher;
        private readonly GamePage[] _pages;
        private GamePage _activePage;
        private int _activeIndex = -1;

        private sealed class ToastItem
        {
            public string Text;
            public int Start;
        }

        private const int ToastLife = 2600;
        private const int ToastOut = 320;
        private const int ToastWidth = 320;
        private const int ToastHeight = 40;
        private const int ToastGap = 10;

        private readonly PageHost _pageHost;
        private readonly ActionButton _toggleButton;
        private readonly IconButton _minimizeButton;
        private readonly IconButton _closeButton;
        private readonly Timer _saveTimer;
        private readonly PacedTimer _introTimer;
        private readonly PacedTimer _pageTimer;
        private readonly PacedTimer _navTimer;
        private readonly Timer _fitTimer;
        private readonly Timer _filterTimer;
        private readonly Timer _licenseTimer;
        private bool _gradeOn;
        private bool _licenseBusy;


        private Bitmap _slideOld;
        private Bitmap _slideNew;
        private bool _sliding;
        private float _slideProgress;
        private int _slideStart;
        private float _navVisual;

        // Плавное появление/исчезновение подсветки пункта меню (60 FPS).
        private PacedTimer _hoverTimer;
        private float _hoverAmount;
        private int _hoverPrev = -1;
        private int _hoverStart;
        private int _hoverLastTick;
        private int _navTarget;
        private float _navFrom;
        private int _navStart;
        private int _hoverNav = -1;
        private int _hoverTopTab = -1;
        private int _hoverTheme = -1;

        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayToggle;
        private ToolStripMenuItem _trayHud;
        private NotifyIcon _tray;
        private OverlayForm _overlay;
        private bool _overlayVisible;
        private bool _hotkeyRegistered;
        private bool _allowClose;

        private readonly MacroEngine _macro;
        private readonly GlobalMouseHook _mouseHook;
        private bool _macroHotkeyRegistered;
        private bool _hudHotkeyRegistered;

        private CrosshairSettings _profileSnapshot;
        private string _profileSnapshotId = "";
        private DisplayMode _profileDisplayBefore;
        private bool _profileDisplayChanged;
        private bool _applyingProfile;

        private HudForm _hud;
        private bool _hudVisible;
        private bool _closing;

        private static readonly string[] NavLabels = new string[]
        {
            "Прицел", "Макрос", "Разрешение", "Графика", "Оптимизация", "Худ", "Эффекты", "Звук", "Профили", "AI", "Настройки"
        };
        private static readonly string[] NavSubs = new string[]
        {
            "оверлей", "мышь и клавиши", "игры", "профиль Windows", "ПК", "Гц, CPU и пинг", "контраст и цвет", "шаги и EQ", "под игры", "ассистент", "общие"
        };
        private static readonly string[] TopTabLabels = new string[] { "Общие", "Внешний вид", "Профили", "Помощь" };
        private static readonly float[] TopTabWidths = new float[] { 68f, 104f, 78f, 68f };
        private static readonly int[][] TopTabPages = new int[][]
        {
            new int[] { 0, 1, 2, 6, 4, 8, 9, 10 }
        };
        private static readonly Color[] ThemeSwatches = new Color[]
        {
            Color.FromArgb(10, 132, 255),
            Color.FromArgb(100, 210, 255),
            Color.FromArgb(255, 55, 95),
            Color.FromArgb(52, 199, 89),
            Color.FromArgb(91, 255, 164),
            Color.FromArgb(91, 231, 255),
            Color.FromArgb(169, 139, 255),
            Color.FromArgb(255, 154, 77),
            Color.FromArgb(88, 224, 138)
        };

        public MainForm()
        {
            _presets = ConfigStore.LoadPresets(out _selectedId);
            _prefs = ConfigStore.LoadPreferences();
            Theme.Apply(_prefs.Theme);
            Anim.Smooth = _prefs.SmoothAnimations;

            CrosshairPreset selected = Presets.FindById(_selectedId);
            if (selected == null)
            {
                selected = Presets.All[0];
                _selectedId = selected.Id;
            }

            CrosshairSettings loaded;
            if (!_presets.TryGetValue(_selectedId, out loaded))
            {
                loaded = CreateDefaultSettings(selected, Theme.SwatchMint, true);
            }

            CrosshairPreset normalized = selected;
            if (selected.ShowDot != loaded.ShowDot)
            {
                CrosshairPreset variant = Presets.Find(selected.Style, loaded.ShowDot);
                if (variant != null) normalized = variant;
            }

            _selectedId = normalized.Id;
            loaded.Style = normalized.Style;
            if (normalized != selected || selected.ShowDot) loaded.ShowDot = normalized.ShowDot;
            loaded.Sanitize();
            _settings = loaded.Copy();
            _presets[_selectedId] = _settings.Copy();

            Text = "GameHelper";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            // +8 px по высоте — чтобы карточки не упирались в подвал после увеличения шапки.
            ClientSize = new Size(1240, 788);
            MinimumSize = new Size(1240, 788);
            MaximumSize = new Size(1240, 788);
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            Opacity = 0.01;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            _pageHost = new PageHost();
            _pageHost.SetBounds(SidebarWidth, HeaderHeight, ClientSize.Width - SidebarWidth, ClientSize.Height - HeaderHeight - FooterHeight);
            Controls.Add(_pageHost);

            _crosshairPage = new CrosshairPage(_settings, _prefs);
            _crosshairPage.PresetClicked += OnPresetClicked;
            _crosshairPage.Settings.SettingsChanged += OnSettingsChanged;
            _crosshairPage.Settings.PreferencesChanged += OnPreferencesChanged;
            _crosshairPage.Settings.ResetRequested += OnResetRequested;

            _macroPage = new MacroPage(_prefs);
            _macroPage.ConfigChanged += delegate { ApplyMacroBinding(); ScheduleSave(); };
            _macroPage.TestRequested += delegate { StartMacroTest(); };

            _resolutionPage = new ResolutionPage(_prefs);
            _resolutionPage.Changed += delegate { ScheduleSave(); };
            _resolutionPage.ShowResolutionRequested += delegate { ShowPage(2, true); };

            _graphicsPage = new GraphicsPage(_prefs);
            _graphicsPage.Changed += delegate { ScheduleSave(); };

            _optimizationPage = new OptimizationPage(_prefs);

            _hudPage = new HudPage(_prefs);
            _hudPage.Changed += delegate { ApplyHud(); ScheduleSave(); };
            _hudPage.VisibilityChanged += delegate { ApplyHudVisibility(); ScheduleSave(); };
            _hudPage.RefreshRequested += delegate { if (_hud != null) _hud.Redraw(); };

            _filterPage = new ScreenFilterPage(_prefs);
            _filterPage.Changed += delegate { ApplyColorGrade(true); ScheduleSave(); };

            _audioPage = new AudioPage(_prefs);
            _audioPage.Changed += delegate { ScheduleSave(); };

            _profiles = GameProfileStore.Load();
            _profilesPage = new ProfilesPage(_profiles);
            _profilesPage.ProfilesChanged += delegate { UpdateProfileWatcher(); ScheduleSave(); };
            _profilesPage.ApplyRequested += delegate { ApplySelectedProfile(); };
            _profilesPage.CaptureRequested += delegate { CaptureSelectedProfile(); };

            _settingsPage = new SettingsPage(_prefs);
            _settingsPage.Changed += delegate { ApplyGeneralSettings(); };
            Toast.Raised += OnToastRaised;
            _settingsPage.PublishRequested += delegate { PublishBuild(); };
            _settingsPage.ExportRequested += delegate { ExportSettings(); };
            _settingsPage.ImportRequested += delegate { ImportSettings(); };
            _settingsPage.OpenFolderRequested += delegate { OpenSettingsFolder(); };
            _settingsPage.ResetRequested += delegate { ResetGeneralSettings(); };
            // Тема из «Настройки → Оформление» раньше никуда не подключалась — поэтому не менялась.
            _settingsPage.ThemeRequested += delegate { ApplyTheme(_settingsPage.SelectedTheme); };

            _aiPage = new AiPage();
            _aiPage.PinRequested += delegate { ShowPinnedAnswer(); };

            _profileWatcher = new GameProfileWatcher();
            _profileWatcher.Activated += OnProfileActivated;
            _profileWatcher.Deactivated += OnProfileDeactivated;

            _pages = new GamePage[11];
            _pages[0] = _crosshairPage;
            _pages[1] = _macroPage;
            _pages[2] = _resolutionPage;
            _pages[3] = _graphicsPage;
            _pages[4] = _optimizationPage;
            _pages[5] = _hudPage;
            _pages[6] = _filterPage;
            _pages[7] = _audioPage;
            _pages[8] = _profilesPage;
            _pages[9] = _aiPage;
            _pages[10] = _settingsPage;
            for (int i = 0; i < _pages.Length; i++)
            {
                GamePage p = _pages[i];
                p.SetBounds(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);
                p.Visible = false;
                _pageHost.Controls.Add(p);
            }

            _toggleButton = new ActionButton("Показать прицел", ActionKind.Primary);
            _toggleButton.SetBounds(ClientSize.Width - 276, ClientSize.Height - 47, 260, 34);
            _toggleButton.Click += delegate { ToggleOverlay(); };
            Controls.Add(_toggleButton);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F2 && !e.Control && !e.Alt)
                {
                    OpenAiAssistant();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            _minimizeButton = new IconButton(TitleIcon.Minimize);
            _minimizeButton.SetBounds(ClientSize.Width - 88, 13, 34, 30);
            _minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            Controls.Add(_minimizeButton);

            _closeButton = new IconButton(TitleIcon.Close);
            _closeButton.SetBounds(ClientSize.Width - 48, 13, 34, 30);
            _closeButton.Click += delegate { Close(); };
            Controls.Add(_closeButton);

            _saveTimer = new Timer();
            _saveTimer.Interval = 400;
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                SaveCurrentStyle();
                ConfigStore.SavePresets(_presets, _selectedId, _prefs);
            };

            _introTimer = new PacedTimer();
            _introTimer.Interval = Anim.FrameMs;
            _introTimer.Tick += OnIntroTick;

            _pageTimer = new PacedTimer();
            _pageTimer.Interval = Anim.FrameMs;
            _pageTimer.Tick += OnPageTick;

            _navTimer = new PacedTimer();
            _navTimer.Interval = Anim.FrameMs;
            _navTimer.Tick += OnNavTick;

            _toastTimer = new PacedTimer();
            _toastTimer.Interval = Anim.FrameMs;
            _toastTimer.Tick += OnToastTick;

            _pulseTimer = new PacedTimer();
            _pulseTimer.Interval = 20;
            _pulseTimer.Tick += OnPulseTick;

            _revealTimer = new PacedTimer();
            _revealTimer.Interval = Anim.FrameMs;
            _revealTimer.Tick += OnRevealTick;

            _hoverTimer = new PacedTimer();
            _hoverTimer.Interval = Anim.FrameMs;
            _hoverTimer.Tick += OnHoverTick;

            ColorGrade.RestoreStale();
            ColorGrade.Capture();
            _filterTimer = new Timer();
            _filterTimer.Interval = 150;
            _filterTimer.Tick += delegate { ApplyScreenFilter(); };
            _filterTimer.Start();

            _fitTimer = new Timer();
            _fitTimer.Interval = 350;
            _fitTimer.Tick += delegate
            {
                _fitTimer.Stop();
                FitToWorkingArea();
            };

            _macro = new MacroEngine();
            _macro.StateChanged += OnMacroStateChanged;
            _mouseHook = new GlobalMouseHook();
            _mouseHook.ExtraButtonPressed += OnMouseButton;

            _activeGame = !string.IsNullOrEmpty(_prefs.GraphicsGamePath) ? _prefs.GraphicsGamePath : _prefs.ResolutionGamePath;
            if (_aiPage != null) _aiPage.SetGame(_activeGame);

            _gameTimer = new Timer();
            _gameTimer.Interval = 1500;
            _gameTimer.Tick += delegate { RefreshActiveGame(); };
            _gameTimer.Start();

            _holdTimer = new Timer();
            _holdTimer.Interval = 20;
            _holdTimer.Tick += delegate { OnHoldTick(); };
            _holdTimer.Start();

            // Лицензия перепроверяется сама: при старте и раз в 30 минут.
            _licenseTimer = new Timer();
            _licenseTimer.Interval = 30 * 60 * 1000;
            _licenseTimer.Tick += delegate { StartLicenseCheck(); };
            _licenseTimer.Start();
            StartLicenseCheck();

            // Обновления: проверяем при старте и раз в четыре минуты.
            _updateTimer = new Timer();
            _updateTimer.Interval = 4 * 60 * 1000;
            _updateTimer.Tick += delegate { StartUpdateCheck(); };
            _updateTimer.Start();

            LayoutShell();
            _crosshairPage.SelectCard(_selectedId);
            _crosshairPage.Preview.RefreshPreview();
            ShowPage(0, false);
            _hudPage.SetVisibleState(_prefs.HudEnabled);
            ApplyScreenFilter();
            UpdateOverlayButton();
        }

        private static CrosshairSettings CreateDefaultSettings(CrosshairPreset preset, Color color, bool outline)
        {
            CrosshairSettings s = preset.ToSettings(color, outline, 100);
            s.Style = preset.Style;
            s.ShowDot = preset.ShowDot;
            s.Opacity = 100;
            s.Sanitize();
            return s;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyHotkey();
            ApplyHudHotkey();
            RegisterHotKey(Handle, CaptureToggleHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.S);
            RegisterHotKey(Handle, CaptureStopHotkeyId, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, (uint)Keys.S);
            RegisterHotKey(Handle, MenuHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.M);
            RegisterHotKey(Handle, CycleHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.V);
            ApplyMacroBinding();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            CreateTrayIcon();
            ApplyStartupSetting();
            FitToWorkingArea();
            if (Anim.Smooth)
            {
                if (!_introTimer.Enabled) _introTimer.Start();
                _revealStart = Environment.TickCount;
                if (!_revealTimer.Enabled) _revealTimer.Start();
            }
            else
            {
                Opacity = 1f;
                _revealStart = Environment.TickCount - 100000; // каскад не нужен
            }
            if (!_pulseTimer.Enabled) _pulseTimer.Start();

            // Первое знакомство: один раз рассказываем про глобальные хоткеи.
            if (!_prefs.HintsShown)
            {
                _prefs.HintsShown = true;
                ScheduleSave();
                Timer hint = new Timer();
                hint.Interval = 3200;
                hint.Tick += delegate
                {
                    hint.Stop();
                    hint.Dispose();
                    if (_closing || IsDisposed) return;
                    Toast.Show("Ctrl+Alt+M — спрятать панель · Ctrl+Alt+V — сменить прицел");
                };
                hint.Start();
            }
            if (_prefs.ShowOverlayOnStart && !_overlayVisible) ToggleOverlay();
            if (_prefs.HudEnabled) ApplyHudVisibility();
            UpdateProfileWatcher();

            Timer firstCheck = new Timer();
            firstCheck.Interval = 8000;
            firstCheck.Tick += delegate
            {
                firstCheck.Stop();
                firstCheck.Dispose();
                StartUpdateCheck();
            };
            firstCheck.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0f, 0f, Width, Height), Theme.WindowRadius))
            {
                Region = new Region(path);
            }
            InvalidateBackdrop();
            LayoutShell();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();

            Graphics g = e.Graphics;
            Theme.Setup(g);
            CountFrame();

            EnsureBackdrop();
            if (_backdrop != null) g.DrawImageUnscaled(_backdrop, 0, 0);
            else g.Clear(Theme.Bg);

            // Рисуем только те области, которые реально попали в перерисовку:
            // анимация меню больше не тянет за собой шапку, подвал и чип игры.
            Rectangle clip = e.ClipRectangle;
            if (clip.Left < SidebarWidth)
            {
                DrawSidebar(g);
            }

            if (clip.Right > SidebarWidth)
            {
                if (clip.Top < HeaderHeight)
                {
                    DrawHeader(g);
                    DrawGameChip(g);
                }
                if (clip.Top < HeaderHeight)
                    DrawPropertyTabs(g);
                if (clip.Bottom > Height - FooterHeight - 230)
                {
                    DrawFooter(g);
                    DrawToasts(g);
                }
                if (clip.Left < SidebarWidth || clip.Top < HeaderHeight || clip.Bottom > Height - FooterHeight)
                {
                    DrawCursorLightChrome(g);
                }
            }

            CountPaint(started);
        }

        private void CountPaint(long started)
        {
            _paintTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            _paintSamples++;
            if (_paintSamples < 20) return;

            double ms = _paintTicks * 1000.0 /
                        System.Diagnostics.Stopwatch.Frequency / _paintSamples;
            _uiPaintMs = (int)Math.Round(ms);
            _paintTicks = 0;
            _paintSamples = 0;
        }

        /// <summary>
        /// Фон (градиенты и свечения) рисуется один раз в битмап.
        /// Раньше он пересчитывался на каждом кадре анимации — это и было
        /// главным тормозом интерфейса.
        /// </summary>
        private void EnsureBackdrop()
        {
            if (_backdrop != null && _backdrop.Width == Width && _backdrop.Height == Height &&
                _backdropKey == Theme.CurrentKey) return;

            InvalidateBackdrop();
            _backdrop = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
            using (Graphics bg = Graphics.FromImage(_backdrop))
            {
                PaintLiquidBackdrop(bg);
            }
            _backdropKey = Theme.CurrentKey;
        }

        private void InvalidateBackdrop()
        {
            if (_backdrop != null)
            {
                _backdrop.Dispose();
                _backdrop = null;
            }
            _backdropKey = "";
        }

        /// <summary>Честный счётчик кадров интерфейса за последнюю секунду.</summary>
        private void CountFrame()
        {
            _uiFrames++;
            long now = Environment.TickCount;
            long elapsed = now - _uiFpsMark;
            if (elapsed < 1000) return;
            _uiFps = (int)(_uiFrames * 1000L / Math.Max(1L, elapsed));
            _uiFrames = 0;
            _uiFpsMark = now;
        }

        private void FitToWorkingArea()
        {
            if (!IsHandleCreated || WindowState != FormWindowState.Normal) return;
            Screen screen = Screen.FromControl(this);
            Rectangle area = screen.WorkingArea;

            int x = Left;
            if (Width <= area.Width) x = Math.Max(area.Left, Math.Min(x, area.Right - Width));
            else x = area.Left;

            int y = Top;
            if (Height <= area.Height) y = Math.Max(area.Top, Math.Min(y, area.Bottom - Height));
            else y = area.Top;

            if (x != Left || y != Top) Location = new Point(x, y);
        }

        private void LayoutShell()
        {
            FinishSlide();
            if (_pageHost == null) return;
            _pageHost.SetBounds(SidebarWidth, HeaderHeight, ClientSize.Width - SidebarWidth, ClientSize.Height - HeaderHeight - FooterHeight);
            if (_pages != null)
            {
                for (int i = 0; i < _pages.Length; i++)
                {
                    GamePage p = _pages[i];
                    p.SetBounds(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);
                    if (p == _activePage && !_pageTimer.Enabled) p.Left = 0;
                }
            }
            if (_toggleButton != null) _toggleButton.SetBounds(ClientSize.Width - 276, ClientSize.Height - 47, 260, 34);
            if (_minimizeButton != null) _minimizeButton.SetBounds(ClientSize.Width - 88, 13, 34, 30);
            if (_closeButton != null) _closeButton.SetBounds(ClientSize.Width - 48, 13, 34, 30);
            Invalidate();
        }

        private void ShowPage(int index, bool animate)
        {
            if (index < 0 || index >= _pages.Length) return;
            if (index == _activeIndex && _activePage != null) return;
            _titlePrev = _activePage != null ? _activePage.PageTitle : "";
            _titleStart = Environment.TickCount;
            bool slide = animate && Anim.Smooth && IsHandleCreated && _activePage != null &&
                         _pageHost.ClientSize.Width > 0 && _pageHost.ClientSize.Height > 0;

            // Снимок текущей страницы — слайд рисуется двумя битмапами,
            // поэтому тяжёлая страница (13–14 мс на кадр) больше не ломает 60 FPS.
            Bitmap oldShot = null;
            if (slide) oldShot = CapturePage(_activePage, 0);

            for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = false;
            _activeIndex = index;
            _activePage = _pages[index];
            _activePage.SetBounds(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);
            _activePage.Visible = false;

            if (_settingsPage != null && index == 10) _settingsPage.RefreshFromModel();
            if (_aiPage != null && index == 9) _aiPage.SetGame(_activeGame);
            _navFrom = _navVisual;
            _navTarget = NavOrdinal(index);
            _navStart = Environment.TickCount;
            if (_navTimer != null && !_navTimer.Enabled) _navTimer.Start();

            if (slide)
            {
                Bitmap newShot = CapturePage(_activePage, 0);
                if (oldShot != null && newShot != null)
                {
                    DisposeSlide();
                    _slideOld = oldShot;
                    _slideNew = newShot;
                    _sliding = true;
                    _slideProgress = 0f;
                    _slideStart = Environment.TickCount;
                    _pageHost.ShotOld = _slideOld;
                    _pageHost.ShotNew = _slideNew;
                    _pageHost.Progress = 0f;
                    _pageHost.Sliding = true;
                    _pageTimer.Start();
                    // Синхронно рисуем первый кадр перехода: между скрытием страниц
                    // и асинхронной перерисовкой не остаётся тёмного зева.
                    _pageHost.Update();
                    return;
                }

                if (oldShot != null) oldShot.Dispose();
                if (newShot != null) newShot.Dispose();
            }

            _activePage.Left = 0;
            _activePage.Visible = true;
            _activePage.BringToFront();
            _pageTimer.Stop();
            Invalidate();
        }

        private Bitmap CapturePage(Control page, int ignored)
        {
            int w = _pageHost.ClientSize.Width;
            int h = _pageHost.ClientSize.Height;
            if (page == null || w <= 0 || h <= 0) return null;

            Bitmap shot = null;
            try
            {
                bool wasVisible = page.Visible;
                GamePage gp = page as GamePage;
                if (gp != null) gp.SuppressSpecular(true);
                page.Left = 0;
                page.Visible = true;
                shot = new Bitmap(w, h);
                page.DrawToBitmap(shot, new Rectangle(0, 0, w, h));
                page.Visible = wasVisible;
                if (gp != null) gp.SuppressSpecular(false);
                return shot;
            }
            catch
            {
                if (shot != null) shot.Dispose();
                return null;
            }
        }

        private void DisposeSlide()
        {
            if (_slideOld != null) { _slideOld.Dispose(); _slideOld = null; }
            if (_slideNew != null) { _slideNew.Dispose(); _slideNew = null; }
        }

        private void FinishSlide()
        {
            if (!_sliding) return;
            _sliding = false;
            _pageTimer.Stop();

            _pageHost.Sliding = false;
            _pageHost.ShotOld = null;
            _pageHost.ShotNew = null;
            _pageHost.Progress = 1f;
            DisposeSlide();

            if (_activePage != null)
            {
                _activePage.Left = 0;
                _activePage.Visible = true;
                _activePage.BringToFront();
            }
            _pageHost.Invalidate();
        }

        private void OnPageTick(object sender, EventArgs e)
        {
            if (_activePage == null)
            {
                _pageTimer.Stop();
                return;
            }

            if (!_sliding)
            {
                _pageTimer.Stop();
                return;
            }

            float elapsed = Environment.TickCount - _slideStart;
            _slideProgress = Math.Min(1f, elapsed / 240f);

            if (_slideProgress >= 1f)
            {
                FinishSlide();
                return;
            }

            _pageHost.Progress = _slideProgress;
            _pageHost.Invalidate();
        }

        private void OnHoverTick(object sender, EventArgs e)
        {
            if (!Anim.Smooth)
            {
                _hoverAmount = _hoverNav >= 0 ? 1f : 0f;
                _hoverTimer.Stop();
            }
            else
            {
                float target = _hoverNav >= 0 ? 1f : 0f;
                int now = Environment.TickCount;
                float dt = _hoverStart == 0 ? (float)Anim.FrameMs : (now - _hoverLastTick);
                _hoverLastTick = now;
                if (dt > 120f) dt = 120f;
                _hoverAmount = Anim.ApproachFactor(_hoverAmount, target, Anim.Factor(dt, 0.28f));
                if (Math.Abs(_hoverAmount - target) < 0.01f)
                {
                    _hoverAmount = target;
                    _hoverTimer.Stop();
                }
            }
            Invalidate(NavItemDirty());
        }

        /// <summary>Область перерисовки ховера: старый и новый пункты меню.</summary>
        private Rectangle NavItemDirty()
        {
            Rectangle r = Rectangle.Empty;
            if (_hoverNav >= 0)
            {
                RectangleF f = NavRect(_hoverNav);
                if (!f.IsEmpty) r = Rectangle.Round(f);
            }
            if (_hoverPrev >= 0 && _hoverPrev != _hoverNav)
            {
                RectangleF f = NavRect(_hoverPrev);
                if (!f.IsEmpty)
                {
                    Rectangle o = Rectangle.Round(f);
                    r = r.IsEmpty ? o : Rectangle.Union(r, o);
                }
            }
            if (!r.IsEmpty) r.Inflate(2, 2);
            return r;
        }

        private void StartHoverAnim()
        {
            _hoverStart = Environment.TickCount;
            _hoverLastTick = _hoverStart; // первый кадр не должен проскакивать весь переход
            if (_hoverTimer != null && !_hoverTimer.Enabled) _hoverTimer.Start();
        }

        private void OnNavTick(object sender, EventArgs e)
        {
            if (!Anim.Smooth)
            {
                _navVisual = _navTarget;
                _navTimer.Stop();
                Invalidate(new Rectangle(0, 0, SidebarWidth, Height));
                return;
            }
            // Пружинный перелёт капсулы: лёгкое проскакивание цели за 280 мс.
            float before = _navVisual;
            float t = Anim.Progress(_navStart, 280);
            _navVisual = _navFrom + (_navTarget - _navFrom) * Anim.EaseOutBack(t);
            if (t >= 1f)
            {
                _navVisual = _navTarget;
                _navTimer.Stop();
            }
            // Полоса между старой и новой позицией капсулы — вместо всего сайдбара.
            float y1 = 90f + before * 44f;
            float y2 = 90f + _navVisual * 44f;
            float top = Math.Min(y1, y2) - 10f;
            float bottom = Math.Max(y1, y2) + 54f;
            Invalidate(new Rectangle(0, (int)top, SidebarWidth, (int)(bottom - top)));
        }

        private void OnIntroTick(object sender, EventArgs e)
        {
            if (!Anim.Smooth)
            {
                Opacity = 1f;
                _introTimer.Stop();
                return;
            }
            float next = (float)Opacity + 0.16f;
            if (next >= 1f)
            {
                Opacity = 1f;
                _introTimer.Stop();
            }
            else
            {
                Opacity = next;
            }
        }

        private void PaintLiquidBackdrop(Graphics g)
        {
            // Глубокий матовый уголь с едва заметным радиальным свечением:
            // сквозь него «преломляется» стеклянная оболочка.
            g.Clear(Theme.Bg);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(Width * 0.18f, -Height * 0.5f, Width * 1.05f, Height * 1.1f);
                using (PathGradientBrush glow = new PathGradientBrush(gp))
                {
                    glow.CenterColor = Color.FromArgb(16, 255, 255, 255);
                    glow.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(glow, gp);
                }
            }
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(-Width * 0.28f, Height * 0.55f, Width * 0.85f, Height * 0.8f);
                using (PathGradientBrush glow = new PathGradientBrush(gp))
                {
                    glow.CenterColor = Color.FromArgb(9, 255, 255, 255);
                    glow.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(glow, gp);
                }
            }
        }

        /// <summary>Капсула «обновить для всех» в сайдбаре — видна только владельцу.</summary>
        private RectangleF SidebarActionRect()
        {
            return Theme.IsLiquid
                ? new RectangleF(10f, Height - 206f, 176f, 44f)
                : new RectangleF(10f, Height - 216f, 176f, 52f);
        }

        /// <summary>Короткий вид размера под узкую кнопку: «412 КБ», «1.2 МБ».</summary>
        private static string CompactBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024 * 1024) return ((bytes + 1023) / 1024) + " КБ";
            return (bytes / (double)(1024 * 1024)).ToString("0.0") + " МБ";
        }

        private long OwnBytes()
        {
            if (_publishTotal > 0) return _publishTotal;
            try { _publishTotal = new FileInfo(Application.ExecutablePath).Length; }
            catch { _publishTotal = 0; }
            return _publishTotal;
        }

        /// <summary>Точка на контуре капсулы: t = 0 вверху слева, обход по часовой стрелке.</summary>
        private static PointF CapsulePoint(RectangleF r, float t)
        {
            float rad = r.Height / 2f;
            float straight = Math.Max(1f, r.Width - 2f * rad);
            float arc = (float)Math.PI * rad;
            float total = 2f * straight + 2f * arc;
            float d = Math.Max(0f, Math.Min(total, t * total));
            if (d <= straight) return new PointF(r.X + rad + d, r.Y);
            d -= straight;
            if (d <= arc)
            {
                double a = -Math.PI / 2.0 + Math.PI * (d / arc);
                return new PointF((float)(r.Right - rad + Math.Cos(a) * rad), (float)(r.Y + rad + Math.Sin(a) * rad));
            }
            d -= arc;
            if (d <= straight) return new PointF(r.Right - rad - d, r.Bottom);
            d -= straight;
            double b = Math.PI / 2.0 + Math.PI * (d / arc);
            return new PointF((float)(r.X + rad + Math.Cos(b) * rad), (float)(r.Y + rad + Math.Sin(b) * rad));
        }

        /// <summary>Полоска загрузки, идущая по контуру кнопки.</summary>
        private static void DrawCapsuleProgress(Graphics g, RectangleF r, float fraction, Color color, float width)
        {
            if (fraction <= 0.002f) return;
            if (fraction > 1f) fraction = 1f;
            using (Pen pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                const int steps = 140;
                int n = Math.Max(2, (int)Math.Round(steps * fraction));
                PointF prev = CapsulePoint(r, 0f);
                for (int i = 1; i <= n; i++)
                {
                    PointF cur = CapsulePoint(r, fraction * i / n);
                    g.DrawLine(pen, prev, cur);
                    prev = cur;
                }
            }
        }

        private const int ActionNone = 0;
        private const int ActionUpdate = 1;
        private const int ActionDownloading = 2;
        private const int ActionUpdateError = 3;
        private const int ActionPublish = 4;
        private const int ActionPublishing = 5;
        private const int ActionPublished = 6;
        private const int ActionPublishError = 7;

        /// <summary>Что показывает кнопка в сайдбаре: обновление приложения или публикацию.</summary>
        private int SidebarActionMode()
        {
            if (_updateBusy) return ActionDownloading;
            if (!string.IsNullOrEmpty(_updateError)) return ActionUpdateError;
            if (_updateInfo != null) return ActionUpdate;
            if (!AdminGate.IsAdmin) return ActionNone;
            if (_publishBusy) return ActionPublishing;
            if (_publishState == 2) return ActionPublished;
            if (_publishState == 3) return ActionPublishError;
            return ActionPublish;
        }

        private void DrawSidebarAction(Graphics g)
        {
            int mode = SidebarActionMode();
            if (mode == ActionNone) return;

            RectangleF r = SidebarActionRect();
            float radius = 14f;
            Color mint = Theme.Text;
            bool running = mode == ActionDownloading || mode == ActionPublishing;
            bool done = mode == ActionPublished;
            bool bad = mode == ActionUpdateError || mode == ActionPublishError;
            bool update = mode == ActionUpdate;
            Color tint = done ? mint : (bad ? Theme.Danger : Theme.Accent);

            float percent = 0f;
            if (mode == ActionDownloading) percent = Math.Max(0f, Math.Min(1f, _updatePercent / 100f));
            else if (mode == ActionPublishing) percent = _publishTotal > 0 ? (float)_publishSent / _publishTotal : 0f;
            else if (done) percent = 1f;

            if (_sidebarActionHover || running) Theme.DrawGlow(g, r, radius, tint, _sidebarActionHover ? 74 : 46, 10f);

            using (GraphicsPath path = Theme.RoundRect(r, radius))
            {
                if (running)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Mix(Theme.SurfaceRaised, tint, 0.14f))) g.FillPath(b, path);
                }
                else if (bad)
                {
                    using (SolidBrush b = new SolidBrush(Theme.Mix(Theme.SurfaceRaised, Theme.Danger, 0.26f))) g.FillPath(b, path);
                }
                else
                {
                    Color from = done ? mint : Theme.AccentBright;
                    Color to = done ? Theme.Mix(mint, Color.Black, 0.26f) : Theme.Accent;
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(r.X, r.Y, r.Width, r.Height + 1f), from, to, 90f))
                    {
                        g.FillPath(b, path);
                    }
                }

                if (running)
                {
                    using (Pen track = new Pen(Theme.Alpha(tint, 62), 2.4f)) g.DrawPath(track, path);
                }
                else
                {
                    using (Pen border = new Pen(Theme.Alpha(Color.White, done ? 80 : 42), 1f)) g.DrawPath(border, path);
                }
            }

            if (running) DrawCapsuleProgress(g, r, percent, tint, 2.6f);

            // Круглый индикатор слева и две строки текста с воздухом.
            float iconX = r.X + 26f;
            float iconY = r.Y + r.Height / 2f;
            string glyph = done ? "\u2713" : (bad ? "!" : (running ? "\u2026" : (update ? "\u2193" : "\u2191")));
            Color fg = done ? Theme.BgDeep : (bad ? Theme.Danger : (running ? tint : (Theme.IsLight ? Theme.BgDeep : Color.White)));
            using (SolidBrush halo = new SolidBrush(Theme.Alpha(done ? Color.White : Theme.BgDeep, done ? 90 : (running ? 26 : 34))))
            {
                g.FillEllipse(halo, iconX - 12f, iconY - 12f, 24f, 24f);
            }
            Theme.DrawTextCentered(g, glyph, Theme.BodyBold, fg, new RectangleF(iconX - 12f, iconY - 11f, 24f, 22f));

            string title;
            string sub;
            Color fgSub;
            switch (mode)
            {
                case ActionUpdate:
                    title = "ОБНОВИТЬ";
                    sub = _updateInfo.Version + " · " + CompactBytes(_updateInfo.Size);
                    fgSub = Theme.IsLight ? Theme.Alpha(Theme.BgDeep, 195) : Theme.Alpha(Color.White, 210);
                    break;
                case ActionDownloading:
                    {
                        long size = _updateInfo != null ? _updateInfo.Size : 0;
                        long got = (long)(size * percent);
                        title = "СКАЧИВАЕМ";
                        sub = size > 0
                            ? CompactBytes(got) + " / " + CompactBytes(size) + " · " + (int)(percent * 100f) + "%"
                            : (int)(percent * 100f) + "%";
                        fgSub = Theme.Alpha(tint, 220);
                        break;
                    }
                case ActionUpdateError:
                    title = "ПОВТОРИТЬ";
                    sub = "скачивание сорвалось";
                    fgSub = Theme.Alpha(Theme.Danger, 205);
                    break;
                case ActionPublishing:
                    {
                        long total = _publishTotal;
                        title = "ПУБЛИКУЕМ";
                        sub = total > 0
                            ? CompactBytes(_publishSent) + " / " + CompactBytes(total) + " · " + (int)(percent * 100f) + "%"
                            : "готовим файл…";
                        fgSub = Theme.Alpha(tint, 220);
                        break;
                    }
                case ActionPublished:
                    title = "ВЫЛОЖЕНО";
                    sub = "увидят все · " + (_publishNote.Length > 0 ? _publishNote : Updater.Current);
                    fgSub = Theme.Alpha(Theme.BgDeep, 200);
                    break;
                case ActionPublishError:
                    title = "ПОВТОРИТЬ";
                    sub = "сервер не принял";
                    fgSub = Theme.Alpha(Theme.Danger, 205);
                    break;
                default:
                    title = "ВЫЛОЖИТЬ ВСЕМ";
                    sub = CompactBytes(OwnBytes()) + " · для всех";
                    fgSub = Theme.IsLight ? Theme.Alpha(Theme.BgDeep, 190) : Theme.Alpha(Color.White, 205);
                    break;
            }

            Theme.DrawText(g, title, Theme.SmallBold, fg, r.X + 48f, r.Y + 11f);
            Theme.DrawText(g, sub, Theme.Tiny, fgSub, r.X + 48f, r.Y + 28f);
        }

        private void DrawSidebar(Graphics g)
        {
            // Стеклянная колонна: дымчатый корпус поверх радиального фона.
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0f, 0f, SidebarWidth - 1f, Height - 1f), 0f))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(0f, 0f, SidebarWidth, Height + 1f),
                    Theme.GlassFillRaised, Theme.GlassFill, 90f))
                {
                    b.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(b, path);
                }
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(0f, 0f, SidebarWidth, Math.Max(2f, Height)),
                    Color.FromArgb(48, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f))
                {
                    g.DrawPath(p, path);
                }
            }
            using (Pen line = new Pen(Theme.Alpha(Color.White, 14), 1f))
            {
                g.DrawLine(line, SidebarWidth - 1f, 12f, SidebarWidth - 1f, Height - 12f);
            }

            RectangleF logo = new RectangleF(18f, 16f, 34f, 34f);
            using (GraphicsPath lp = Theme.RoundRect(logo, 12f))
            {
                using (SolidBrush b = new SolidBrush(Theme.GlassFillRaised)) g.FillPath(b, lp);
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(logo.X, logo.Y, logo.Width, logo.Height * 2f),
                    Color.FromArgb(88, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f)) g.DrawPath(p, lp);
            }
            CrosshairSettings mark = new CrosshairSettings();
            mark.Style = CrosshairStyle.Cross;
            mark.Size = 15;
            mark.Thickness = 2;
            mark.Gap = 3;
            mark.Outline = false;
            mark.Color = Theme.Text;
            CrosshairRenderer.Draw(g, logo.X + logo.Width / 2f, logo.Y + logo.Height / 2f, mark, 1f);

            Theme.DrawText(g, "GAMEHELPER", Theme.Brand, Theme.Text, 62f, 15f);
            Theme.DrawText(g, "игровой центр", Theme.Tiny, Theme.Muted, 63f, 35f);

            Theme.DrawText(g, "РАЗДЕЛЫ", Theme.MonoSmall, Theme.MutedDim, 18f, 66f);
            using (Pen line = new Pen(Theme.Alpha(Color.White, 16), 1f))
            {
                g.DrawLine(line, 92f, 71f, SidebarWidth - 18f, 71f);
            }

            int pulse = (int)(24f + 14f * Pulse());

            // Стеклянный кружок активного раздела: скользит пружинно,
            // акцентное свечение под ним «дышит».
            float pillReveal = 1f;
            int activeOrdinal = NavOrdinal(_activeIndex);
            if (activeOrdinal >= 0) pillReveal = RevealAmount(activeOrdinal);
            float slideY = 90f + _navVisual * 44f + (1f - pillReveal) * 12f;
            RectangleF pill = new RectangleF(14f, slideY + 3f, 34f, 34f);
            if (pillReveal > 0.01f)
            {
                Theme.DrawGlow(g, pill, 17f, Theme.Accent, pulse, 10f);
                using (GraphicsPath pp = Theme.RoundRect(pill, 17f))
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(pill.X, pill.Y, pill.Width, pill.Height + 1f),
                    Theme.Alpha(Color.White, (int)(252f * pillReveal)),
                    Theme.Alpha(Color.White, (int)(222f * pillReveal)), 90f))
                {
                    g.FillPath(b, pp);
                }
                using (GraphicsPath pp = Theme.RoundRect(pill, 17f))
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(pill.X, pill.Y, pill.Width, pill.Height * 2f),
                    Color.FromArgb((int)(160f * pillReveal), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f)) g.DrawPath(p, pp);
            }

            int[] visiblePages = VisibleNavPages();
            for (int item = 0; item < visiblePages.Length; item++)
            {
                int i = visiblePages[item];
                RectangleF r = NavRect(i);
                bool active = i == _activeIndex;
                float hoverA = 0f;
                if (i == _hoverNav && !active) hoverA = _hoverAmount;
                else if (i == _hoverPrev && !active && _hoverNav < 0) hoverA = 1f - _hoverAmount;

                // каскадное появление: пункт выплывает слева и проявляется
                float e = RevealAmount(item);
                if (e <= 0.01f) continue;
                float dy = (1f - e) * 12f;
                r.Offset(0f, dy);
                int itemAlpha = (int)(255f * e);

                // Стеклянный кружок под иконкой: у активного — белый (рисуется
                // скользящим кружком выше), у остальных — дышащее стекло.
                if (!active)
                {
                    RectangleF glass = new RectangleF(r.X + 14f, r.Y + 3f, 34f, 34f);
                    using (GraphicsPath gp = Theme.RoundRect(glass, 17f))
                    {
                        using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Text, (int)((7f + 9f * hoverA) * e))))
                            g.FillPath(b, gp);
                        using (Pen pen = new Pen(Theme.Alpha(Theme.Text, (int)((12f + 36f * hoverA) * e)), 1f))
                            g.DrawPath(pen, gp);
                    }
                }

                Color fg = active ? Theme.BgDeep
                    : (hoverA > 0.01f ? Theme.Mix(Theme.Muted, Theme.TextSoft, hoverA) : Theme.Muted);
                fg = Theme.Alpha(fg, itemAlpha);
                float iconScale = 1f + 0.09f * hoverA; // иконка чуть приближается под курсором
                DrawNavIconScaled(g, i, r.X + 24f, r.Y + r.Height / 2f, fg, iconScale);
                Theme.DrawText(g, NavLabels[i], active ? Theme.BodyBold : Theme.Body, fg, r.X + 58f, r.Y + 11f);
            }

            DrawSidebarAction(g);

            Theme.DrawText(g, Theme.CurrentName.ToUpperInvariant(), Theme.MonoSmall, Theme.Muted, 18f, Height - 60f);
            Theme.DrawText(g, "v" + Updater.Current + " · .NET 4.8", Theme.MonoSmall, Theme.MutedDim, 18f, Height - 40f);
        }

        private void DrawLiquidSidebar(Graphics g)
        {
            Color glass = Theme.IsLight ? Color.FromArgb(214, 255, 255, 255) : Color.FromArgb(196, Theme.Surface);
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0f, 0f, SidebarWidth, Height),
                Theme.Alpha(Theme.Surface, Theme.IsLight ? 190 : 120),
                Theme.Alpha(Theme.Bg, 30),
                90f))
            {
                g.FillRectangle(bg, 0f, 0f, SidebarWidth, Height);
            }

            using (SolidBrush glow = new SolidBrush(Theme.Alpha(Theme.Accent, Theme.IsLight ? 22 : 16)))
            {
                g.FillEllipse(glow, -120f, -110f, 300f, 280f);
            }

            RectangleF logo = new RectangleF(18f, 18f, 38f, 38f);
            using (GraphicsPath lp = Theme.RoundRect(logo, 12f))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(logo, Theme.Accent, Theme.AccentBright, 125f))
                {
                    g.FillPath(b, lp);
                }
                using (Pen p = new Pen(Theme.Alpha(Color.White, 120), 1f)) g.DrawPath(p, lp);
            }
            CrosshairSettings mark = new CrosshairSettings();
            mark.Style = CrosshairStyle.Cross;
            mark.Size = 19;
            mark.Thickness = 2;
            mark.Gap = 4;
            mark.Outline = false;
            mark.Color = Theme.IsLight ? Color.White : Theme.BgDeep;
            CrosshairRenderer.Draw(g, logo.X + logo.Width / 2f, logo.Y + logo.Height / 2f, mark, 1f);

            Theme.DrawText(g, "GAMEHELPER", Theme.Brand, Theme.Text, 66f, 16f);
            Theme.DrawText(g, "liquid · игровой центр", Theme.BrandSub, Theme.Muted, 67f, 37f);

            int[] visiblePages = VisibleNavPages();
            RectangleF tray = new RectangleF(10f, 82f, 176f, visiblePages.Length * 44f + 16f);
            using (GraphicsPath tp = Theme.RoundRect(tray, 22f))
            {
                using (SolidBrush b = new SolidBrush(glass)) g.FillPath(b, tp);
                using (Pen p = new Pen(Theme.Alpha(Theme.Border, 150), 1f)) g.DrawPath(p, tp);
            }

            float slideY = 90f + _navVisual * 44f;
            using (GraphicsPath slide = Theme.RoundRect(new RectangleF(16f, slideY, 164f, 40f), 15f))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Accent, Theme.IsLight ? 36 : 44)))
            {
                g.FillPath(b, slide);
            }

            for (int item = 0; item < visiblePages.Length; item++)
            {
                int i = visiblePages[item];
                RectangleF r = new RectangleF(16f, 90f + item * 44f, 164f, 40f);
                bool active = i == _activeIndex;
                if (active)
                {
                    using (GraphicsPath p = Theme.RoundRect(r, 15f))
                    using (SolidBrush b = new SolidBrush(Theme.Accent))
                    {
                        g.FillPath(b, p);
                    }
                }
                else if (i == _hoverNav)
                {
                    using (GraphicsPath p = Theme.RoundRect(r, 15f))
                    using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.SurfaceHover, 190)))
                    {
                        g.FillPath(b, p);
                    }
                }

                Color fg = active ? (Theme.IsLight ? Color.White : Theme.BgDeep) : (i == _hoverNav ? Theme.Text : Theme.TextSoft);
                DrawNavIcon(g, i, r.X + 24f, r.Y + 20f, fg);
                Theme.DrawText(g, NavLabels[i], active ? Theme.BodyBold : Theme.Body, fg, r.X + 44f, r.Y + 11f);
            }

            DrawSidebarAction(g);

            int themeY = Height - 150;
            Theme.DrawText(g, "ОФОРМЛЕНИЕ", Theme.Tiny, Theme.MutedDim, 18f, themeY);
            for (int i = 0; i < Theme.ThemeKeys.Length; i++)
            {
                RectangleF sw = ThemeSwatchRect(i);
                using (SolidBrush b = new SolidBrush(ThemeSwatches[i])) g.FillEllipse(b, sw);
                Color ring = string.Equals(Theme.CurrentKey, Theme.ThemeKeys[i], StringComparison.OrdinalIgnoreCase)
                    ? Theme.Text
                    : Theme.Alpha(Theme.Text, 24);
                using (Pen p = new Pen(ring, i == _hoverTheme ? 2.2f : 1.2f)) g.DrawEllipse(p, sw);
            }
            Theme.DrawText(g, Theme.CurrentName, Theme.SmallBold, Theme.TextSoft, 18f, Height - 68f);
            Theme.DrawText(g, "v4.0  ·  Liquid iOS  ·  60 FPS UI", Theme.Tiny, Theme.MutedDim, 18f, Height - 30f);

            using (Pen line = new Pen(Theme.Alpha(Theme.BorderSoft, 80), 1f))
            {
                g.DrawLine(line, SidebarWidth - 1f, 12f, SidebarWidth - 1f, Height - 12f);
            }
        }

        private void DrawLiquidHeader(Graphics g)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(SidebarWidth, 0f, Width - SidebarWidth, HeaderHeight),
                Theme.Alpha(Theme.Bg, 245),
                Theme.Alpha(Theme.BgDeep, 130),
                90f))
            {
                g.FillRectangle(bg, SidebarWidth, 0f, Width - SidebarWidth, HeaderHeight);
            }

            if (_activePage != null)
            {
                Theme.DrawText(g, "GAMEHELPER  /  " + _activePage.PageTitle.ToUpperInvariant(), Theme.Tiny, Theme.Accent, SidebarWidth + 26f, 7f);
                using (Font titleFont = new Font("Segoe UI Semibold", 17.5f, FontStyle.Bold, GraphicsUnit.Point))
                {
                    Theme.DrawText(g, _activePage.PageTitle, titleFont, Theme.Text, SidebarWidth + 25f, 19f);
                }
                Theme.DrawText(g, _activePage.PageSubtitle, Theme.Small, Theme.Muted, SidebarWidth + 26f, 45f);
            }

            float chipX = Width - 596f;
            RectangleF chip = new RectangleF(chipX, 17f, 150f, 26f);
            Theme.DrawPill(g, chip, Theme.Alpha(Theme.Surface, Theme.IsLight ? 180 : 140), Theme.Alpha(Theme.BorderSoft, 150), "", Theme.Tiny, Theme.Muted);
            using (SolidBrush dot = new SolidBrush(_hotkeyRegistered ? Theme.Accent : Theme.Danger))
            {
                g.FillEllipse(dot, chip.X + 11f, chip.Y + 10f, 5f, 5f);
            }
            Theme.DrawText(g, _hotkeyRegistered ? HotkeyText().ToUpperInvariant() : "КЛАВИША ЗАНЯТА", Theme.Tiny, Theme.TextSoft, chip.X + 23f, chip.Y + 6f);

            RectangleF uiPill = new RectangleF(Width - 438f, 17f, 94f, 26f);
            if (Anim.Smooth)
            {
                string fpsText = _uiFps > 0 ? (_uiFps + " FPS UI") : "UI · 60 ГЦ";
                Theme.DrawPill(g, uiPill, Theme.Alpha(Theme.Accent, 24), Theme.Alpha(Theme.Accent, 70), fpsText, Theme.Tiny, Theme.Accent);
            }
            else
            {
                Theme.DrawPill(g, uiPill, Theme.Alpha(Theme.Muted, 20), Theme.Alpha(Theme.Muted, 60), "UI: ЭКОНОМ", Theme.Tiny, Theme.Muted);
            }

            using (Pen line = new Pen(Theme.Alpha(Theme.BorderSoft, 95), 1f))
            {
                g.DrawLine(line, SidebarWidth, HeaderHeight - 1f, Width, HeaderHeight - 1f);
            }
        }

        private void DrawLiquidFooter(Graphics g)
        {
            float top = Height - FooterHeight;
            using (Pen line = new Pen(Theme.Alpha(Theme.BorderSoft, 80), 1f))
            {
                g.DrawLine(line, SidebarWidth + 18f, top, Width - 18f, top);
            }

            // Пока висит плашка обновления, статус прицела не рисуем — иначе текст просвечивает.
            if (_updateInfo == null && string.IsNullOrEmpty(_updateError))
            {
                float cx = SidebarWidth + 26f;
                float cy = top + 21f;
                if (_overlayVisible)
                {
                    float breathe = 0.5f + 0.5f * Pulse();
                    using (SolidBrush glow = new SolidBrush(Theme.Alpha(Theme.Accent, (int)(26f + 30f * breathe))))
                        g.FillEllipse(glow, cx - 9f - 2f * breathe, cy - 9f - 2f * breathe, 18f + 4f * breathe, 18f + 4f * breathe);
                }
                using (SolidBrush dot = new SolidBrush(_overlayVisible ? Theme.Accent : Theme.MutedDim))
                {
                    g.FillEllipse(dot, cx - 3f, cy - 3f, 6f, 6f);
                }
                bool shownNow = _overlayVisible && !_holdHidden && !_toggleHidden;
                Theme.DrawText(g, shownNow ? "Прицел на экране" : "Прицел скрыт", Theme.BodyBold, shownNow ? Theme.Text : Theme.TextSoft, cx + 13f, top + 9f);
                string hint = _hotkeyRegistered ? HotkeyText() + " — показать или скрыть" : "Горячая клавиша занята";
                Theme.DrawText(g, hint, Theme.Tiny, Theme.MutedDim, cx + 13f, top + 27f);
            }

            float hudX = SidebarWidth + 452f;
            using (SolidBrush dot = new SolidBrush(_prefs.HudEnabled ? Theme.Accent : Theme.MutedDim))
            {
                g.FillEllipse(dot, hudX, top + 18f, 5f, 5f);
            }
            Theme.DrawText(g, "HUD: " + (_prefs.HudEnabled ? "включён" : "выключен"), Theme.Tiny, _prefs.HudEnabled ? Theme.TextSoft : Theme.MutedDim, hudX + 11f, top + 12f);
            if (_prefs.HudEnabled)
            {
                Theme.DrawText(g, "Гц, CPU, RAM, пинг", Theme.Tiny, Theme.MutedDim, hudX + 11f, top + 27f);
            }
        }

        /// <summary>Скрытый доступ к админ-панели: Ctrl+Shift+A с любой страницы.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Shift | Keys.A) && _aiPage != null)
            {
                if (_activeIndex != 9) ShowPage(9, true);
                _aiPage.ShowAdmin();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private int[] VisibleNavPages()
        {
            int tab = PropertyTabForPage(_activeIndex);
            if (tab < 0 || tab >= TopTabPages.Length) tab = 0;
            return TopTabPages[tab];
        }

        private int NavOrdinal(int page)
        {
            int[] visible = VisibleNavPages();
            for (int i = 0; i < visible.Length; i++)
                if (visible[i] == page) return i;
            return -1;
        }

        private RectangleF NavRect(int index)
        {
            int item = NavOrdinal(index);
            if (item < 0) return RectangleF.Empty;
            return new RectangleF(10f, 90f + item * 44f, 176f, 40f);
        }

        private int NavIndexAt(int x, int y)
        {
            if (x < 10 || x > 186) return -1;
            int[] visible = VisibleNavPages();
            for (int i = 0; i < visible.Length; i++)
                if (NavRect(visible[i]).Contains(x, y)) return visible[i];
            return -1;
        }

        private RectangleF ThemeSwatchRect(int index)
        {
            int col = index % 5;
            int row = index / 5;
            return new RectangleF(19f + col * 28f, Height - 124f + row * 25f, 20f, 20f);
        }

        private int ThemeIndexAt(int x, int y)
        {
            for (int i = 0; i < Theme.ThemeKeys.Length; i++)
            {
                RectangleF r = ThemeSwatchRect(i);
                r.Inflate(4f, 4f);
                if (r.Contains(x, y)) return i;
            }
            return -1;
        }

        /// <summary>Иконка пункта меню с лёгким масштабом (hover «приближает» значок).</summary>
        private void DrawNavIconScaled(Graphics g, int index, float cx, float cy, Color color, float scale)
        {
            if (Math.Abs(scale - 1f) < 0.01f)
            {
                DrawNavIcon(g, index, cx, cy, color);
                return;
            }
            System.Drawing.Drawing2D.GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-cx, -cy);
            DrawNavIcon(g, index, cx, cy, color);
            g.Restore(st);
        }

        private void DrawNavIcon(Graphics g, int index, float cx, float cy, Color color)
        {
            using (Pen p = new Pen(color, 1.6f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (index == 0)
                {
                    g.DrawEllipse(p, cx - 7f, cy - 7f, 14f, 14f);
                    g.DrawLine(p, cx - 12f, cy, cx - 6f, cy);
                    g.DrawLine(p, cx + 6f, cy, cx + 12f, cy);
                    g.DrawLine(p, cx, cy - 12f, cx, cy - 6f);
                    g.DrawLine(p, cx, cy + 6f, cx, cy + 12f);
                }
                else if (index == 1)
                {
                    using (GraphicsPath mp = Theme.RoundRect(new RectangleF(cx - 6f, cy - 9f, 12f, 18f), 6f))
                    {
                        g.DrawPath(p, mp);
                    }
                    g.DrawLine(p, cx, cy - 9f, cx, cy - 3f);
                    g.DrawLine(p, cx - 3f, cy + 2f, cx - 3f, cy + 5f);
                }
                else if (index == 2)
                {
                    g.DrawRectangle(p, cx - 9f, cy - 8f, 18f, 12f);
                    g.DrawLine(p, cx, cy + 4f, cx, cy + 9f);
                    g.DrawLine(p, cx - 5f, cy + 9f, cx + 5f, cy + 9f);
                }
                else if (index == 3)
                {
                    g.DrawLine(p, cx - 9f, cy - 6f, cx + 9f, cy - 6f);
                    g.DrawLine(p, cx - 9f, cy, cx + 9f, cy);
                    g.DrawLine(p, cx - 9f, cy + 6f, cx + 9f, cy + 6f);
                    using (SolidBrush b = new SolidBrush(color))
                    {
                        g.FillEllipse(b, cx - 6f, cy - 8f, 4f, 4f);
                        g.FillEllipse(b, cx + 2f, cy - 2f, 4f, 4f);
                        g.FillEllipse(b, cx - 2f, cy + 4f, 4f, 4f);
                    }
                }
                else if (index == 4)
                {
                    PointF[] bolt = new PointF[]
                    {
                        new PointF(cx + 2f, cy - 10f),
                        new PointF(cx - 7f, cy + 1f),
                        new PointF(cx - 1f, cy + 1f),
                        new PointF(cx - 3f, cy + 10f),
                        new PointF(cx + 8f, cy - 2f),
                        new PointF(cx + 1f, cy - 2f)
                    };
                    g.DrawPolygon(p, bolt);
                }
                else if (index == 6)
                {
                    g.DrawEllipse(p, cx - 9f, cy - 9f, 18f, 18f);
                    using (GraphicsPath half = new GraphicsPath())
                    {
                        half.AddArc(cx - 9f, cy - 9f, 18f, 18f, 90f, 180f);
                        half.AddLine(cx, cy - 9f, cx, cy + 9f);
                        using (SolidBrush b = new SolidBrush(Theme.Alpha(color, 90))) g.FillPath(b, half);
                    }
                    g.DrawLine(p, cx - 12f, cy, cx + 12f, cy);
                }
                else if (index == 7)
                {
                    using (GraphicsPath speaker = new GraphicsPath())
                    {
                        speaker.AddRectangle(new RectangleF(cx - 10f, cy - 5f, 6f, 10f));
                        speaker.AddPolygon(new PointF[] {
                            new PointF(cx - 4f, cy - 5f),
                            new PointF(cx + 3f, cy - 10f),
                            new PointF(cx + 3f, cy + 10f),
                            new PointF(cx - 4f, cy + 5f)
                        });
                        g.DrawPath(p, speaker);
                    }
                    g.DrawArc(p, cx + 1f, cy - 7f, 9f, 14f, -55f, 110f);
                    g.DrawArc(p, cx + 4f, cy - 11f, 13f, 22f, -50f, 100f);
                }
                else if (index == 8)
                {
                    using (GraphicsPath a = Theme.RoundRect(new RectangleF(cx - 10f, cy - 9f, 15f, 12f), 3f))
                    using (GraphicsPath b = Theme.RoundRect(new RectangleF(cx - 4f, cy - 3f, 15f, 12f), 3f))
                    {
                        g.DrawPath(p, a);
                        g.DrawPath(p, b);
                    }
                    g.DrawLine(p, cx - 7f, cy - 1f, cx - 2f, cy - 1f);
                    g.DrawLine(p, cx - 1f, cy + 5f, cx + 4f, cy + 5f);
                }
                else if (index == 9)
                {
                    // AI: четырёхлучевая искра и точка ответа.
                    PointF[] star = new PointF[]
                    {
                        new PointF(cx, cy - 11f),
                        new PointF(cx + 3f, cy - 3f),
                        new PointF(cx + 11f, cy),
                        new PointF(cx + 3f, cy + 3f),
                        new PointF(cx, cy + 11f),
                        new PointF(cx - 3f, cy + 3f),
                        new PointF(cx - 11f, cy),
                        new PointF(cx - 3f, cy - 3f)
                    };
                    g.DrawPolygon(p, star);
                    using (SolidBrush b = new SolidBrush(color))
                    {
                        g.FillEllipse(b, cx + 5f, cy - 12f, 4f, 4f);
                    }
                }
                else if (index == 10)
                {
                    g.DrawEllipse(p, cx - 4f, cy - 4f, 8f, 8f);
                    g.DrawEllipse(p, cx - 10f, cy - 10f, 20f, 20f);
                    for (int spoke = 0; spoke < 4; spoke++)
                    {
                        double angle = Math.PI / 4 + spoke * Math.PI / 2;
                        float x1 = cx + (float)Math.Cos(angle) * 10f;
                        float y1 = cy + (float)Math.Sin(angle) * 10f;
                        float x2 = cx + (float)Math.Cos(angle) * 13f;
                        float y2 = cy + (float)Math.Sin(angle) * 13f;
                        g.DrawLine(p, x1, y1, x2, y2);
                    }
                }
                else
                {
                    using (GraphicsPath hp = Theme.RoundRect(new RectangleF(cx - 10f, cy - 7f, 20f, 14f), 4f))
                    {
                        g.DrawPath(p, hp);
                    }
                    g.DrawLine(p, cx - 6f, cy, cx - 2f, cy);
                    g.DrawLine(p, cx + 2f, cy, cx + 6f, cy);
                }
            }
        }

                private void DrawPropertyTabs(Graphics g)
        {
            // Вкладки убраны: все разделы живут в левом меню.
        }

        private static float TotalTabWidth()
        {
            return 0f;
        }

        private int PropertyTabForPage(int page)
        {
            for (int tab = 0; tab < TopTabPages.Length; tab++)
            {
                int[] pages = TopTabPages[tab];
                for (int i = 0; i < pages.Length; i++)
                    if (pages[i] == page) return tab;
            }
            return 0;
        }

        private int TopTabIndexAt(int x, int y)
        {
            return -1; // вкладки убраны — навигация только через левое меню
        }

        private void DrawHeader(Graphics g)
        {
            // Стеклянная шапка поверх радиального фона: верхняя кромка светлее.
            RectangleF area = new RectangleF(SidebarWidth, 0f, Width - SidebarWidth, HeaderHeight);
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(SidebarWidth, 0f, Width - SidebarWidth - 1f, HeaderHeight - 1f), 0f))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(area.X, area.Y, area.Width, area.Height + 1f),
                    Theme.GlassFillRaised, Theme.GlassFill, 90f))
                {
                    b.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(b, path);
                }
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(area.X, area.Y, area.Width, Math.Max(2f, HeaderHeight)),
                    Color.FromArgb(48, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f)) g.DrawPath(p, path);
            }

            Theme.DrawText(g, "GAMEHELPER", Theme.Tiny, Theme.MutedDim, SidebarWidth + 22f, 6f);
            if (_activePage != null)
            {
                // Заголовок перелистывается: старый тает и уезжает вниз, новый
                // проявляется с лёгким подъёмом — синхронно со слайдом страницы.
                float t = Anim.EaseOutCubic(Math.Min(1f, (Environment.TickCount - _titleStart) / 220f));
                if (!string.IsNullOrEmpty(_titlePrev) && t < 0.999f)
                {
                    Theme.DrawText(g, _titlePrev, Theme.CardTitle,
                        Theme.Alpha(Theme.Muted, (int)(160f * (1f - t))), SidebarWidth + 22f, 22f + 6f * t);
                }
                Theme.DrawText(g, _activePage.PageTitle, Theme.CardTitle,
                    Theme.Alpha(Theme.Text, (int)(255f * t)), SidebarWidth + 22f, 24f - 2f * t);
            }

            using (Pen line = new Pen(Theme.Alpha(Color.White, 14), 1f))
            {
                g.DrawLine(line, SidebarWidth, HeaderHeight - 1f, Width, HeaderHeight - 1f);
            }
        }

        private void DrawFooter(Graphics g)
        {
            if (Theme.IsLiquid) DrawLiquidFooter(g);
            else DrawClassicFooter(g);
            DrawUpdateBanner(g);
        }

        private void DrawClassicFooter(Graphics g)
        {
            float top = Height - FooterHeight;
            using (Pen line = new Pen(Theme.BorderSoft, 1f))
            {
                g.DrawLine(line, SidebarWidth, top, Width, top);
            }

            if (_updateInfo == null && string.IsNullOrEmpty(_updateError))
            {
                float cx = SidebarWidth + 24f;
                float cy = top + 21f;
                if (_overlayVisible)
                {
                    float breathe = 0.5f + 0.5f * Pulse();
                    using (SolidBrush glow = new SolidBrush(Theme.Alpha(Theme.Accent, (int)(20f + 26f * breathe))))
                        g.FillEllipse(glow, cx - 8f - 2f * breathe, cy - 8f - 2f * breathe, 16f + 4f * breathe, 16f + 4f * breathe);
                }
                using (SolidBrush dot = new SolidBrush(_overlayVisible ? Theme.Accent : Theme.MutedDim))
                {
                    g.FillEllipse(dot, cx - 3f, cy - 3f, 6f, 6f);
                }
                bool shownNow = _overlayVisible && !_holdHidden && !_toggleHidden;
                Theme.DrawText(g, shownNow ? "Прицел на экране" : "Прицел скрыт", Theme.BodyBold, shownNow ? Theme.Text : Theme.TextSoft, cx + 13f, top + 9f);
                string hint = _hotkeyRegistered
                    ? HotkeyText() + " — прицел · Ctrl+Alt+V — сменить · Ctrl+Alt+M — панель"
                    : "Горячая клавиша занята — используйте кнопку справа";
                Theme.DrawText(g, hint, Theme.Tiny, Theme.MutedDim, cx + 13f, top + 27f);
            }

            float hudX = SidebarWidth + 460f;
            using (SolidBrush dot = new SolidBrush(_prefs.HudEnabled ? Theme.Accent : Theme.MutedDim))
            {
                g.FillEllipse(dot, hudX, top + 18f, 5f, 5f);
            }
            Theme.DrawText(g, "HUD: " + (_prefs.HudEnabled ? "включён" : "выключен"), Theme.Tiny, _prefs.HudEnabled ? Theme.TextSoft : Theme.MutedDim, hudX + 11f, top + 12f);
            if (_prefs.HudEnabled)
            {
                Theme.DrawText(g, "Гц, CPU, RAM, пинг", Theme.Tiny, Theme.MutedDim, hudX + 11f, top + 27f);
            }
        }

        private RectangleF UpdateBannerRect()
        {
            return new RectangleF(SidebarWidth + 18f, Height - FooterHeight + 6f, 430f, FooterHeight - 12f);
        }

        /// <summary>Плашка обновления поверх подвала: слева снизу, как просили.</summary>
        private void DrawUpdateBanner(Graphics g)
        {
            if (_updateInfo == null && string.IsNullOrEmpty(_updateError)) return;

            RectangleF r = UpdateBannerRect();
            bool failed = !string.IsNullOrEmpty(_updateError);
            Color accent = failed ? Theme.Danger : Theme.Accent;
            float radius = r.Height / 2f;

            using (SolidBrush fill = new SolidBrush(Theme.Alpha(accent, _updateBusy ? 30 : 20)))
            using (GraphicsPath path = Theme.RoundRect(r, radius)) g.FillPath(fill, path);
            using (Pen pen = new Pen(Theme.Alpha(accent, 110), 1f))
            using (GraphicsPath path = Theme.RoundRect(r, radius)) g.DrawPath(pen, path);

            if (_updateBusy)
            {
                float width = Math.Max(0f, r.Width * (_updatePercent / 100f));
                RectangleF done = new RectangleF(r.X, r.Y, width, r.Height);
                using (SolidBrush fill = new SolidBrush(Theme.Alpha(accent, 34)))
                using (GraphicsPath path = Theme.RoundRect(done, radius)) g.FillPath(fill, path);
            }

            float iconX = r.X + 7f;
            RectangleF icon = new RectangleF(iconX, r.Y + 6f, 24f, 24f);
            using (SolidBrush dot = new SolidBrush(Theme.Alpha(accent, 46))) g.FillEllipse(dot, icon);
            Theme.DrawTextCentered(g, _updateBusy ? (_updatePercent + "%") : "↓", Theme.Tiny, accent, icon);

            string title;
            string subtitle;
            if (failed)
            {
                title = "обновление не установилось";
                subtitle = _updateError;
            }
            else if (_updateBusy)
            {
                title = "скачиваем " + _updateInfo.Version + " · " + _updatePercent + "%";
                subtitle = "не закрывайте GameHelper";
            }
            else
            {
                title = "доступно обновление " + _updateInfo.Version;
                subtitle = "нажмите, чтобы обновить · " + Updater.SizeText(_updateInfo.Size);
            }

            float textX = iconX + 32f;
            Theme.DrawText(g, title, Theme.SmallBold, accent, textX, r.Y + 6f);
            Theme.DrawText(g, subtitle, Theme.Tiny, failed ? Theme.Danger : Theme.Muted, textX, r.Y + r.Height - 19f);

            if (!_updateBusy)
            {
                RectangleF chip = new RectangleF(r.Right - 96f, r.Y + 7f, 86f, r.Height - 14f);
                Theme.DrawPill(g, chip, Theme.Alpha(accent, 215), Theme.Alpha(accent, 255), "ОБНОВИТЬ", Theme.Tiny, Theme.Bg);
            }
        }

        private void RefreshFooter()
        {
            Invalidate(new Rectangle(0, Height - FooterHeight, Width, FooterHeight));
        }

        private void RefreshSidebarAction()
        {
            RectangleF r = SidebarActionRect();
            Invalidate(new Rectangle((int)r.X - 16, (int)r.Y - 16, (int)r.Width + 32, (int)r.Height + 32));
        }

        private async void StartUpdateCheck()
        {
            if (_updateBusy || _updateInfo != null || IsDisposed) return;
            try
            {
                UpdateInfo info = await Updater.CheckAsync();
                if (IsDisposed) return;
                if (info == null)
                {
                    _settingsPage.NotifyUpToDate();
                    return;
                }
                _updateInfo = info;
                _updateError = "";
                RefreshFooter();
                RefreshSidebarAction();
            }
            catch
            {
            }
        }

        /// <summary>Клик по плашке: качаем сборку и перезапускаемся уже новой версией.</summary>
        private async void BeginUpdate()
        {
            if (_updateBusy || _updateInfo == null) return;
            _updateBusy = true;
            _updatePercent = 0;
            _updateError = "";
            RefreshFooter();
            RefreshSidebarAction();

            try
            {
                string file = await Updater.DownloadAsync(delegate(int percent)
                {
                    _updatePercent = percent;
                    RefreshFooter();
                    RefreshSidebarAction();
                });
                _updatePercent = 100;
                RefreshFooter();
                RefreshSidebarAction();
                if (Updater.Install(file))
                {
                    Close();
                    return;
                }
                _updateError = "не удалось запустить установку";
            }
            catch (Exception ex)
            {
                _updateError = ex.Message;
            }

            _updateBusy = false;
            RefreshFooter();
            RefreshSidebarAction();
        }

        /// <summary>Публикация текущей сборки всем пользователям (только владелец).</summary>
        private async void PublishBuild()
        {
            if (_publishBusy) return;
            _publishBusy = true;
            _publishState = 1;
            _publishNote = "";
            _publishSent = 0;
            _publishTotal = 0;
            if (_settingsPage != null) _settingsPage.SetPublishStatus("публикуем сборку " + Updater.Current + "…", true);
            Invalidate(new Rectangle(0, 0, SidebarWidth, Height));

            Action<long, long> progress = delegate(long sent, long total)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _publishSent = sent;
                        _publishTotal = total;
                        RefreshSidebarAction();
                    });
                }
                catch (InvalidOperationException)
                {
                }
            };

            try
            {
                UpdateInfo info = await AdminApi.PublishAsync(Updater.Current, "GameHelper " + Updater.Current, progress);
                if (info == null)
                {
                    _publishState = 3;
                    if (_settingsPage != null) _settingsPage.SetPublishStatus("сервер не принял сборку", false);
                }
                else
                {
                    _publishState = 2;
                    _publishNote = info.Version;
                    if (_settingsPage != null)
                    {
                        _settingsPage.SetPublishStatus("опубликовано · " + info.Version + " · " + Updater.SizeText(info.Size) + " · увидят все", true);
                    }
                    _updateInfo = null;
                    _updateError = "";
                    RefreshFooter();
                }
            }
            catch (Exception ex)
            {
                _publishState = 3;
                if (_settingsPage != null) _settingsPage.SetPublishStatus(ex.Message, false);
            }

            _publishBusy = false;
            Invalidate(new Rectangle(0, 0, SidebarWidth, Height));
            RefreshSidebarAction();

            if (_publishReset == null)
            {
                _publishReset = new Timer();
                _publishReset.Interval = 6000;
                _publishReset.Tick += delegate
                {
                    _publishReset.Stop();
                    _publishState = 0;
                    Invalidate(new Rectangle(0, 0, SidebarWidth, Height));
                };
            }
            _publishReset.Stop();
            _publishReset.Start();
        }

        private void UpdateOverlayButton()
        {
            if (_toggleButton == null) return;
            _toggleButton.Caption = _overlayVisible ? "Скрыть прицел" : "Показать прицел";
            _toggleButton.Kind = _overlayVisible ? ActionKind.Soft : ActionKind.Primary;
            _toggleButton.ShowPlay = !_overlayVisible;
            _toggleButton.Invalidate();
        }

        /// <summary>
        /// Переключатель «Плавные анимации (60 FPS)».
        /// При выключении все переходы завершаются мгновенно.
        /// </summary>
        private void ApplyAnimationMode()
        {
            Anim.Smooth = _prefs.SmoothAnimations;
            if (Anim.Smooth) return;

            FinishSlide();
            _pageTimer.Stop();
            if (_activePage != null) _activePage.Left = 0;
            _navVisual = _navTarget;
            _navTimer.Stop();
            if (_introTimer.Enabled)
            {
                _introTimer.Stop();
                Opacity = 1f;
            }
        }

        /// <summary>
        /// Игра в фокусе — только через GetForegroundWindow и имя процесса.
        /// Без чтения памяти и без инжекта.
        /// </summary>
        private void RefreshActiveGame()
        {
            if (_closing) return;
            string exe = GameWatcher.ForegroundExe();
            if (string.IsNullOrEmpty(exe)) return;
            if (!GameWatcher.LooksLikeGame(exe)) return;
            if (GameWatcher.SamePath(exe, Application.ExecutablePath)) return;
            if (GameWatcher.SamePath(exe, _activeGame)) return;

            _activeGame = exe;
            if (_aiPage != null) _aiPage.SetGame(exe);
            Invalidate(new Rectangle(SidebarWidth, 0, Width - SidebarWidth, HeaderHeight));
        }

        private void ShowPinnedAnswer()
        {
            if (_aiPage == null) return;
            string answer = _aiPage.LastAnswer;
            if (string.IsNullOrEmpty(answer)) return;
            if (_pinOverlay == null) _pinOverlay = new PinOverlay();
            _pinOverlay.ShowAnswer(answer, _aiPage.GameName);
            if (_settingsPage != null) _settingsPage.SetStatus("Ответ AI закреплён поверх игры.", true);
        }

        private string GameChipText()
        {
            string name = GameWatcher.ShortName(_activeGame);
            return string.IsNullOrEmpty(name) ? "" : name.ToUpperInvariant();
        }

        private void DrawGameChip(Graphics g)
        {
            float x = Width - 436f;
            float available = (Width - 216f) - x;   // справа остаётся место под кнопки окна
            if (available < 90f) return;

            float width = Math.Min(220f, available);
            RectangleF chip = new RectangleF(x, 20f, width, 26f);
            bool known = !string.IsNullOrEmpty(_activeGame);

            Theme.DrawPill(g, chip,
                Theme.Alpha(Theme.SurfaceRaised, Theme.IsLight ? 200 : 150),
                Theme.Alpha(Theme.BorderSoft, 160), "", Theme.Tiny, Theme.Muted);

            using (SolidBrush dot = new SolidBrush(known ? Theme.Alpha(Theme.Accent, (int)(150f + 105f * Pulse())) : Theme.MutedDim))
                g.FillEllipse(dot, chip.X + 10f, chip.Y + 10f, 5f, 5f);

            string label = known ? ("ИГРА · " + GameChipText()) : "ИГРА НЕ ВЫБРАНА";
            Theme.DrawText(g, Fit(g, label, Theme.Tiny, width - 24f), Theme.Tiny,
                known ? Theme.TextSoft : Theme.MutedDim, chip.X + 22f, chip.Y + 7f);
        }

        private static string Fit(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (g.MeasureString(text, font).Width <= maxWidth) return text;
            string cut = text;
            while (cut.Length > 1 && g.MeasureString(cut + "…", font).Width > maxWidth)
            {
                cut = cut.Substring(0, cut.Length - 1);
            }
            return cut + "…";
        }

        private void OnPresetClicked(PresetCard card)
        {
            if (card == null) return;
            ApplyPreset(card.Preset);
        }

        private void ApplyPreset(CrosshairPreset preset)
        {
            if (preset == null) return;

            if (preset.Id != _selectedId)
            {
                SaveCurrentStyle();
                CrosshairSettings saved;
                if (!_presets.TryGetValue(preset.Id, out saved))
                {
                    saved = CreateDefaultSettings(preset, _settings.Color, true);
                }
                _selectedId = preset.Id;
                _settings.CopyFrom(saved);
            }

            _settings.Style = preset.Style;
            _settings.ShowDot = preset.ShowDot;
            _settings.Sanitize();
            SaveCurrentStyle();

            _crosshairPage.Settings.RefreshFromModel();
            _crosshairPage.Preview.RefreshPreview();
            SyncSelection();
            UpdateOverlay();
            Invalidate();
            ScheduleSave();
        }

        private void OnResetRequested(object sender, EventArgs e)
        {
            CrosshairPreset preset = Presets.FindById(_selectedId);
            if (preset == null || preset.Style != _settings.Style)
            {
                preset = Presets.Find(_settings.Style, _settings.ShowDot);
            }

            if (preset == null)
            {
                _settings.Size = 16;
                _settings.Thickness = 2;
                _settings.Gap = 4;
            }
            else
            {
                _settings.Size = preset.Size;
                _settings.Thickness = preset.Thickness;
                _settings.Gap = preset.Gap;
            }

            _settings.Color = Theme.SwatchMint;
            _settings.Outline = true;
            _settings.Opacity = 100;
            _settings.OutlineWidth = 1;
            _settings.DotSize = 2;
            _settings.Scale = 100;
            _settings.Rotation = 0;
            _settings.Glow = false;
            _settings.GlowStrength = 45;
            _settings.RoundCaps = false;
            _settings.ImagePath = "";
            _settings.ImageScale = 100;
            _settings.Sanitize();
            SaveCurrentStyle();

            _crosshairPage.Settings.RefreshFromModel();
            _crosshairPage.Preview.RefreshPreview();
            UpdateOverlay();
            ScheduleSave();
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            _settings.Sanitize();
            bool switchedProfile = NormalizeVariantAfterDotToggle();
            SaveCurrentStyle();
            if (switchedProfile) _crosshairPage.Settings.RefreshFromModel();
            _crosshairPage.Preview.RefreshPreview();
            SyncSelection();
            UpdateOverlay();
            Invalidate();
            ScheduleSave();
        }

        private void OnPreferencesChanged(object sender, EventArgs e)
        {
            _prefs.Sanitize();
            ApplyHotkey();
            ApplyHudHotkey();
            ApplyStartupSetting();
            if (_crosshairPage != null) _crosshairPage.Settings.RefreshFromModel();
            if (_settingsPage != null) _settingsPage.RefreshFromModel();
            UpdateOverlay();
            UpdateProfileWatcher();
            Invalidate();
            ScheduleSave();
        }

        private void ApplyScreenFilter()
        {
            ApplyColorGrade(false);
        }

        /// <summary>Кривая гаммы: включаем только когда эффекты разрешены (и игра в фокусе, если так задано).</summary>
        private void ApplyColorGrade(bool force)
        {
            if (_prefs == null) return;
            bool wanted = _prefs.GradeEnabled && (!_prefs.GradeGameOnly || GradeTargetFocused());
            if (!wanted)
            {
                if (_gradeOn || ColorGrade.Active) ColorGrade.Restore();
                _gradeOn = false;
                if (_filterPage != null) _filterPage.RefreshStatus();
                return;
            }
            if (!force && _gradeOn && ColorGrade.Active) return;
            ColorGrade.Apply(_prefs.GradeBrightness, _prefs.GradeContrast, _prefs.GradeGamma,
                _prefs.GradeShadows, _prefs.GradeHighlights, _prefs.GradeTemperature, _prefs.GradeTint);
            _gradeOn = true;
            if (_filterPage != null)
            {
                _filterPage.RefreshStatus();
                _filterPage.Invalidate();
            }
        }

        /// <summary>
        /// Тихая перепроверка лицензии на сервере. Если ключ отозван или
        /// привязан к другому ПК, AI-страница сразу закрывается.
        /// </summary>
        private async void StartLicenseCheck()
        {
            if (_licenseBusy) return;
            if (!License.IsSessionValid) return;
            _licenseBusy = true;
            try
            {
                bool ok = await License.RevalidateAsync().ConfigureAwait(true);
                if (!ok && _aiPage != null)
                {
                    _aiPage.RefreshLicenseState();
                }
            }
            catch
            {
            }
            finally
            {
                _licenseBusy = false;
            }
        }

        private bool GradeTargetFocused()
        {
            string path = _prefs.GraphicsGamePath;
            if (string.IsNullOrEmpty(path)) path = _prefs.ResolutionGamePath;
            if (string.IsNullOrEmpty(path)) return false;
            string active = OpenAppService.ForegroundProcessPath();
            if (string.IsNullOrEmpty(active)) return false;
            try
            {
                return string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(active),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(path, active, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void ApplyGeneralSettings()
        {
            _prefs.Sanitize();
            ApplyAnimationMode();
            ApplyHotkey();
            ApplyHudHotkey();
            ApplyStartupSetting();
            if (_crosshairPage != null) _crosshairPage.Settings.RefreshFromModel();
            if (_settingsPage != null) _settingsPage.RefreshFromModel();
            if (_filterPage != null) _filterPage.RefreshFromModel();
            if (_audioPage != null) _audioPage.RefreshFromModel();
            ApplyScreenFilter();
            UpdateOverlay();
            UpdateProfileWatcher();
            ScheduleSave();
            Invalidate();
        }

        private void UpdateProfileWatcher()
        {
            if (_profileWatcher == null || _profilesPage == null) return;
            _profileWatcher.Update(_profilesPage.Profiles, _prefs.AutoSwitchProfiles);
        }

        private void ApplySelectedProfile()
        {
            GameProfile p = _profilesPage.SelectedProfile;
            if (p == null) return;
            ApplyProfile(p, false);
        }

        private void CaptureSelectedProfile()
        {
            GameProfile p = _profilesPage.SelectedProfile;
            if (p == null) return;
            SaveCurrentStyle();

            p.Crosshair = _settings.Copy();
            p.CrosshairPresetId = _selectedId;
            p.Width = _prefs.ResolutionWidth;
            p.Height = _prefs.ResolutionHeight;
            p.Refresh = _prefs.ResolutionRefresh;
            p.DisableFsOpt = _prefs.GraphicsDisableFullscreenOpt;
            p.HighGpu = _prefs.GraphicsHighGpu;
            p.HighPriority = _prefs.GraphicsHighPriority;
            p.GameMode = _prefs.GraphicsGameMode;
            p.DisableDvr = _prefs.GraphicsDisableDvr;
            if (string.IsNullOrEmpty(p.ExePath))
            {
                if (!string.IsNullOrEmpty(_prefs.GraphicsGamePath)) p.ExePath = _prefs.GraphicsGamePath;
                else if (!string.IsNullOrEmpty(_prefs.ResolutionGamePath)) p.ExePath = _prefs.ResolutionGamePath;
            }
            p.Sanitize();

            _profilesPage.RefreshSelected();
            GameProfileStore.Save(_profilesPage.Profiles);
            UpdateProfileWatcher();
            _profilesPage.SetStatus("Текущий прицел и настройки записаны в профиль.", true);
            ScheduleSave();
        }

        private void ApplyProfile(GameProfile p, bool automatic)
        {
            if (p == null || _applyingProfile) return;
            _applyingProfile = true;
            List<string> errors = new List<string>();
            try
            {
                if (p.ApplyCrosshair)
                {
                    if (automatic && _prefs.ProfileRestoreCrosshair)
                    {
                        SaveCurrentStyle();
                        _profileSnapshot = _settings.Copy();
                        _profileSnapshotId = _selectedId;
                    }

                    SaveCurrentStyle();
                    CrosshairSettings next = p.Crosshair == null ? new CrosshairSettings() : p.Crosshair.Copy();
                    next.Sanitize();
                    _settings.CopyFrom(next);
                    _selectedId = FindProfilePresetId(p, next);
                    _presets[_selectedId] = _settings.Copy();
                    _crosshairPage.Settings.RefreshFromModel();
                    _crosshairPage.Preview.RefreshPreview();
                    SyncSelection();
                    UpdateOverlay();
                }

                if (p.ApplyResolution && p.Width > 0 && p.Height > 0)
                {
                    DisplayMode current = DisplayManager.GetCurrent();
                    bool different = current.Width != p.Width || current.Height != p.Height ||
                        (p.Refresh > 0 && current.Refresh != p.Refresh);
                    if (different)
                    {
                        string error = DisplayManager.Apply(p.Width, p.Height, p.Refresh);
                        if (string.IsNullOrEmpty(error))
                        {
                            if (automatic)
                            {
                                _profileDisplayBefore = current;
                                _profileDisplayChanged = true;
                            }
                        }
                        else
                        {
                            errors.Add("Разрешение: " + error);
                        }
                    }
                }

                if (p.ApplyGraphics && !string.IsNullOrEmpty(p.ExePath))
                {
                    string profile = GraphicsTools.ApplyProfile(p.ExePath, p.DisableFsOpt, p.HighGpu);
                    if (!string.IsNullOrEmpty(profile) && profile.IndexOf("не удалось", StringComparison.OrdinalIgnoreCase) >= 0)
                        errors.Add(profile);
                    string mode = GraphicsTools.SetGameMode(p.GameMode);
                    string dvr = GraphicsTools.SetGameDvr(p.DisableDvr);
                    if (!string.IsNullOrEmpty(mode) && mode.IndexOf("не удалось", StringComparison.OrdinalIgnoreCase) >= 0) errors.Add(mode);
                    if (!string.IsNullOrEmpty(dvr) && dvr.IndexOf("не удалось", StringComparison.OrdinalIgnoreCase) >= 0) errors.Add(dvr);
                    if (p.HighPriority) SetHighPriority(p.ExePath);
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
            finally
            {
                _applyingProfile = false;
            }

            string status = automatic ? "Автопрофиль: " + p.Name + " применён." : "Профиль «" + p.Name + "» применён.";
            if (errors.Count > 0) status += " " + string.Join(" ", errors.ToArray());
            if (_profilesPage != null) _profilesPage.SetStatus(status, errors.Count == 0);
            Toast.Show(status.TrimEnd('.'));
            ScheduleSave();
            Invalidate();
        }

        private string FindProfilePresetId(GameProfile p, CrosshairSettings settings)
        {
            CrosshairPreset byId = Presets.FindById(p.CrosshairPresetId);
            if (byId != null && byId.Style == settings.Style && byId.ShowDot == settings.ShowDot) return byId.Id;
            CrosshairPreset byStyle = Presets.Find(settings.Style, settings.ShowDot);
            if (byStyle != null) return byStyle.Id;
            return string.IsNullOrEmpty(p.CrosshairPresetId) ? _selectedId : p.CrosshairPresetId;
        }

        private static void SetHighPriority(string exePath)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(exePath);
                Process[] processes = Process.GetProcessesByName(name);
                for (int i = 0; i < processes.Length; i++)
                {
                    try
                    {
                        if (string.Equals(processes[i].MainModule.FileName, exePath, StringComparison.OrdinalIgnoreCase))
                        {
                            processes[i].PriorityClass = ProcessPriorityClass.High;
                            break;
                        }
                    }
                    catch { }
                    finally { processes[i].Dispose(); }
                }
            }
            catch { }
        }

        private void OnProfileActivated(GameProfile p)
        {
            if (_closing) return;
            ApplyProfile(p, true);
        }

        private void OnProfileDeactivated()
        {
            if (_closing) return;
            string restored = "";

            if (_profileSnapshot != null && _prefs.ProfileRestoreCrosshair)
            {
                SaveCurrentStyle();
                _settings.CopyFrom(_profileSnapshot);
                _selectedId = _profileSnapshotId;
                _settings.Sanitize();
                _presets[_selectedId] = _settings.Copy();
                _crosshairPage.Settings.RefreshFromModel();
                _crosshairPage.Preview.RefreshPreview();
                SyncSelection();
                UpdateOverlay();
                restored = " Прицел возвращён.";
            }
            _profileSnapshot = null;
            _profileSnapshotId = "";

            if (_profileDisplayChanged)
            {
                string error = DisplayManager.Restore(_profileDisplayBefore);
                _profileDisplayChanged = false;
                if (!string.IsNullOrEmpty(error)) restored += " Разрешение: " + error;
            }

            if (_profilesPage != null) _profilesPage.SetStatus("Игра не активна. Профиль снят." + restored, true);
            ScheduleSave();
            Invalidate();
        }

        private void ExportSettings()
        {
            SaveCurrentStyle();
            ConfigStore.SavePresets(_presets, _selectedId, _prefs);
            GameProfileStore.Save(_profilesPage.Profiles);
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Экспорт настроек GameHelper";
                dialog.Filter = "GameHelper (*.ghcfg)|*.ghcfg|Все файлы (*.*)|*.*";
                dialog.FileName = "GameHelper-" + DateTime.Now.ToString("yyyy-MM-dd") + ".ghcfg";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string settings = File.Exists(ConfigStore.FilePath) ? File.ReadAllText(ConfigStore.FilePath, Encoding.UTF8) : "";
                    string profiles = File.Exists(GameProfileStore.FilePath) ? File.ReadAllText(GameProfileStore.FilePath, Encoding.UTF8) : "";
                    StringBuilder text = new StringBuilder();
                    text.AppendLine("gamehelper-backup=1");
                    text.AppendLine("settings=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(settings)));
                    text.AppendLine("profiles=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(profiles)));
                    File.WriteAllText(dialog.FileName, text.ToString(), new UTF8Encoding(false));
                    _settingsPage.SetStatus("Экспортировано: " + dialog.FileName, true);
                }
                catch (Exception ex)
                {
                    _settingsPage.SetStatus("Не удалось экспортировать: " + ex.Message, false);
                }
            }
        }

        private void ImportSettings()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Импорт настроек GameHelper";
                dialog.Filter = "GameHelper (*.ghcfg)|*.ghcfg|Все файлы (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (MessageBox.Show(this, "Импорт заменит настройки и профили. Продолжить?", "GameHelper",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try
                {
                    string settings = null;
                    string profiles = null;
                    string[] lines = File.ReadAllLines(dialog.FileName, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        int eq = lines[i].IndexOf('=');
                        if (eq <= 0) continue;
                        string key = lines[i].Substring(0, eq);
                        string value = lines[i].Substring(eq + 1);
                        if (key == "settings") settings = Encoding.UTF8.GetString(Convert.FromBase64String(value));
                        else if (key == "profiles") profiles = Encoding.UTF8.GetString(Convert.FromBase64String(value));
                    }
                    if (settings == null) throw new InvalidDataException("В файле нет настроек.");
                    Directory.CreateDirectory(ConfigStore.Folder);
                    File.WriteAllText(ConfigStore.FilePath, settings, new UTF8Encoding(false));
                    if (profiles != null) File.WriteAllText(GameProfileStore.FilePath, profiles, new UTF8Encoding(false));
                    List<GameProfile> imported = GameProfileStore.Load();
                    _profilesPage.Profiles.Clear();
                    _profilesPage.Profiles.AddRange(imported);
                    _profilesPage.RefreshProfiles();
                    UpdateProfileWatcher();
                    _settingsPage.SetStatus("Импорт выполнен. Перезапустите GameHelper для применения.", true);
                    MessageBox.Show(this, "Настройки импортированы. Перезапустите GameHelper.", "GameHelper",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    _settingsPage.SetStatus("Не удалось импортировать: " + ex.Message, false);
                }
            }
        }

        private void OpenSettingsFolder()
        {
            try
            {
                Directory.CreateDirectory(ConfigStore.Folder);
                Process.Start("explorer.exe", "\"" + ConfigStore.Folder + "\"");
            }
            catch (Exception ex)
            {
                _settingsPage.SetStatus("Не удалось открыть папку: " + ex.Message, false);
            }
        }

        private void ResetGeneralSettings()
        {
            if (MessageBox.Show(this, "Сбросить общие настройки? Прицелы и профили останутся.", "GameHelper",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _prefs.AutoSwitchProfiles = true;
            _prefs.ProfileRestoreCrosshair = true;
            _prefs.AnchorToGameWindow = false;
            _prefs.HudHotkey = HudHotkeyPreset.CtrlAltH;
            _prefs.Hotkey = HotkeyPreset.CtrlAltX;
            _prefs.StartWithWindows = false;
            _settingsPage.RefreshFromModel();
            ApplyGeneralSettings();
            _settingsPage.SetStatus("Общие настройки сброшены.", true);
        }

        private void ApplyHudHotkey()
        {
            if (!IsHandleCreated) return;
            if (_hudHotkeyRegistered)
            {
                UnregisterHotKey(Handle, HudHotkeyId);
                _hudHotkeyRegistered = false;
            }

            uint modifiers;
            uint key;
            GetHudHotkey(_prefs.HudHotkey, out modifiers, out key);
            _hudHotkeyRegistered = RegisterHotKey(Handle, HudHotkeyId, modifiers, key);
            if (!_hudHotkeyRegistered && _settingsPage != null)
            {
                _settingsPage.SetStatus("Клавиша HUD занята другой программой.", false);
            }
        }

        private static void GetHudHotkey(HudHotkeyPreset hotkey, out uint modifiers, out uint key)
        {
            modifiers = MOD_NOREPEAT;
            key = (uint)Keys.H;
            switch (hotkey)
            {
                case HudHotkeyPreset.F10:
                    key = (uint)Keys.F10;
                    break;
                case HudHotkeyPreset.CtrlAltU:
                    modifiers |= MOD_CONTROL | MOD_ALT;
                    key = (uint)Keys.U;
                    break;
                default:
                    modifiers |= MOD_CONTROL | MOD_ALT;
                    key = (uint)Keys.H;
                    break;
            }
        }

        private void ApplyHotkey()
        {
            if (!IsHandleCreated) return;
            if (_hotkeyRegistered)
            {
                UnregisterHotKey(Handle, HotkeyId);
                _hotkeyRegistered = false;
            }

            uint modifiers;
            uint key;
            GetHotkey(_prefs.Hotkey, out modifiers, out key);
            _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, modifiers, key);

            if (!_hotkeyRegistered && _prefs.Hotkey != HotkeyPreset.CtrlAltX)
            {
                _prefs.Hotkey = HotkeyPreset.CtrlAltX;
                GetHotkey(_prefs.Hotkey, out modifiers, out key);
                _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, modifiers, key);
                if (_crosshairPage != null) _crosshairPage.Settings.RefreshFromModel();
            }
            Invalidate();
        }

        private static void GetHotkey(HotkeyPreset hotkey, out uint modifiers, out uint key)
        {
            modifiers = MOD_NOREPEAT;
            key = (uint)Keys.X;
            switch (hotkey)
            {
                case HotkeyPreset.F8: key = (uint)Keys.F8; break;
                case HotkeyPreset.Insert: key = (uint)Keys.Insert; break;
                case HotkeyPreset.CtrlAltC:
                    modifiers |= MOD_CONTROL | MOD_ALT;
                    key = (uint)Keys.C;
                    break;
                default:
                    modifiers |= MOD_CONTROL | MOD_ALT;
                    key = (uint)Keys.X;
                    break;
            }
        }

        private string HotkeyText()
        {
            switch (_prefs.Hotkey)
            {
                case HotkeyPreset.F8: return "F8";
                case HotkeyPreset.Insert: return "Insert";
                case HotkeyPreset.CtrlAltC: return "Ctrl + Alt + C";
                default: return "Ctrl + Alt + X";
            }
        }

        private void ApplyMacroBinding()
        {
            if (!IsHandleCreated) return;
            for (int i = 0; i < AppPreferences.MaxMacros; i++) UnregisterHotKey(Handle, MacroHotkeyId + i);
            _macroHotkeyRegistered = false;
            if (_mouseHook != null) _mouseHook.Stop();

            _prefs.EnsureMacros();
            int enabled = 0;
            int ready = 0;
            int busy = 0;
            bool needsMouse = false;
            string firstTrigger = "";
            for (int i = 0; i < _prefs.Macros.Count; i++)
            {
                MacroConfig one = _prefs.Macros[i];
                if (one == null || !one.Enabled) continue;
                enabled++;
                if (firstTrigger.Length == 0) firstTrigger = one.Trigger;
                if (one.Trigger == "Mouse4" || one.Trigger == "Mouse5") { needsMouse = true; ready++; continue; }
                uint mods;
                uint key;
                if (!GetMacroHotkey(one.Trigger, out mods, out key)) continue;
                if (RegisterHotKey(Handle, MacroHotkeyId + i, mods, key))
                {
                    ready++;
                    _macroHotkeyRegistered = true;
                }
                else
                {
                    busy++;
                }
            }
            if (needsMouse && !_mouseHook.Start()) ready--;

            if (enabled == 0)
            {
                _macroPage.SetStatus("Все макросы выключены. Включите нужный переключателем ниже.", false);
            }
            else if (_prefs.Macros.Count > 1)
            {
                string text = "Работают " + ready + " из " + _prefs.Macros.Count + " макросов";
                if (busy > 0) text += ", занято триггеров: " + busy;
                _macroPage.SetStatus(text + ".", busy == 0);
            }
            else
            {
                _macroPage.SetStatus(ready > 0
                    ? "Макрос готов. Триггер: " + firstTrigger
                    : "Триггер " + firstTrigger + " занят другой программой.", ready > 0);
            }
        }

        private static bool GetMacroHotkey(string trigger, out uint modifiers, out uint key)
        {
            modifiers = MOD_NOREPEAT;
            key = 0;
            if (trigger == "F6") { key = (uint)Keys.F6; return true; }
            if (trigger == "F7") { key = (uint)Keys.F7; return true; }
            if (trigger == "F9") { key = (uint)Keys.F9; return true; }
            if (trigger == "Ctrl+Alt+M")
            {
                modifiers |= MOD_CONTROL | MOD_ALT;
                key = (uint)Keys.M;
                return true;
            }
            return false;
        }

        private void StartMacroTest()
        {
            if (_macro.IsRunning) return;
            _macro.Play(_prefs.Macro);
        }

        private void RunMacro(int index)
        {
            _prefs.EnsureMacros();
            if (index < 0 || index >= _prefs.Macros.Count) return;
            MacroConfig one = _prefs.Macros[index];
            if (one == null || !one.Enabled) return;
            if (_macro.IsRunning) return;
            _macro.Play(one);
        }

        private void OnMacroStateChanged(object sender, EventArgs e)
        {
            if (IsDisposed || _closing) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    bool running = _macro.IsRunning;
                    _macroPage.SetRunning(running);
                    _macroPage.SetStatus(running ? "Выполняю последовательность..." : "Макрос завершён.", running);
                });
            }
            catch
            {
            }
        }

        private void OnMouseButton(int button)
        {
            if (_closing) return;
            _prefs.EnsureMacros();
            for (int i = 0; i < _prefs.Macros.Count; i++)
            {
                MacroConfig one = _prefs.Macros[i];
                if (one == null || !one.Enabled) continue;
                if (one.Trigger == "Mouse4" && button == 1) RunMacro(i);
                else if (one.Trigger == "Mouse5" && button == 2) RunMacro(i);
            }
        }

        private void ToggleOverlay()
        {
            if (!_overlayVisible)
            {
                try
                {
                    if (_overlay == null) _overlay = new OverlayForm(_settings, _prefs);
                    else _overlay.ApplySettings(_settings, _prefs);
                    _overlay.Show();
                    _overlayVisible = true;
                    _toggleHidden = false;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Не удалось показать оверлей.\n\n" + ex.Message, "GameHelper", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else
            {
                if (_overlay != null) _overlay.Hide();
                _overlayVisible = false;
            }
            UpdateOverlayButton();
            UpdateTrayText();
            Toast.Show(_overlayVisible ? "Прицел показан" : "Прицел скрыт");
            Invalidate();
        }

        private void UpdateOverlay()
        {
            if (_overlayVisible && _overlay != null) _overlay.ApplySettings(_settings, _prefs);
        }

        private int HoldHideVk()
        {
            return _prefs.HoldHide == HoldHidePreset.Custom ? _prefs.HoldHideCustomVk : HoldKeyVk(_prefs.HoldHide);
        }

        private int HideToggleVk()
        {
            return _prefs.HideToggle == HoldHidePreset.Custom ? _prefs.HideToggleCustomVk : HoldKeyVk(_prefs.HideToggle);
        }

        private static int HoldKeyVk(HoldHidePreset preset)
        {
            switch (preset)
            {
                case HoldHidePreset.F9: return 0x78;
                case HoldHidePreset.F7: return 0x76;
                case HoldHidePreset.RightAlt: return 0xA5;
                case HoldHidePreset.Mouse4: return 0x05;
                case HoldHidePreset.Mouse5: return 0x06;
                default: return 0;
            }
        }

        /// <summary>
        /// Удержание клавиши временно убирает прицел: пока клавиша зажата, оверлей
        /// скрыт, после отпускания возвращается (если он был включён до этого).
        /// </summary>
        private void OnHoldTick()
        {
            if (_closing || IsDisposed) return;

            int vk = HoldHideVk();
            if (vk == 0)
            {
                ReleaseHold();
                return;
            }

            bool down = (GetAsyncKeyState(vk) & 0x8000) != 0;
            if (down && !_holdKeyDown)
            {
                _holdKeyDown = true;
                if (_overlayVisible && _overlay != null)
                {
                    _overlay.Hide();
                    _holdHidden = true;
                }
            }
            else if (!down && _holdKeyDown)
            {
                ReleaseHold();
            }

            int tvk = HideToggleVk();
            if (tvk == 0)
            {
                _toggleKeyDown = false;
                if (_toggleHidden) ShowOverlayBack();
                return;
            }

            bool tdown = (GetAsyncKeyState(tvk) & 0x8000) != 0;
            if (tdown && !_toggleKeyDown)
            {
                _toggleKeyDown = true;
                if (!_toggleHidden)
                {
                    _toggleHidden = true;
                    if (_overlayVisible && _overlay != null) _overlay.Hide();
                }
                else
                {
                    ShowOverlayBack();
                }
                RefreshFooterStatus();
            }
            else if (!tdown && _toggleKeyDown)
            {
                _toggleKeyDown = false;
            }
        }

        /// <summary>Возвращает прицел на экран, если он скрыт переключателем.</summary>
        private void ShowOverlayBack()
        {
            _toggleHidden = false;
            if (_overlayVisible && !_holdHidden && _overlay != null) _overlay.Show();
            RefreshFooterStatus();
        }

        /// <summary>Точечная перерисовка статуса прицела в футере.</summary>
        private void RefreshFooterStatus()
        {
            if (!_closing && !IsDisposed)
                Invalidate(new Rectangle(SidebarWidth, Height - FooterHeight, Math.Max(320, Width - SidebarWidth), FooterHeight));
        }

        private void ReleaseHold()
        {
            _holdKeyDown = false;
            if (!_holdHidden) return;
            _holdHidden = false;
            if (_overlayVisible && _overlay != null && !_toggleHidden) _overlay.Show();
        }

        private void ApplyHud()
        {
            if (_hud != null) _hud.Apply(_prefs);
            if (_hudPage != null) _hudPage.SetVisibleState(_prefs.HudEnabled);
            UpdateTrayText();
        }

        private void ApplyHudVisibility()
        {
            if (_prefs.HudEnabled)
            {
                if (_hud == null)
                {
                    _hud = new HudForm(_prefs);
                    _hud.FormClosed += delegate
                    {
                        _hud = null;
                        _hudVisible = false;
                        if (!_closing)
                        {
                            _prefs.HudEnabled = false;
                            if (_hudPage != null) _hudPage.SetVisibleState(false);
                            UpdateTrayText();
                            Invalidate();
                            ScheduleSave();
                        }
                    };
                }
                _hud.Apply(_prefs);
                if (!_hud.Visible) _hud.Show();
                _hudVisible = true;
            }
            else
            {
                if (_hud != null && _hud.Visible) _hud.Hide();
                _hudVisible = false;
            }
            if (_hudPage != null) _hudPage.SetVisibleState(_prefs.HudEnabled);
            UpdateTrayText();
            Invalidate();
        }

        private void ApplyStartupSetting()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (key == null) return;
                    string valueName = "GameHelper";
                    if (_prefs.StartWithWindows)
                    {
                        key.SetValue(valueName, "\"" + Application.ExecutablePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(valueName, false);
                    }
                    try { key.DeleteValue("GameHelper", false); }
                    catch { }
                }
            }
            catch
            {
            }
        }

        private void SyncSelection()
        {
            for (int i = 0; i < _crosshairPage.Cards.Length; i++)
            {
                _crosshairPage.Cards[i].Selected = _crosshairPage.Cards[i].Preset.Id == _selectedId;
            }
        }

        private bool NormalizeVariantAfterDotToggle()
        {
            CrosshairPreset current = Presets.FindById(_selectedId);
            if (current == null || _settings.ShowDot == current.ShowDot) return false;

            CrosshairPreset counterpart = Presets.Find(_settings.Style, _settings.ShowDot);
            if (counterpart == null || counterpart.Id == _selectedId) return false;
            if (counterpart.Style != current.Style) return false;

            SaveCurrentStyle();
            CrosshairSettings saved;
            if (_presets.TryGetValue(counterpart.Id, out saved))
            {
                _settings.CopyFrom(saved);
            }
            else
            {
                CrosshairSettings copy = _settings.Copy();
                copy.Style = counterpart.Style;
                copy.ShowDot = counterpart.ShowDot;
                copy.Sanitize();
                _presets[counterpart.Id] = copy;
                _settings.CopyFrom(copy);
            }

            _selectedId = counterpart.Id;
            _settings.Style = counterpart.Style;
            _settings.ShowDot = counterpart.ShowDot;
            return true;
        }

        private void SaveCurrentStyle()
        {
            if (_presets == null || _settings == null || string.IsNullOrEmpty(_selectedId)) return;
            _settings.Sanitize();
            _presets[_selectedId] = _settings.Copy();
        }

        private void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void CreateTrayIcon()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Font = Theme.Body;
            _trayMenu.ForeColor = Theme.Text;
            _trayMenu.ShowImageMargin = false;
            _trayMenu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());

            ToolStripMenuItem open = new ToolStripMenuItem("Открыть GameHelper");
            open.ForeColor = Theme.Text;
            open.Click += delegate { ShowApp(); };
            _trayMenu.Items.Add(open);

            _trayToggle = new ToolStripMenuItem("Показать прицел");
            _trayToggle.ForeColor = Theme.Text;
            _trayToggle.Click += delegate { ToggleOverlay(); };
            _trayMenu.Items.Add(_trayToggle);

            _trayHud = new ToolStripMenuItem("Показать HUD");
            _trayHud.ForeColor = Theme.Text;
            _trayHud.Click += delegate
            {
                _prefs.HudEnabled = !_prefs.HudEnabled;
                ApplyHudVisibility();
                _hudPage.SetVisibleState(_prefs.HudEnabled);
                ScheduleSave();
            };
            _trayMenu.Items.Add(_trayHud);

            _trayProfiles = new ToolStripMenuItem("Профили");
            _trayProfiles.ForeColor = Theme.Text;
            _trayProfiles.DropDown.Font = Theme.Body;
            _trayMenu.Items.Add(_trayProfiles);

            _trayPanel = new ToolStripMenuItem("Скрыть панель");
            _trayPanel.ForeColor = Theme.Text;
            _trayPanel.Click += delegate { TogglePanel(); };
            _trayMenu.Items.Add(_trayPanel);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("Выход");
            exit.ForeColor = Theme.Text;
            exit.Click += delegate
            {
                _allowClose = true;
                Close();
            };
            _trayMenu.Items.Add(exit);

            _tray = new NotifyIcon();
            _tray.Icon = Icon != null ? Icon : SystemIcons.Application;
            _tray.Text = "GameHelper — прицелы, макросы и HUD";
            _tray.ContextMenuStrip = _trayMenu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { TogglePanel(); };
            _trayMenu.Opening += delegate { UpdateTrayText(); };
        }

        private void UpdateTrayText()
        {
            if (_trayToggle != null) _trayToggle.Text = _overlayVisible ? "Скрыть прицел" : "Показать прицел";
            if (_trayHud != null) _trayHud.Text = _hudVisible ? "Скрыть HUD" : "Показать HUD";
            if (_trayPanel != null) _trayPanel.Text = Visible ? "Скрыть панель" : "Показать панель";
            if (_trayProfiles != null) RebuildTrayProfiles();
        }

        /// <summary>Подменю «Профили»: переключение игрового профиля прямо из трея.</summary>
        private void RebuildTrayProfiles()
        {
            ToolStripMenuItem menu = _trayProfiles;
            menu.DropDownItems.Clear();
            bool any = false;
            if (_profiles != null)
            {
                for (int i = 0; i < _profiles.Count; i++)
                {
                    GameProfile p = _profiles[i];
                    if (p == null || string.IsNullOrEmpty(p.Name)) continue;
                    any = true;
                    GameProfile captured = p;
                    ToolStripMenuItem one = new ToolStripMenuItem(p.Name);
                    one.ForeColor = Theme.Text;
                    if (!string.IsNullOrEmpty(p.CrosshairPresetId) &&
                        string.Equals(p.CrosshairPresetId, _selectedId, StringComparison.OrdinalIgnoreCase)) one.Checked = true;
                    one.Click += delegate { ApplyProfile(captured, false); };
                    menu.DropDownItems.Add(one);
                }
            }
            if (!any)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Профилей пока нет — создайте на странице «Игры»");
                empty.ForeColor = Theme.Muted;
                empty.Enabled = false;
                menu.DropDownItems.Add(empty);
            }
        }

        /// <summary>Ctrl+Alt+M или двойной клик по значку в трее: панель прячется,
        /// прицел и HUD продолжают работать.</summary>
        private void TogglePanel()
        {
            if (Visible || !IsDisposed)
            {
                if (Visible)
                {
                    Hide();
                    return;
                }
            }
            ShowApp();
            Toast.Show("Панель показана — Ctrl+Alt+M снова её скроет");
        }

        /// <summary>Ctrl+Alt+V: следующий прицел из списка пресетов — можно менять прямо в игре.</summary>
        private void CycleCrosshairPreset()
        {
            int index = -1;
            for (int i = 0; i < Presets.All.Length; i++)
            {
                if (string.Equals(Presets.All[i].Id, _selectedId, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            }
            if (index < 0)
            {
                for (int i = 0; i < Presets.All.Length; i++)
                {
                    if (Presets.All[i].Style == _settings.Style && Presets.All[i].ShowDot == _settings.ShowDot) { index = i; break; }
                }
            }
            int next = (index + 1) % Presets.All.Length;
            CrosshairPreset preset = Presets.All[next];
            ApplyPreset(preset);
            Toast.Show("Прицел: " + preset.Name);
        }

        /// <summary>Свернуть в трей с разовым объяснением (вместо диалога при закрытии).</summary>
        private void HideToTray()
        {
            Hide();
            if (!_trayExplained)
            {
                _trayExplained = true;
                if (_tray != null)
                    _tray.ShowBalloonTip(4000, "GameHelper",
                        "Свернулся в трей — прицел и HUD продолжают работать. Выход — правый клик по значку.",
                        ToolTipIcon.None);
            }
        }

        private void OnToastRaised(string text)
        {
            if (_closing || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new MethodInvoker(delegate { AddToast(text); }));
            }
            catch
            {
            }
        }

        private void AddToast(string text)
        {
            if (_closing || IsDisposed) return;
            ToastItem item = new ToastItem();
            item.Text = text.Length > 90 ? text.Substring(0, 90) + "…" : text;
            item.Start = Environment.TickCount;
            _toasts.Add(item);
            while (_toasts.Count > 3) _toasts.RemoveAt(0);
            if (_toastTimer != null && !_toastTimer.Enabled) _toastTimer.Start();
            Invalidate(ToastAreaRect());
        }

        private Rectangle ToastAreaRect()
        {
            int count = Math.Max(1, _toasts.Count + 1);
            int bottom = Height - FooterHeight - 14;
            return new Rectangle(Width - 380, bottom - count * 50 - 12, 392, count * 50 + 24);
        }

        /// <summary>Медленный «вдох-выдох» для живых подсветок: 1.8 секунды цикл.</summary>
        private float Pulse()
        {
            double t = Environment.TickCount / 1800.0 * Math.PI * 2.0;
            return (float)(0.5 + 0.5 * Math.Sin(t));
        }

        private void OnPulseTick(object sender, EventArgs e)
        {
            if (_closing || IsDisposed)
            {
                _pulseTimer.Stop();
                return;
            }
            Invalidate(new Rectangle(0, 40, SidebarWidth, 120));          // логотип и капсула
            Invalidate(new Rectangle(SidebarWidth, Height - FooterHeight, 300, FooterHeight)); // статус
            Invalidate(new Rectangle(Width - 460, 12, 240, 42));          // чип игры

            // Хвост света: пишем точку и двигаем его по хрому окна
            // (над страницами его двигает сама страница).
            try
            {
                Point sp = Cursor.Position;
                CursorLight.Record(sp);
                Point lp = PointToClient(sp);
                bool overChrome = lp.X < SidebarWidth || lp.Y < HeaderHeight || lp.Y > Height - FooterHeight;
                if (overChrome)
                {
                    Rectangle dirty = CursorLight.DirtyRect(this, 54f);
                    if (!dirty.IsEmpty)
                    {
                        Rectangle page = new Rectangle(SidebarWidth, HeaderHeight,
                            Math.Max(0, Width - SidebarWidth), Math.Max(0, Height - HeaderHeight - FooterHeight));
                        dirty.Intersect(page);
                        if (!dirty.IsEmpty) Invalidate(dirty);
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>Каскад появления пунктов меню при старте приложения.</summary>
        private float RevealAmount(int ordinal)
        {
            if (!Anim.Smooth || _revealStart == 0) return 1f;
            float t = (Environment.TickCount - _revealStart - ordinal * 55f) / 300f;
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return Anim.EaseOutCubic(t);
        }

        private void OnRevealTick(object sender, EventArgs e)
        {
            if (_closing || IsDisposed)
            {
                _revealTimer.Stop();
                return;
            }
            int elapsed = Environment.TickCount - _revealStart;
            int total = 640 + VisibleNavPages().Length * 55 + 200;
            Invalidate(new Rectangle(0, 60, SidebarWidth, Math.Min(Height, 90 + VisibleNavPages().Length * 44 + 60)));
            if (elapsed > total) _revealTimer.Stop();
        }

        private void OnToastTick(object sender, EventArgs e)
        {
            if (_closing || IsDisposed)
            {
                if (_toastTimer != null) _toastTimer.Stop();
                return;
            }
            if (_toasts.Count == 0)
            {
                _toastTimer.Stop();
                return;
            }
            int now = Environment.TickCount;
            bool removed = false;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                if (now - _toasts[i].Start > ToastLife + ToastOut)
                {
                    _toasts.RemoveAt(i);
                    removed = true;
                }
            }
            Invalidate(ToastAreaRect());
            if (removed) Invalidate(ToastAreaRect());
        }

        /// <summary>Свет за курсором на сайдбаре, шапке и футере.
        /// Точки над областью страниц пропускаем — там его рисует страница.</summary>
        private void DrawCursorLightChrome(Graphics g)
        {
            Rectangle page = new Rectangle(SidebarWidth, HeaderHeight,
                Math.Max(0, Width - SidebarWidth), Math.Max(0, Height - HeaderHeight - FooterHeight));
            g.SetClip(new Rectangle(0, 0, Width, Height));
            g.ExcludeClip(page);
            CursorLight.Draw(g, this, 24, 46f, 14, 34f);
            g.ResetClip();
        }

        private void DrawToasts(Graphics g)
        {
            if (_toasts.Count == 0) return;
            int now = Environment.TickCount;
            int bottom = Height - FooterHeight - 14;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                ToastItem item = _toasts[i];
                int age = now - item.Start;
                float a = 1f;
                if (age < 220) a = age / 220f;
                else if (age > ToastLife) a = 1f - (age - ToastLife) / (float)ToastOut;
                if (a < 0f) a = 0f;
                if (a > 1f) a = 1f;
                int alpha = (int)(a * 255f);
                float slide = (1f - a) * 16f;
                int idx = _toasts.Count - 1 - i;
                RectangleF r = new RectangleF(
                    Width - ToastWidth - 24f,
                    bottom - (idx + 1) * (ToastHeight + ToastGap) + slide,
                    ToastWidth, ToastHeight);
                using (GraphicsPath shadow = Theme.RoundRect(new RectangleF(r.X, r.Y + 3f, r.Width, r.Height), Theme.RadiusSmall))
                using (SolidBrush sh = new SolidBrush(Theme.Alpha(Color.Black, alpha / 5)))
                {
                    g.FillPath(sh, shadow);
                }
                using (GraphicsPath path = Theme.RoundRect(r, Theme.RadiusSmall))
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new RectangleF(r.X, r.Y, r.Width, r.Height + 1f),
                    Theme.Alpha(Theme.SurfaceRaised, alpha),
                    Theme.Alpha(Theme.Surface, alpha), 90f))
                {
                    g.FillPath(fill, path);
                }
                using (GraphicsPath path = Theme.RoundRect(r, Theme.RadiusSmall))
                using (Pen pen = new Pen(Theme.Alpha(Theme.Border, alpha), 1f))
                {
                    g.DrawPath(pen, path);
                }
                using (GraphicsPath bar = Theme.RoundRect(new RectangleF(r.X + 10f, r.Y + r.Height / 2f - 8f, 3f, 16f), 1.5f))
                using (SolidBrush accent = new SolidBrush(Theme.Alpha(Theme.Accent, alpha)))
                {
                    g.FillPath(accent, bar);
                }
                Theme.DrawText(g, item.Text, Theme.Body, Theme.Alpha(Theme.TextSoft, alpha), r.X + 26f, r.Y + r.Height / 2f - 9f);
            }
        }

        private void ShowApp()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void StyleMenu(ContextMenuStrip menu)
        {
            menu.ForeColor = Theme.Text;
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            for (int i = 0; i < menu.Items.Count; i++)
            {
                menu.Items[i].ForeColor = Theme.Text;
            }
        }

        private void OpenAiAssistant()
        {
            ShowPage(9, true);
            if (_aiPage != null) _aiPage.FocusPrompt();
        }

        private void ApplyTheme(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            Theme.Apply(key);
            _prefs.Theme = Theme.CurrentKey;
            BackColor = Theme.Bg;
            if (_pageHost != null) _pageHost.BackColor = Theme.Bg;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0f, 0f, Width, Height), Theme.WindowRadius))
            {
                Region = new Region(path);
            }
            InvalidateBackdrop();
            ApplyThemeTree(this);
            if (_hud != null) _hud.Apply(_prefs);
            if (_trayMenu != null) StyleMenu(_trayMenu);
            UpdateTrayText();
            _toggleButton.Invalidate();
            Invalidate(true);
            ScheduleSave();
        }

        private void ApplyThemeTree(Control parent)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                if (c is AiPage)
                {
                    ((AiPage)c).ApplyPalette();
                    continue;
                }
                if (c is GamePage)
                {
                    ((GamePage)c).ApplyPalette();
                }
                else if (c is SettingsPanel)
                {
                    c.BackColor = Theme.Bg;
                }
                else if (c is PreviewControl || c is PresetCard)
                {
                    c.BackColor = Theme.Bg;
                }
                else if (c is TextBox)
                {
                    c.BackColor = Theme.CardMid;
                    c.ForeColor = Theme.Text;
                }
                else if (c is LabeledSlider || c is LabeledToggle || c is ChoiceRow)
                {
                }
                else if (c is ActionButton || c is UiText)
                {
                }
                else if (c is IconButton)
                {
                    c.BackColor = Theme.Bg;
                }
                else if (c is Panel)
                {
                    c.BackColor = Theme.Bg;
                }
                c.Invalidate();
                if (c.HasChildren) ApplyThemeTree(c);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < HeaderHeight && e.X >= SidebarWidth &&
                TopTabIndexAt(e.X, e.Y) < 0)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if ((_updateInfo != null || !string.IsNullOrEmpty(_updateError)) && UpdateBannerRect().Contains(e.X, e.Y))
            {
                Cursor = _updateBusy ? Cursors.AppStarting : Cursors.Hand;
                base.OnMouseMove(e);
                return;
            }

            int action = SidebarActionMode();
            bool overAction = action != ActionNone && SidebarActionRect().Contains(e.X, e.Y);
            bool actionRunning = action == ActionDownloading || action == ActionPublishing;
            if (overAction != _sidebarActionHover)
            {
                _sidebarActionHover = overAction;
                Invalidate(new Rectangle(0, 0, SidebarWidth, Height));
            }

            int nav = e.X < SidebarWidth && !overAction ? NavIndexAt(e.X, e.Y) : -1;
            bool changed = nav != _hoverNav;
            if (changed)
            {
                _hoverPrev = _hoverNav;
                _hoverNav = nav;
                StartHoverAnim();
            }
            int topTab = e.X >= SidebarWidth ? TopTabIndexAt(e.X, e.Y) : -1;
            bool tabChanged = topTab != _hoverTopTab;
            _hoverTopTab = topTab;
            if (overAction) Cursor = actionRunning ? Cursors.AppStarting : Cursors.Hand;
            else if (nav >= 0 || topTab >= 0) Cursor = Cursors.Hand;
            else if (e.Y < HeaderHeight && e.X >= SidebarWidth && topTab < 0) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Default;
            if (changed) Invalidate(NavItemDirty());
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverNav != -1 || _sidebarActionHover)
            {
                _hoverPrev = _hoverNav;
                _hoverNav = -1;
                _sidebarActionHover = false;
                StartHoverAnim();
            }
            if (_hoverTopTab != -1)
            {
                _hoverTopTab = -1;
                Invalidate(new Rectangle(SidebarWidth, HeaderHeight - PropertyTabsHeight, Width - SidebarWidth, PropertyTabsHeight));
            }
            Cursor = Cursors.Default;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && (_updateInfo != null || !string.IsNullOrEmpty(_updateError)) &&
                UpdateBannerRect().Contains(e.X, e.Y))
            {
                _updateError = "";
                BeginUpdate();
                return;
            }

            int action = SidebarActionMode();
            if (e.Button == MouseButtons.Left && action != ActionNone && action != ActionDownloading &&
                action != ActionPublishing && SidebarActionRect().Contains(e.X, e.Y))
            {
                if (action == ActionUpdate || action == ActionUpdateError) BeginUpdate();
                else PublishBuild();
                return;
            }

            if (e.Button == MouseButtons.Left && e.X >= SidebarWidth && e.Y >= HeaderHeight - PropertyTabsHeight && e.Y < HeaderHeight)
            {
                int tab = TopTabIndexAt(e.X, e.Y);
                if (tab >= 0)
                {
                    ShowPage(TopTabPages[tab][0], true);
                    return;
                }
            }

            if (e.Button == MouseButtons.Left && e.X < SidebarWidth)
            {
                int nav = NavIndexAt(e.X, e.Y);
                if (nav >= 0)
                {
                    ShowPage(nav, true);
                    return;
                }
            }
            base.OnMouseUp(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyId)
                {
                    ToggleOverlay();
                    return;
                }
                if (id >= MacroHotkeyId && id < MacroHotkeyId + AppPreferences.MaxMacros)
                {
                    RunMacro(id - MacroHotkeyId);
                    return;
                }
                if (id == CaptureToggleHotkeyId)
                {
                    if (_resolutionPage != null) _resolutionPage.ToggleCaptureHotkey();
                    return;
                }
                if (id == CaptureStopHotkeyId)
                {
                    if (_resolutionPage != null) _resolutionPage.StopCapture();
                    return;
                }
                if (id == MenuHotkeyId)
                {
                    TogglePanel();
                    return;
                }
                if (id == CycleHotkeyId)
                {
                    CycleCrosshairPreset();
                    return;
                }
                if (id == HudHotkeyId)
                {
                    _prefs.HudEnabled = !_prefs.HudEnabled;
                    ApplyHudVisibility();
                    if (_hudPage != null) _hudPage.SetVisibleState(_prefs.HudEnabled);
                    if (_settingsPage != null) _settingsPage.RefreshFromModel();
                    ScheduleSave();
                    return;
                }
            }
            if (m.Msg == WM_XBUTTONDOWN)
            {
                int button = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                OnMouseButton(button);
            }
            if (m.Msg == WM_DISPLAYCHANGE)
            {
                _fitTimer.Stop();
                _fitTimer.Start();
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                // Крестик сворачивает в трей: прицел и HUD продолжают работать.
                // Реальный выход — правый клик по значку в трее.
                e.Cancel = true;
                HideToTray();
                return;
            }

            _closing = true;
            _allowClose = true;
            if (_resolutionPage != null) _resolutionPage.StopCapture();
            ColorGrade.Restore();
            _gradeOn = false;
            _saveTimer.Stop();
            _introTimer.Stop();
            _pageTimer.Stop();
            _navTimer.Stop();
            _filterTimer.Stop();
            _fitTimer.Stop();
            if (_resolutionPage != null)
            {
                _resolutionPage.AbortLaunch();
            }
            if (_profileDisplayChanged)
            {
                DisplayManager.Restore(_profileDisplayBefore);
                _profileDisplayChanged = false;
            }
            if (_profileWatcher != null) _profileWatcher.Dispose();
            SaveCurrentStyle();
            ConfigStore.SavePresets(_presets, _selectedId, _prefs);
            ConfigStore.SaveSnapshotJson(_prefs, _selectedId);
            if (_profilesPage != null) GameProfileStore.Save(_profilesPage.Profiles);

            if (_hotkeyRegistered)
            {
                UnregisterHotKey(Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            if (_macroHotkeyRegistered)
            {
                for (int i = 0; i < AppPreferences.MaxMacros; i++) UnregisterHotKey(Handle, MacroHotkeyId + i);
                _macroHotkeyRegistered = false;
            }
            if (_hudHotkeyRegistered)
            {
                UnregisterHotKey(Handle, HudHotkeyId);
                _hudHotkeyRegistered = false;
            }
            UnregisterHotKey(Handle, CaptureToggleHotkeyId);
            UnregisterHotKey(Handle, CaptureStopHotkeyId);
            UnregisterHotKey(Handle, MenuHotkeyId);
            UnregisterHotKey(Handle, CycleHotkeyId);
            if (_macro != null) _macro.Stop();
            if (_mouseHook != null) _mouseHook.Stop();

            if (_hud != null)
            {
                _hud.Hide();
                _hud.Dispose();
                _hud = null;
            }
            if (_overlay != null)
            {
                _overlay.Close();
                _overlay.Dispose();
                _overlay = null;
            }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }
            _saveTimer.Dispose();
            _introTimer.Dispose();
            _pageTimer.Dispose();
            _navTimer.Dispose();
            if (_toastTimer != null) _toastTimer.Dispose();
            if (_pulseTimer != null) _pulseTimer.Dispose();
            if (_revealTimer != null) _revealTimer.Dispose();
            _filterTimer.Dispose();
            ColorGrade.Restore();
            _fitTimer.Dispose();
            InvalidateBackdrop();
            _holdTimer.Stop();
            _holdTimer.Dispose();
            _gameTimer.Stop();
            _gameTimer.Dispose();
            if (_pinOverlay != null)
            {
                _pinOverlay.Hide();
                _pinOverlay.Dispose();
                _pinOverlay = null;
            }
            _mouseHook.Dispose();
            _macro.Dispose();
            base.OnFormClosing(e);
        }

        private sealed class DarkMenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Theme.SurfaceHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.SurfaceHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.SurfaceHover; } }
            public override Color SeparatorDark { get { return Theme.BorderSoft; } }
            public override Color SeparatorLight { get { return Theme.BorderSoft; } }
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
    }
}
