using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class SettingsPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly LabeledToggle _autoProfiles;
        private readonly LabeledToggle _restoreCrosshair;
        private readonly LabeledToggle _anchorGame;
        private readonly LabeledToggle _startWithWindows;
        private readonly LabeledToggle _smoothAnimations;
        private readonly ChoiceRow _theme;
        private readonly ChoiceRow _hotkey;
        private readonly ChoiceRow _hudHotkey;
        private readonly ChoiceRow _holdHide;
        private readonly ChoiceRow _hideToggle;
        private readonly ActionButton _export;
        private readonly ActionButton _import;
        private readonly ActionButton _openFolder;
        private readonly ActionButton _reset;
        private readonly UiText _status;
        private readonly ActionButton _publish;
        private readonly UiText _publishStatus;
        private readonly bool _admin;
        private bool _loading;

        public event EventHandler Changed;
        public event EventHandler ExportRequested;
        public event EventHandler ImportRequested;
        public event EventHandler OpenFolderRequested;
        public event EventHandler ResetRequested;
        public event EventHandler ThemeRequested;

        /// <summary>Только для владельца: выпустить текущую сборку всем пользователям.</summary>
        public event EventHandler PublishRequested;

        public string SelectedTheme
        {
            get { return Theme.ThemeKeys[_theme.SelectedIndex]; }
        }

        public SettingsPage(AppPreferences prefs)
            : base("Настройки", "Поведение, горячие клавиши и резервная копия")
        {
            _prefs = prefs;

            _autoProfiles = new LabeledToggle("Автопереключение игровых профилей", prefs.AutoSwitchProfiles);
            _autoProfiles.SetBounds(34, 70, 464, 28);
            _autoProfiles.ValueChanged += delegate { ApplyToggle(); };
            Controls.Add(_autoProfiles);

            _restoreCrosshair = new LabeledToggle("Возвращать прицел после выхода из игры", prefs.ProfileRestoreCrosshair);
            _restoreCrosshair.SetBounds(34, 104, 464, 28);
            _restoreCrosshair.ValueChanged += delegate { ApplyToggle(); };
            Controls.Add(_restoreCrosshair);

            _anchorGame = new LabeledToggle("Привязывать прицел к окну игры", prefs.AnchorToGameWindow);
            _anchorGame.SetBounds(34, 138, 464, 28);
            _anchorGame.ValueChanged += delegate { ApplyToggle(); };
            Controls.Add(_anchorGame);

            _startWithWindows = new LabeledToggle("Запускать GameHelper с Windows", prefs.StartWithWindows);
            _startWithWindows.SetBounds(34, 172, 464, 28);
            _startWithWindows.ValueChanged += delegate { ApplyToggle(); };
            Controls.Add(_startWithWindows);

            _smoothAnimations = new LabeledToggle("Анимации 60 FPS (Вкл/Выкл)", prefs.SmoothAnimations);
            _smoothAnimations.SetBounds(34, 360, 464, 28);
            _smoothAnimations.ValueChanged += delegate { ApplyToggle(); };
            Controls.Add(_smoothAnimations);

            _theme = new ChoiceRow("Оформление", Theme.ThemeNames, ThemeIndex());
            _theme.SetBounds(34, 392, 464, 34);
            _theme.ValueChanged += delegate
            {
                if (_loading) return;
                if (ThemeRequested != null) ThemeRequested(this, EventArgs.Empty);
            };
            Controls.Add(_theme);

            _hotkey = new ChoiceRow("Клавиша прицела", new string[] { "Ctrl + Alt + X", "F8", "Insert", "Ctrl + Alt + C" }, (int)prefs.Hotkey);
            _hotkey.SetBounds(34, 206, 464, 34);
            _hotkey.ValueChanged += delegate { ApplyChoice(); };
            Controls.Add(_hotkey);

            _hudHotkey = new ChoiceRow("Клавиша HUD", new string[] { "Ctrl + Alt + H", "F10", "Ctrl + Alt + U" }, (int)prefs.HudHotkey);
            _hudHotkey.SetBounds(34, 244, 464, 34);
            _hudHotkey.ValueChanged += delegate { ApplyChoice(); };
            Controls.Add(_hudHotkey);

            _holdHide = new ChoiceRow("Удерживать — скрыть",
                new string[] { "Выключено", "F9", "F7", "Right Alt", "Mouse 4", "Mouse 5", "Своё..." }, (int)prefs.HoldHide);
            _holdHide.SetBounds(34, 282, 464, 34);
            _holdHide.ValueChanged += delegate { ApplyChoice(); };
            Controls.Add(_holdHide);

            _hideToggle = new ChoiceRow("Нажатие — скрыть прицел",
                new string[] { "Выключено", "F9", "F7", "Right Alt", "Mouse 4", "Mouse 5", "Своё..." }, (int)prefs.HideToggle);
            _hideToggle.SetBounds(34, 320, 464, 34);
            _hideToggle.ValueChanged += delegate { ApplyChoice(); };
            Controls.Add(_hideToggle);

            _export = new ActionButton("ЭКСПОРТ НАСТРОЕК", ActionKind.Soft);
            _export.SetBounds(550, 70, 220, 38);
            _export.Click += delegate { if (ExportRequested != null) ExportRequested(this, EventArgs.Empty); };
            Controls.Add(_export);

            _import = new ActionButton("ИМПОРТ", ActionKind.Soft);
            _import.SetBounds(782, 70, 228, 38);
            _import.Click += delegate { if (ImportRequested != null) ImportRequested(this, EventArgs.Empty); };
            Controls.Add(_import);

            _openFolder = new ActionButton("ОТКРЫТЬ ПАПКУ НАСТРОЕК", ActionKind.Ghost);
            _openFolder.SetBounds(550, 120, 460, 36);
            _openFolder.Click += delegate { if (OpenFolderRequested != null) OpenFolderRequested(this, EventArgs.Empty); };
            Controls.Add(_openFolder);

            _reset = new ActionButton("СБРОСИТЬ ОБЩИЕ НАСТРОЙКИ", ActionKind.Danger);
            _reset.SetBounds(550, 164, 460, 36);
            _reset.Click += delegate { if (ResetRequested != null) ResetRequested(this, EventArgs.Empty); };
            Controls.Add(_reset);

            _status = new UiText("");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 520, 990, 26);

            // Блок обновлений видит только владелец по HWID. Кнопка публикации
            // переехала в сайдбар, здесь остаётся состояние последней публикации.
            _admin = AdminGate.IsAdmin;
            if (_admin)
            {
                _publish = new ActionButton("ВЫПУСТИТЬ ОБНОВЛЕНИЕ ДЛЯ ВСЕХ", ActionKind.Primary);
                _publish.SetBounds(550, 330, 460, 38);
                _publish.Click += delegate
                {
                    if (PublishRequested != null) PublishRequested(this, EventArgs.Empty);
                };
                Controls.Add(_publish);

                _publishStatus = new UiText("Версия " + Updater.Current + " · сборка готова к публикации");
                _publishStatus.TextFont = Theme.Tiny;
                _publishStatus.TextColor = Theme.MutedDim;
                _publishStatus.SetBounds(550, 374, 460, 40);
                Controls.Add(_publishStatus);
            }
            Controls.Add(_status);

            SetStatus("Настройки сохраняются автоматически.", true);
        }

        public void RefreshFromModel()
        {
            _loading = true;
            _autoProfiles.SetOnSilent(_prefs.AutoSwitchProfiles);
            _restoreCrosshair.SetOnSilent(_prefs.ProfileRestoreCrosshair);
            _anchorGame.SetOnSilent(_prefs.AnchorToGameWindow);
            _startWithWindows.SetOnSilent(_prefs.StartWithWindows);
            _smoothAnimations.SetOnSilent(_prefs.SmoothAnimations);
            _theme.SetIndexSilent(ThemeIndex());
            _hotkey.SetIndexSilent((int)_prefs.Hotkey);
            _hudHotkey.SetIndexSilent((int)_prefs.HudHotkey);
            _holdHide.SetIndexSilent((int)_prefs.HoldHide);
            _hideToggle.SetIndexSilent((int)_prefs.HideToggle);
            if (_prefs.HoldHide == HoldHidePreset.Custom)
                _holdHide.SetOptionText((int)HoldHidePreset.Custom, KeyCaptureDialog.Name(_prefs.HoldHideCustomVk));
            if (_prefs.HideToggle == HoldHidePreset.Custom)
                _hideToggle.SetOptionText((int)HoldHidePreset.Custom, KeyCaptureDialog.Name(_prefs.HideToggleCustomVk));
            _loading = false;
        }

        public void SetStatus(string text, bool good)
        {
            _status.Set(text, Theme.Small, good ? Theme.TextSoft : Theme.Warning);
        }

        /// <summary>Сервер уже раздаёт ровно эту версию — писать нечего.</summary>
        public void NotifyUpToDate()
        {
            SetPublishStatus("Версия " + Updater.Current + " · новее на сервере нет", true);
        }

        public void SetPublishStatus(string text, bool good)
        {
            if (_publishStatus == null) return;
            _publishStatus.Set(text, Theme.Tiny, good ? Theme.TextSoft : Theme.Warning);
        }

        private void ApplyToggle()
        {
            if (_loading) return;
            _prefs.AutoSwitchProfiles = _autoProfiles.On;
            _prefs.ProfileRestoreCrosshair = _restoreCrosshair.On;
            _prefs.AnchorToGameWindow = _anchorGame.On;
            _prefs.StartWithWindows = _startWithWindows.On;
            _prefs.SmoothAnimations = _smoothAnimations.On;
            RaiseChanged();
        }

        private void ApplyChoice()
        {
            if (_loading) return;
            _prefs.Hotkey = (HotkeyPreset)_hotkey.SelectedIndex;
            _prefs.HudHotkey = (HudHotkeyPreset)_hudHotkey.SelectedIndex;

            HoldHidePreset hold = (HoldHidePreset)_holdHide.SelectedIndex;
            if (hold == HoldHidePreset.Custom)
            {
                int vk = PromptCapture("БИНД: УДЕРЖАНИЕ — СКРЫТЬ");
                if (vk == 0) { RestoreBindRow(_holdHide, (int)_prefs.HoldHide, _prefs.HoldHideCustomVk); return; }
                _prefs.HoldHideCustomVk = vk;
                _holdHide.SetOptionText((int)HoldHidePreset.Custom, KeyCaptureDialog.Name(vk));
            }
            _prefs.HoldHide = hold;

            HoldHidePreset toggle = (HoldHidePreset)_hideToggle.SelectedIndex;
            if (toggle == HoldHidePreset.Custom)
            {
                int vk = PromptCapture("БИНД: НАЖАТИЕ — СКРЫТЬ ПРИЦЕЛ");
                if (vk == 0) { RestoreBindRow(_hideToggle, (int)_prefs.HideToggle, _prefs.HideToggleCustomVk); return; }
                _prefs.HideToggleCustomVk = vk;
                _hideToggle.SetOptionText((int)HoldHidePreset.Custom, KeyCaptureDialog.Name(vk));
            }
            _prefs.HideToggle = toggle;
            RaiseChanged();
        }

        private int PromptCapture(string title)
        {
            Form owner = FindForm();
            using (KeyCaptureDialog dlg = new KeyCaptureDialog())
            {
                dlg.Title = title;
                if (owner != null && !owner.IsDisposed) dlg.ShowDialog(owner);
                else dlg.ShowDialog();
                return dlg.CapturedVk;
            }
        }

        private void RestoreBindRow(ChoiceRow row, int presetIndex, int customVk)
        {
            _loading = true;
            row.SetIndexSilent(presetIndex);
            if ((HoldHidePreset)presetIndex == HoldHidePreset.Custom && customVk > 0)
                row.SetOptionText((int)HoldHidePreset.Custom, KeyCaptureDialog.Name(customVk));
            _loading = false;
        }

        private void RaiseChanged()
        {
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        private static int ThemeIndex()
        {
            string[] keys = Theme.ThemeKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                if (string.Equals(keys[i], Theme.CurrentKey, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return 0;
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            DrawCard(g, new RectangleF(16, 8, 500, 432), "ПОВЕДЕНИЕ", "Профили, прицел и клавиши", Theme.Accent);
            DrawCard(g, new RectangleF(532, 8, 496, 432), "ДАННЫЕ", "Импорт и папка настроек", Theme.Accent);
            DrawCard(g, new RectangleF(16, 456, 1012, 100), "СОХРАНЕНИЕ", "", Theme.Accent);

            if (_admin)
            {
                using (Pen line = new Pen(Theme.Alpha(Theme.BorderSoft, 120), 1f)) g.DrawLine(line, 550f, 276f, 1010f, 276f);
                Theme.DrawText(g, "ОБНОВЛЕНИЕ", Theme.Tiny, Theme.Accent, 550, 286);
                Theme.DrawText(g, "Выпустить текущую сборку всем пользователям", Theme.Small, Theme.Muted, 550, 302);
            }

            Theme.DrawText(g, "Один файл .ghcfg содержит настройки и игровые профили.", Theme.Small, Theme.Muted, 552, 214);
            Theme.DrawText(g, "Импорт заменяет файлы и требует перезапуска приложения.", Theme.Tiny, Theme.MutedDim, 552, 236);
            Theme.DrawText(g, "Сброс не удаляет прицелы и игровые профили.", Theme.Tiny, Theme.MutedDim, 552, 252);

            Theme.DrawText(g, "Папка настроек:", Theme.Small, Theme.Muted, 34, 500);
            Theme.DrawText(g, ConfigStore.Folder, Theme.Tiny, Theme.MutedDim, 128, 502);
            Theme.DrawText(g, "Удерживайте клавишу — прицел скрывается, отпустите — вернётся. Клавиша «Нажатие» скрывает до повторного нажатия.", Theme.Tiny, Theme.MutedDim, 34, 432);
        }
    }
}