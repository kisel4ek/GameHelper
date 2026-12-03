using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class HudPage : GamePage
    {
        private readonly AppPreferences _prefs;
        private readonly LabeledToggle _show;
        private readonly LabeledToggle _fps;
        private readonly LabeledToggle _ping;
        private readonly LabeledToggle _cpu;
        private readonly LabeledToggle _ram;
        private readonly LabeledToggle _graph;
        private readonly LabeledToggle _autoPing;
        private readonly ChoiceRow _position;
        private readonly LabeledSlider _scale;
        private readonly LabeledSlider _opacity;
        private readonly TextBox _host;
        private readonly ActionButton _toggle;
        private readonly ActionButton _refresh;
        private readonly UiText _status;
        private bool _syncing;

        public event EventHandler Changed;
        public event EventHandler VisibilityChanged;
        public event EventHandler RefreshRequested;

        public HudPage(AppPreferences prefs)
            : base("Худ", "Логотип, частота, CPU/RAM и пинг в углу экрана")
        {
            _prefs = prefs;

            _show = new LabeledToggle("Показывать HUD на экране", prefs.HudEnabled);
            _show.SetBounds(34, 86, 476, 28);
            _show.ValueChanged += delegate
            {
                if (_syncing) return;
                _prefs.HudEnabled = _show.On;
                EventHandler h = VisibilityChanged;
                if (h != null) h(this, EventArgs.Empty);
                SetStatus(_show.On ? "HUD включён. Перетаскивание не требуется — позиция выбирается здесь." : "HUD скрыт.", _show.On);
                RaiseChanged();
            };
            Controls.Add(_show);

            _position = new ChoiceRow("Позиция", new string[] { "Слева сверху", "Справа сверху", "Слева снизу", "Справа снизу" }, PositionIndex(prefs.HudPosition));
            _position.SetBounds(34, 124, 476, 34);
            _position.ValueChanged += delegate
            {
                _prefs.HudPosition = PositionKey(_position.SelectedIndex);
                SetStatus("Позиция HUD: " + PositionName(_position.SelectedIndex), true);
                RaiseChanged();
            };
            Controls.Add(_position);

            _scale = new LabeledSlider("Масштаб", "%", 70, 150, prefs.HudScale);
            _scale.Step = 5;
            _scale.SetBounds(34, 164, 476, 34);
            _scale.ValueChanged += delegate { _prefs.HudScale = _scale.Value; RaiseChanged(); };
            Controls.Add(_scale);

            _opacity = new LabeledSlider("Прозрачность", "%", 30, 100, prefs.HudOpacity);
            _opacity.Step = 5;
            _opacity.SetBounds(34, 202, 476, 34);
            _opacity.ValueChanged += delegate { _prefs.HudOpacity = _opacity.Value; RaiseChanged(); };
            Controls.Add(_opacity);

            _fps = new LabeledToggle("Показывать FPS (кадры экрана)", prefs.HudShowFps);
            _fps.SetBounds(34, 242, 476, 28);
            _fps.ValueChanged += delegate { _prefs.HudShowFps = _fps.On; RaiseChanged(); };
            Controls.Add(_fps);

            _ping = new LabeledToggle("Показывать пинг", prefs.HudShowPing);
            _ping.SetBounds(34, 276, 476, 28);
            _ping.ValueChanged += delegate { _prefs.HudShowPing = _ping.On; RaiseChanged(); };
            Controls.Add(_ping);

            _cpu = new LabeledToggle("Показывать загрузку CPU", prefs.HudShowCpu);
            _cpu.SetBounds(34, 310, 476, 28);
            _cpu.ValueChanged += delegate { _prefs.HudShowCpu = _cpu.On; RaiseChanged(); };
            Controls.Add(_cpu);

            _ram = new LabeledToggle("Показывать занятую RAM", prefs.HudShowRam);
            _ram.SetBounds(34, 344, 476, 28);
            _ram.ValueChanged += delegate { _prefs.HudShowRam = _ram.On; RaiseChanged(); };
            Controls.Add(_ram);

            _graph = new LabeledToggle("График пинга за 30 секунд", prefs.HudShowGraph);
            _graph.SetBounds(34, 378, 476, 28);
            _graph.ValueChanged += delegate { _prefs.HudShowGraph = _graph.On; RaiseChanged(); };
            Controls.Add(_graph);

            _autoPing = new LabeledToggle("Сервер игры определять автоматически", prefs.HudPingAuto);
            _autoPing.SetBounds(574, 470, 432, 28);
            _autoPing.ValueChanged += delegate
            {
                _prefs.HudPingAuto = _autoPing.On;
                _host.ReadOnly = _autoPing.On;
                _host.BackColor = _autoPing.On ? Theme.ControlBg : Theme.SurfaceRaised;
                SetStatus(_autoPing.On
                    ? "Сервер игры определяется сам: берём TCP-подключения активного окна."
                    : "Пинг идёт до адреса, указанного слева.", true);
                RaiseChanged();
            };
            Controls.Add(_autoPing);

            _host = new TextBox();
            StyleBox(_host);
            _host.SetBounds(34, 430, 476, 28);
            _host.Text = _prefs.HudPingHost;
            _host.ReadOnly = prefs.HudPingAuto;
            if (prefs.HudPingAuto) _host.BackColor = Theme.ControlBg;
            _host.TextChanged += delegate
            {
                _prefs.HudPingHost = _host.Text;
                RaiseChanged();
            };
            Controls.Add(_host);

            _toggle = new ActionButton(prefs.HudEnabled ? "Скрыть HUD" : "Показать HUD", ActionKind.Primary);
            _toggle.SetBounds(34, 488, 230, 38);
            _toggle.Click += delegate
            {
                _show.On = !_show.On;
                _toggle.Caption = _show.On ? "Скрыть HUD" : "Показать HUD";
                _toggle.Invalidate();
            };
            Controls.Add(_toggle);

            _refresh = new ActionButton("Обновить данные", ActionKind.Soft);
            _refresh.SetBounds(280, 488, 230, 38);
            _refresh.Click += delegate
            {
                EventHandler h = RefreshRequested;
                if (h != null) h(this, EventArgs.Empty);
                SetStatus("HUD обновлён. Пинг опрашивается каждые 2 секунды.", true);
            };
            Controls.Add(_refresh);

            _status = new UiText("HUD — отдельное окно поверх игры. Оно не перехватывает мышь.");
            _status.TextFont = Theme.Small;
            _status.TextColor = Theme.Muted;
            _status.SetBounds(34, 540, 476, 40);
            Controls.Add(_status);
        }

        public void SetVisibleState(bool visible)
        {
            _syncing = true;
            _show.SetOnSilent(visible);
            _syncing = false;
            _toggle.Caption = visible ? "Скрыть HUD" : "Показать HUD";
            _toggle.Invalidate();
        }

        public void SetStatus(string text, bool accent)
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

        private static int PositionIndex(string key)
        {
            if (key == "top-right") return 1;
            if (key == "bottom-left") return 2;
            if (key == "bottom-right") return 3;
            return 0;
        }

        private static string PositionName(int index)
        {
            if (index == 1) return "справа сверху";
            if (index == 2) return "слева снизу";
            if (index == 3) return "справа снизу";
            return "слева сверху";
        }

        private static string PositionKey(int index)
        {
            if (index == 1) return "top-right";
            if (index == 2) return "bottom-left";
            if (index == 3) return "bottom-right";
            return "top-left";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0f, 0f, Width, Height), Theme.Bg, Theme.BgDeep, 35f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            RectangleF left = new RectangleF(16f, 8f, 520f, 650f);
            RectangleF right = new RectangleF(552f, 8f, 476f, 650f);
            DrawCard(g, left, "ХУД", "Оверлей в углу экрана", Theme.Accent);
            DrawCard(g, right, "ПРЕДПРОСМОТР", "Как это выглядит", Theme.Accent);

            Theme.DrawText(g, _prefs.HudPingAuto ? "РЕЗЕРВНЫЙ СЕРВЕР · АВТО ВКЛЮЧЕНО" : "СЕРВЕР ДЛЯ ПИНГА", Theme.Tiny, Theme.MutedDim, 34f, 414f);
            Theme.DrawText(g, _prefs.HudPingAuto
                ? "Нужен, только если сервер игры не найден сам."
                : "IP или домен. По умолчанию 1.1.1.1", Theme.Tiny, Theme.MutedDim, 34f, 462f);

            RectangleF note = new RectangleF(34f, 574f, 476f, 80f);
            using (GraphicsPath p = Theme.RoundRect(note, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Warning, 15))) g.FillPath(b, p);
            Theme.DrawText(g, "ПРО FPS", Theme.Tiny, Theme.Warning, note.X + 12f, note.Y + 8f);
            Theme.DrawText(g, "FPS — сколько раз в секунду реально меняется", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 24f);
            Theme.DrawText(g, "картинка в центре активного окна (до 200 Гц).", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 38f);
            Theme.DrawText(g, "Внутренний счётчик движка требует хука — его нет.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 52f);
            Theme.DrawText(g, "Пинг — настоящий, до сервера игры.", Theme.Tiny, Theme.Muted, note.X + 12f, note.Y + 66f);

            DrawHudPreview(g, new RectangleF(574f, 88f, 432f, 132f));

            Theme.DrawText(g, "ПИНГ", Theme.Tiny, Theme.MutedDim, 574f, 248f);
            Theme.DrawText(g, "Сервер игры находится по TCP-таблицам Windows.", Theme.Small, Theme.Muted, 574f, 268f);
            Theme.DrawText(g, "ICMP, а если закрыт — TCP-рукопожатие.", Theme.Small, Theme.Muted, 574f, 284f);
            Theme.DrawText(g, "ПОЛОЖЕНИЕ", Theme.Tiny, Theme.MutedDim, 574f, 314f);
            Theme.DrawText(g, "HUD поверх окон и не мешает кликам.", Theme.Small, Theme.Muted, 574f, 334f);
            Theme.DrawText(g, "Угол и масштаб выбираются слева.", Theme.Small, Theme.Muted, 574f, 350f);
            Theme.DrawText(g, "БЕЗ ХУКОВ", Theme.Tiny, Theme.Accent, 574f, 380f);
            Theme.DrawText(g, "Внутрь игры не лезем: за это бан.", Theme.Small, Theme.TextSoft, 574f, 400f);
            Theme.DrawText(g, "FPS считаем по кадрам экрана, пинг —", Theme.Small, Theme.TextSoft, 574f, 416f);
            Theme.DrawText(g, "до настоящего сервера игры.", Theme.Small, Theme.TextSoft, 574f, 432f);
            Theme.DrawText(g, "CPU и RAM — системные датчики Windows.", Theme.Small, Theme.TextSoft, 574f, 448f);
        }

        private void DrawHudPreview(Graphics g, RectangleF r)
        {
            using (GraphicsPath p = Theme.RoundRect(r, Theme.CardRadius))
            {
                using (SolidBrush b = new SolidBrush(Theme.BgDeep)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Alpha(Theme.Accent, 55), 1f)) g.DrawPath(pen, p);
            }

            RectangleF logo = new RectangleF(r.X + 14f, r.Y + 18f, 52f, 52f);
            using (GraphicsPath p = Theme.RoundRect(logo, Theme.ControlRadius))
            using (SolidBrush b = new SolidBrush(Theme.AccentDark)) g.FillPath(b, p);
            using (Pen p = new Pen(Theme.AccentBright, 2f))
            {
                float cx = logo.X + 26f;
                float cy = logo.Y + 26f;
                g.DrawLine(p, cx - 14f, cy, cx - 5f, cy);
                g.DrawLine(p, cx + 5f, cy, cx + 14f, cy);
                g.DrawLine(p, cx, cy - 14f, cx, cy - 5f);
                g.DrawLine(p, cx, cy + 5f, cx, cy + 14f);
            }
            Theme.DrawText(g, "GAMEHELPER", Theme.SmallBold, Theme.Accent, r.X + 78f, r.Y + 22f);
            Theme.DrawText(g, "HUD  ·  " + Theme.CurrentName.ToUpperInvariant(), Theme.Tiny, Theme.Muted, r.X + 78f, r.Y + 41f);

            DisplayMode m = DisplayManager.GetCurrent();
            Theme.DrawText(g, "FPS", Theme.Tiny, Theme.Muted, r.X + 250f, r.Y + 26f);
            using (Font f = new Font("Segoe UI Semibold", 20f, FontStyle.Bold, GraphicsUnit.Point))
            {
                Theme.DrawText(g, m.Refresh.ToString(), f, Theme.Text, r.X + 250f, r.Y + 42f);
            }
            Theme.DrawText(g, "PING", Theme.Tiny, Theme.Muted, r.X + 340f, r.Y + 26f);
            using (Font f = new Font("Segoe UI Semibold", 15f, FontStyle.Bold, GraphicsUnit.Point))
            {
                Theme.DrawText(g, "— ms", f, Theme.Accent, r.X + 340f, r.Y + 47f);
            }
            Theme.DrawText(g, "PING — · сервер игры · CPU —%   RAM —%", Theme.Tiny, Theme.MutedDim, r.X + 78f, r.Y + 100f);
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            _host.BackColor = _prefs.HudPingAuto ? Theme.ControlBg : Theme.SurfaceRaised;
            _host.ForeColor = Theme.Text;
            Invalidate(true);
        }
    }
}
