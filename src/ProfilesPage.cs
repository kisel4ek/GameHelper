using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class ProfilesPage : GamePage
    {
        private readonly List<GameProfile> _profiles;
        private readonly ChoiceRow _choice;
        private readonly LabeledToggle _enabled;
        private readonly LabeledToggle _applyCrosshair;
        private readonly LabeledToggle _applyResolution;
        private readonly LabeledToggle _applyGraphics;
        private readonly TextBox _name;
        private readonly TextBox _exe;
        private readonly TextBox _width;
        private readonly TextBox _height;
        private readonly TextBox _refresh;
        private readonly ActionButton _new;
        private readonly ActionButton _delete;
        private readonly ActionButton _apply;
        private readonly ActionButton _browse;
        private readonly ActionButton _capture;
        private readonly ActionButton _save;
        private readonly UiText _status;
        private string _selectedId = "";
        private bool _loading;

        public event EventHandler ProfilesChanged;
        public event EventHandler ApplyRequested;
        public event EventHandler CaptureRequested;

        public ProfilesPage(List<GameProfile> profiles)
            : base("Профили", "Игра, прицел и режим экрана в одном профиле")
        {
            _profiles = profiles ?? new List<GameProfile>();
            if (_profiles.Count == 0)
            {
                GameProfile first = new GameProfile();
                first.Name = "Мой профиль";
                first.Crosshair = new CrosshairSettings();
                _profiles.Add(first);
            }

            _choice = new ChoiceRow("Профиль", Names(), 0);
            _choice.SetBounds(34, 164, 384, 34);
            _choice.ValueChanged += delegate
            {
                if (_loading) return;
                GameProfile p = _profiles[_choice.SelectedIndex];
                _selectedId = p.Id;
                LoadEditor();
                SetStatus("Выбран профиль «" + p.Name + "».", true);
            };
            Controls.Add(_choice);

            _enabled = new LabeledToggle("Профиль включён", true);
            _enabled.SetBounds(34, 208, 384, 28);
            _enabled.ValueChanged += delegate { EditorChanged(); };
            Controls.Add(_enabled);

            _applyCrosshair = new LabeledToggle("Авто: прицел", true);
            _applyCrosshair.SetBounds(34, 242, 384, 28);
            _applyCrosshair.ValueChanged += delegate { EditorChanged(); };
            Controls.Add(_applyCrosshair);

            _applyResolution = new LabeledToggle("Авто: разрешение", false);
            _applyResolution.SetBounds(34, 276, 384, 28);
            _applyResolution.ValueChanged += delegate { EditorChanged(); };
            Controls.Add(_applyResolution);

            _applyGraphics = new LabeledToggle("Авто: графика Windows", false);
            _applyGraphics.SetBounds(34, 310, 384, 28);
            _applyGraphics.ValueChanged += delegate { EditorChanged(); };
            Controls.Add(_applyGraphics);

            _new = new ActionButton("НОВЫЙ", ActionKind.Soft);
            _new.SetBounds(34, 352, 120, 36);
            _new.Click += delegate { NewProfile(); };
            Controls.Add(_new);

            _delete = new ActionButton("УДАЛИТЬ", ActionKind.Danger);
            _delete.SetBounds(162, 352, 120, 36);
            _delete.Click += delegate { DeleteProfile(); };
            Controls.Add(_delete);

            _apply = new ActionButton("ПРИМЕНИТЬ", ActionKind.Primary);
            _apply.SetBounds(290, 352, 128, 36);
            _apply.Click += delegate
            {
                if (SelectedProfile == null) return;
                if (ApplyRequested != null) ApplyRequested(this, EventArgs.Empty);
            };
            Controls.Add(_apply);

            _capture = new ActionButton("ЗАХВАТИТЬ ТЕКУЩИЕ НАСТРОЙКИ", ActionKind.Ghost);
            _capture.SetBounds(34, 396, 384, 36);
            _capture.Click += delegate
            {
                if (SelectedProfile == null) return;
                if (CaptureRequested != null) CaptureRequested(this, EventArgs.Empty);
            };
            Controls.Add(_capture);

            _status = new UiText("");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 444, 384, 72);
            Controls.Add(_status);

            _name = new TextBox();
            StyleBox(_name);
            _name.SetBounds(474, 160, 536, 28);
            _name.TextChanged += delegate { EditorChanged(); };
            Controls.Add(_name);

            _exe = new TextBox();
            StyleBox(_exe);
            _exe.SetBounds(474, 210, 470, 28);
            _exe.TextChanged += delegate { EditorChanged(); };
            Controls.Add(_exe);

            _browse = new ActionButton("...", ActionKind.Soft);
            _browse.SetBounds(954, 210, 56, 28);
            _browse.Click += delegate { BrowseExe(); };
            Controls.Add(_browse);

            _width = new TextBox();
            StyleBox(_width);
            _width.SetBounds(474, 282, 100, 28);
            _width.TextChanged += delegate { EditorChanged(); };
            Controls.Add(_width);

            _height = new TextBox();
            StyleBox(_height);
            _height.SetBounds(590, 282, 100, 28);
            _height.TextChanged += delegate { EditorChanged(); };
            Controls.Add(_height);

            _refresh = new TextBox();
            StyleBox(_refresh);
            _refresh.SetBounds(706, 282, 100, 28);
            _refresh.TextChanged += delegate { EditorChanged(); };
            Controls.Add(_refresh);

            _save = new ActionButton("СОХРАНИТЬ", ActionKind.Soft);
            _save.SetBounds(474, 396, 150, 36);
            _save.Click += delegate { CommitEditor(); SaveAndNotify("Профиль сохранён."); };
            Controls.Add(_save);

            if (_profiles.Count > 0)
            {
                _selectedId = _profiles[0].Id;
                _choice.SetOptions(Names(), 0);
                LoadEditor();
            }
        }

        public List<GameProfile> Profiles { get { return _profiles; } }

        public GameProfile SelectedProfile
        {
            get
            {
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, _selectedId, StringComparison.OrdinalIgnoreCase))
                        return _profiles[i];
                }
                return _profiles.Count > 0 ? _profiles[0] : null;
            }
        }

        public void SetStatus(string text, bool good)
        {
            _status.Set(text, Theme.Small, good ? Theme.TextSoft : Theme.Warning);
        }

        public void RefreshProfiles()
        {
            string keep = _selectedId;
            int index = 0;
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].Id, keep, StringComparison.OrdinalIgnoreCase)) index = i;
            }
            _loading = true;
            _choice.SetOptions(Names(), index);
            _loading = false;
            if (_profiles.Count > 0)
            {
                _selectedId = _profiles[Math.Max(0, Math.Min(_profiles.Count - 1, index))].Id;
                LoadEditor();
            }
        }

        public void RefreshSelected()
        {
            LoadEditor();
        }

        private void NewProfile()
        {
            GameProfile p = new GameProfile();
            p.Name = "Профиль " + (_profiles.Count + 1);
            p.Crosshair = new CrosshairSettings();
            p.CrosshairPresetId = "cross";
            _profiles.Add(p);
            _selectedId = p.Id;
            _loading = true;
            _choice.SetOptions(Names(), _profiles.Count - 1);
            _loading = false;
            LoadEditor();
            SaveAndNotify("Создан новый профиль. Укажите игру и сохраните.");
        }

        private void DeleteProfile()
        {
            GameProfile p = SelectedProfile;
            if (p == null) return;
            if (MessageBox.Show(FindForm(), "Удалить профиль «" + p.Name + "»?", "GameHelper",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _profiles.Remove(p);
            _selectedId = _profiles.Count > 0 ? _profiles[0].Id : "";
            _loading = true;
            _choice.SetOptions(Names(), 0);
            _loading = false;
            if (_profiles.Count > 0) LoadEditor();
            SaveAndNotify("Профиль удалён.");
        }

        private void BrowseExe()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите .exe игры";
                dialog.Filter = "Игры (*.exe)|*.exe|Все файлы (*.*)|*.*";
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                _exe.Text = dialog.FileName;
                if (string.IsNullOrEmpty(_name.Text) || _name.Text == "Мой профиль" || _name.Text.StartsWith("Профиль "))
                {
                    _name.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
                }
            }
        }

        private void EditorChanged()
        {
            if (_loading) return;
            GameProfile p = SelectedProfile;
            if (p == null) return;
            CommitEditor();
            SaveAndNotify("Изменения сохранены.");
        }

        private void CommitEditor()
        {
            GameProfile p = SelectedProfile;
            if (p == null) return;
            p.Name = _name.Text;
            p.ExePath = _exe.Text;
            p.Enabled = _enabled.On;
            p.ApplyCrosshair = _applyCrosshair.On;
            p.ApplyResolution = _applyResolution.On;
            p.ApplyGraphics = _applyGraphics.On;
            int n;
            p.Width = int.TryParse(_width.Text, out n) ? n : 0;
            p.Height = int.TryParse(_height.Text, out n) ? n : 0;
            p.Refresh = int.TryParse(_refresh.Text, out n) ? n : 0;
            p.Sanitize();
        }

        private void LoadEditor()
        {
            GameProfile p = SelectedProfile;
            if (p == null) return;
            _loading = true;
            _name.Text = p.Name;
            _exe.Text = p.ExePath;
            _enabled.SetOnSilent(p.Enabled);
            _applyCrosshair.SetOnSilent(p.ApplyCrosshair);
            _applyResolution.SetOnSilent(p.ApplyResolution);
            _applyGraphics.SetOnSilent(p.ApplyGraphics);
            _width.Text = p.Width > 0 ? p.Width.ToString() : "";
            _height.Text = p.Height > 0 ? p.Height.ToString() : "";
            _refresh.Text = p.Refresh > 0 ? p.Refresh.ToString() : "";
            _loading = false;
        }

        private void SaveAndNotify(string message)
        {
            GameProfileStore.Save(_profiles);
            SetStatus(message, true);
            if (ProfilesChanged != null) ProfilesChanged(this, EventArgs.Empty);
            Invalidate();
        }

        private string[] Names()
        {
            if (_profiles.Count == 0) return new string[] { "Нет профилей" };
            string[] names = new string[_profiles.Count];
            for (int i = 0; i < _profiles.Count; i++) names[i] = _profiles[i].Name;
            return names;
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _name.BackColor = Theme.SurfaceRaised;
            _name.ForeColor = Theme.Text;
            _exe.BackColor = Theme.SurfaceRaised;
            _exe.ForeColor = Theme.Text;
            _width.BackColor = Theme.SurfaceRaised;
            _width.ForeColor = Theme.Text;
            _height.BackColor = Theme.SurfaceRaised;
            _height.ForeColor = Theme.Text;
            _refresh.BackColor = Theme.SurfaceRaised;
            _refresh.ForeColor = Theme.Text;
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);

            DrawCard(g, new RectangleF(16, 100, 420, 432), "ПРОФИЛИ", "Игры и автопереключение", Theme.Accent);
            DrawCard(g, new RectangleF(456, 100, 572, 432), "НАСТРОЙКИ ПРОФИЛЯ", "", Theme.Accent);
            DrawCard(g, new RectangleF(16, 548, 1012, 100), "КАК ЭТО РАБОТАЕТ", "", Theme.Accent);

            Theme.DrawText(g, "Название", Theme.Tiny, Theme.MutedDim, 474, 142);
            Theme.DrawText(g, "Путь к .exe игры", Theme.Tiny, Theme.MutedDim, 474, 192);
            Theme.DrawText(g, "ШИРИНА", Theme.Tiny, Theme.MutedDim, 474, 264);
            Theme.DrawText(g, "ВЫСОТА", Theme.Tiny, Theme.MutedDim, 590, 264);
            Theme.DrawText(g, "ГЦ", Theme.Tiny, Theme.MutedDim, 706, 264);

            GameProfile p = SelectedProfile;
            string mode = p == null ? "нет профиля" : (p.ApplyResolution ? p.ResolutionText() : "разрешение не менять");
            Theme.DrawText(g, mode, Theme.Small, p != null && p.ApplyResolution ? Theme.Accent : Theme.Muted, 474, 330);

            if (p != null && p.ApplyGraphics)
            {
                Theme.DrawText(g, "Графика: " + (p.DisableFsOpt ? "без fullscreen-opt" : "fullscreen-opt") +
                    " · " + (p.HighGpu ? "GPU high" : "GPU auto") +
                    " · " + (p.GameMode ? "Game Mode" : "Game Mode off") +
                    " · " + (p.DisableDvr ? "DVR off" : "DVR on"),
                    Theme.Tiny, Theme.Muted, 474, 356);
            }
            else
            {
                Theme.DrawText(g, "Графика Windows берётся из страницы «Графика» при захвате.", Theme.Tiny, Theme.MutedDim, 474, 356);
            }

            Theme.DrawText(g, "Профиль применяется, когда игра становится активным окном.", Theme.Small, Theme.Muted, 34, 588);
            Theme.DrawText(g, "Автопереключение, возврат прицела и привязка к окну — на странице «Настройки».", Theme.Tiny, Theme.MutedDim, 34, 608);
            Theme.DrawText(g, "Разрешение меняется только при включённом «Авто: разрешение».", Theme.Tiny, Theme.MutedDim, 34, 626);
        }
    }
}