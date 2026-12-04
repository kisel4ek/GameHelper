using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Скрытая админ-панель: видна только на HWID владельца.
    /// Показывает ключ и HWID, расход лимита, генератор новых ключей
    /// и список пользователей с блокировкой и выдачей доп. запросов.
    /// </summary>
    internal sealed class AdminPanel : BufferedControl
    {
        private sealed class Hit
        {
            public RectangleF Rect;
            public string Op = "";
            public string Key = "";
        }

        private static readonly Color Green = Color.FromArgb(88, 224, 138);
        private static readonly Color Dim = Color.FromArgb(120, 128, 142);
        private static readonly Color Red = Color.FromArgb(229, 72, 77);

        private readonly List<Hit> _hits = new List<Hit>();
        private AdminState _state;
        private bool _busy;
        private string _status = "";
        private Color _statusColor = Dim;
        private float _scroll;
        private float _maxScroll;
        private string _lastKey = "";
        private int _lastCount;
        private string _hoverOp = "";
        private string _hoverKey = "";

        public event EventHandler Closed;

        private const float RowHeight = 66f;

        public AdminPanel()
        {
            BackColor = Theme.Bg;
        }

        // ---------- данные ----------

        public void Open()
        {
            Reload();
        }

        public void Reload()
        {
            if (_busy) return;
            LoadStateAsync();
        }

        private async void LoadStateAsync()
        {
            _busy = true;
            Status("связь с сервером…", Dim);
            AdminState state = await AdminApi.StateAsync();
            _busy = false;
            if (state.Ok)
            {
                _state = state;
                Status("обновлено · " + state.Today + " · ключей " + state.UsersCount, Green);
            }
            else
            {
                Status(Explain(state.Error), Red);
            }
            Invalidate();
        }

        private void Status(string text, Color color)
        {
            _status = text == null ? "" : text;
            _statusColor = color;
            Invalidate();
        }

        private static string Explain(string error)
        {
            if (string.IsNullOrEmpty(error)) return "сервер не ответил";
            if (error.IndexOf("ADMIN_DENIED", StringComparison.OrdinalIgnoreCase) >= 0)
                return "сервер не знает этот админ-токен — на Cloudflare старая версия воркера";
            if (error.IndexOf("HTTP 404", StringComparison.OrdinalIgnoreCase) >= 0)
                return "на сервере старая версия воркера — нужна перепубликация";
            return error;
        }

        private void RunOp(string op, string key, string label)
        {
            RunOp(op, key, label, 0);
        }

        private async void RunOp(string op, string key, string label, int amount)
        {
            if (_busy) return;
            _busy = true;
            Status(label + "…", Dim);
            try
            {
                AdminUser user = await AdminApi.OpAsync(op, key, amount);
                if (user != null && _state != null) ApplyUser(user);
                Status(label + " — готово", Green);
            }
            catch (Exception ex)
            {
                Status(Explain(ex.Message), Red);
            }
            _busy = false;
            Invalidate();
        }

        private void ApplyUser(AdminUser updated)
        {
            if (_state == null) return;
            for (int i = 0; i < _state.Users.Count; i++)
            {
                if (!string.Equals(_state.Users[i].Key, updated.Key, StringComparison.OrdinalIgnoreCase)) continue;
                _state.Users[i] = updated;
                if (_state.Me != null && string.Equals(_state.Me.Key, updated.Key, StringComparison.OrdinalIgnoreCase))
                {
                    _state.Me = updated;
                }
                Recount();
                return;
            }
            _state.Users.Insert(0, updated);
            Recount();
        }

        /// <summary>Счётчики в шапке пересчитываем локально, чтобы не ждать сервер.</summary>
        private void Recount()
        {
            if (_state == null) return;
            int blocked = 0;
            int used = 0;
            for (int i = 0; i < _state.Users.Count; i++)
            {
                if (_state.Users[i].Blocked) blocked++;
                used += _state.Users[i].Used;
            }
            _state.BlockedCount = blocked;
            _state.RequestsToday = used;
            _state.UsersCount = _state.Users.Count;
        }

        private async void Generate(int count)
        {
            if (_busy) return;
            _busy = true;
            Status("генерирую ключи…", Dim);
            try
            {
                List<string> keys = await AdminApi.GenerateAsync(count);
                if (keys.Count > 0)
                {
                    _lastKey = keys[0];
                    _lastCount = keys.Count;
                    TryClipboard(keys[0]);
                    Status("создано " + keys.Count + " · первый ключ скопирован", Green);

                    // KV отдаёт запись с задержкой, поэтому список обновляем сразу,
                    // а точные данные подтягиваем следом.
                    if (_state != null)
                    {
                        for (int i = keys.Count - 1; i >= 0; i--)
                        {
                            AdminUser draft = new AdminUser();
                            draft.Key = keys[i];
                            draft.Limit = _state.DefaultLimit;
                            draft.Cap = _state.DefaultLimit;
                            _state.Users.Insert(0, draft);
                        }
                        _state.UsersCount = _state.Users.Count;
                    }
                }
                else
                {
                    Status("сервер не вернул ключи", Red);
                }
            }
            catch (Exception ex)
            {
                Status(Explain(ex.Message), Red);
            }
            _busy = false;
            Invalidate();
            await System.Threading.Tasks.Task.Delay(1200);
            Reload();
        }

        private static void TryClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); }
            catch { }
        }

        // ---------- геометрия ----------

        private RectangleF StatsRect(int index)
        {
            float gap = 10f;
            float width = (Width - 32f - gap * 3f) / 4f;
            return new RectangleF(16f + index * (width + gap), 50f, width, 78f);
        }

        private float LeftWidth
        {
            get { return Math.Min(500f, (Width - 44f) / 2f); }
        }

        private RectangleF MyCard { get { return new RectangleF(16f, 142f, LeftWidth, 206f); } }
        private RectangleF GenCard { get { return new RectangleF(16f, 360f, LeftWidth, 148f); } }
        private RectangleF LimitCard { get { return new RectangleF(16f, 520f, LeftWidth, Height - 546f); } }

        private RectangleF UsersCard
        {
            get
            {
                float x = 16f + LeftWidth + 12f;
                return new RectangleF(x, 142f, Width - x - 16f, Height - 158f);
            }
        }

        private RectangleF UsersView
        {
            get
            {
                RectangleF card = UsersCard;
                return new RectangleF(card.X + 12f, card.Y + 50f, card.Width - 24f, card.Height - 62f);
            }
        }

        private RectangleF BackRect { get { return new RectangleF(Width - 146f, 8f, 130f, 30f); } }

        // ---------- отрисовка ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0, 0, Width, Height), Theme.Bg, Theme.BgDeep, 90f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            _hits.Clear();

            // Стеклянная шапка: заголовок и подзаголовок в карточке с акцентом.
            RectangleF head = new RectangleF(10f, 6f, Width - 20f, 40f);
            using (GraphicsPath hp = Theme.RoundRect(head, 14f))
            {
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.SurfaceRaised, 190))) g.FillPath(b, hp);
                using (Pen p = new Pen(Theme.Alpha(Theme.BorderSoft, 140), 1f)) g.DrawPath(p, hp);
            }
            using (GraphicsPath bar = Theme.RoundRect(new RectangleF(22f, 14f, 3f, 12f), 1.5f))
            using (SolidBrush accent = new SolidBrush(Theme.Accent))
            {
                g.FillPath(accent, bar);
            }
            Theme.DrawText(g, "ADMIN // GAMEHELPER", Theme.MonoSmall, Theme.Accent, 34f, 12f);
            Theme.DrawText(g, "Панель владельца — ключи, лимиты и блокировки", Theme.Small, Theme.Muted, 34f, 28f);

            DrawChip(g, BackRect, "← ВЕРНУТЬСЯ", "close", "");

            DrawStats(g);
            DrawMyCard(g);
            DrawGenCard(g);
            DrawLimitCard(g);
            DrawUsers(g);

            if (!string.IsNullOrEmpty(_status))
            {
                Theme.DrawText(g, _status, Theme.MonoSmall, _statusColor, 16f, Height - 22f);
            }
        }

        private void DrawStats(Graphics g)
        {
            string[] labels = { "ПОЛЬЗОВАТЕЛЕЙ", "ЗАПРОСОВ СЕГОДНЯ", "ЗАБЛОКИРОВАНО", "ЛИМИТ НА КЛЮЧ" };
            string[] values =
            {
                _state == null ? "—" : _state.UsersCount.ToString(),
                _state == null ? "—" : _state.RequestsToday.ToString(),
                _state == null ? "—" : _state.BlockedCount.ToString(),
                _state == null ? "20 / сут" : _state.DefaultLimit + " / сут"
            };
            Color[] colors = { Theme.Text, Theme.AccentBright, Theme.Warning, Theme.Text };

            for (int i = 0; i < 4; i++)
            {
                RectangleF card = StatsRect(i);
                Theme.DrawCardSurface(g, card, Theme.CardRadius, 1f);
                Theme.DrawText(g, labels[i], Theme.MonoSmall, Theme.Muted, card.X + 14f, card.Y + 12f);
                Theme.DrawText(g, values[i], Theme.Heading, colors[i], card.X + 14f, card.Y + 30f);
                string note = i == 3 ? "сброс в 00:00 UTC" : (i == 0 ? "всего в базе" : (i == 2 ? "не могут писать" : "за сегодня"));
                Theme.DrawText(g, note, Theme.Tiny, Theme.MutedDim, card.X + 14f, card.Y + 58f);
            }
        }

        private void DrawMyCard(Graphics g)
        {
            RectangleF card = MyCard;
            Theme.DrawCardSurface(g, card, Theme.CardRadius, 1f);

            Theme.DrawText(g, "МОЙ ДОСТУП", Theme.CardLabel, Theme.Text, card.X + 16f, card.Y + 12f);
            AdminUser me = _state == null ? null : _state.Me;

            bool admin = me != null && me.IsAdmin;
            RectangleF badge = new RectangleF(card.Right - 132f, card.Y + 10f, 116f, 22f);
            Theme.DrawPill(g, badge, admin ? Theme.Alpha(Green, 34) : Theme.Alpha(Theme.Accent, 28),
                admin ? Theme.Alpha(Green, 110) : Theme.Alpha(Theme.Accent, 90),
                admin ? "∞ БЕЗЛИМИТ" : "ОБЫЧНЫЙ", Theme.MonoSmall, admin ? Green : Theme.AccentBright);

            Theme.DrawText(g, "HWID", Theme.MonoSmall, Theme.Muted, card.X + 16f, card.Y + 42f);
            Theme.DrawText(g, Hwid.Value, Theme.MonoBold, Theme.Text, card.X + 66f, card.Y + 42f);

            Theme.DrawText(g, "КЛЮЧ", Theme.MonoSmall, Theme.Muted, card.X + 16f, card.Y + 64f);
            string key = License.Key.Length == 0 ? "не активирован" : License.Key;
            Theme.DrawText(g, key, Theme.MonoBold, License.Key.Length == 0 ? Theme.Muted : Theme.AccentBright,
                card.X + 66f, card.Y + 64f);

            RectangleF copyKey = new RectangleF(card.Right - 156f, card.Y + 58f, 140f, 26f);
            DrawChip(g, copyKey, "КОПИРОВАТЬ", "copykey", "");

            Theme.DrawText(g, "ИСПОЛЬЗОВАНО СЕГОДНЯ", Theme.MonoSmall, Theme.Muted, card.X + 16f, card.Y + 92f);
            string used = me == null ? "—" : me.UsedText;
            Theme.DrawText(g, used, Theme.MonoBold, Theme.Text, card.X + 186f, card.Y + 92f);

            if (!admin)
            {
                RectangleF track = new RectangleF(card.X + 16f, card.Y + 114f, card.Width - 32f, 5f);
                using (GraphicsPath path = Theme.RoundRect(track, 2.5f))
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Text, 16)))
                {
                    g.FillPath(b, path);
                }
                float load = me == null ? 0f : me.Load;
                if (load > 0.001f)
                {
                    RectangleF fill = new RectangleF(track.X, track.Y, track.Width * load, track.Height);
                    if (fill.Width > 3f)
                    {
                        using (GraphicsPath path = Theme.RoundRect(fill, 2.5f))
                        using (SolidBrush b = new SolidBrush(load >= 0.9f ? Theme.Danger : Theme.Accent))
                        {
                            g.FillPath(b, path);
                        }
                    }
                }
            }
            else
            {
                RectangleF line = new RectangleF(card.X + 16f, card.Y + 114f, card.Width - 32f, 1f);
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Green, 60)))
                {
                    g.FillRectangle(b, line);
                }
            }

            string hint = admin
                ? "лимитов нет · ключ привязан к этому ПК"
                : (me == null ? "ключ не найден в базе сервера" : "обновится в 00:00 UTC · доп. запросы выдаёт панель");
            Theme.DrawText(g, hint, Theme.Tiny, Theme.MutedDim, card.X + 16f, card.Y + 126f);

            RectangleF refresh = new RectangleF(card.Right - 156f, card.Y + card.Height - 44f, 140f, 28f);
            DrawChip(g, refresh, _busy ? "…" : "ПЕРЕПРОВЕРИТЬ", "reload", "");

            Theme.DrawText(g, "ключ виден только здесь и только вам", Theme.Tiny, Theme.MutedDim,
                card.X + 16f, card.Y + card.Height - 34f);
        }

        private void DrawGenCard(Graphics g)
        {
            RectangleF card = GenCard;
            Theme.DrawCardSurface(g, card, Theme.CardRadius, 1f);

            Theme.DrawText(g, "ГЕНЕРАТОР КЛЮЧЕЙ", Theme.CardLabel, Theme.Text, card.X + 16f, card.Y + 12f);
            Theme.DrawText(g, "ключ сразу попадает в Cloudflare KV и работает", Theme.Tiny, Theme.MutedDim,
                card.X + 16f, card.Y + 30f);

            RectangleF one = new RectangleF(card.X + 16f, card.Y + 54f, 120f, 30f);
            RectangleF five = new RectangleF(card.X + 146f, card.Y + 54f, 120f, 30f);
            DrawButtonAccent(g, one, "1 КЛЮЧ", "gen1");
            DrawButtonAccent(g, five, "5 КЛЮЧЕЙ", "gen5");

            if (!string.IsNullOrEmpty(_lastKey))
            {
                RectangleF field = new RectangleF(card.X + 16f, card.Y + 98f, card.Width - 32f, 34f);
                using (GraphicsPath path = Theme.RoundRect(field, Theme.RadiusSmall))
                {
                    using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Text, 10))) g.FillPath(b, path);
                    using (Pen pen = new Pen(Theme.Alpha(Theme.Accent, 80), 1f)) g.DrawPath(pen, path);
                }
                Theme.DrawText(g, _lastKey, Theme.MonoBold, Theme.AccentBright, field.X + 12f, field.Y + 10f);
                Theme.DrawText(g, _lastCount > 1 ? "+" + (_lastCount - 1) + " ещё" : "скопирован",
                    Theme.Tiny, Theme.MutedDim, field.Right - 78f, field.Y + 12f);
                _hits.Add(new Hit { Rect = field, Op = "copykey" });
            }
            else
            {
                Theme.DrawText(g, "новый ключ: GH-XXXX-XXXX-XXXX", Theme.MonoSmall, Theme.MutedDim,
                    card.X + 16f, card.Y + 104f);
            }
        }

        private void DrawLimitCard(Graphics g)
        {
            RectangleF card = LimitCard;
            if (card.Height < 60f) return;
            Theme.DrawCardSurface(g, card, Theme.CardRadius, 1f);

            Theme.DrawText(g, "ЛИМИТЫ", Theme.CardLabel, Theme.Text, card.X + 16f, card.Y + 12f);
            float y = card.Y + 36f;
            string perKey = _state == null ? "20" : _state.DefaultLimit.ToString();
            string perIp = _state == null ? "60" : _state.IpLimit.ToString();
            Theme.DrawText(g, "• " + perKey + " запросов в сутки на один ключ", Theme.Small, Theme.TextSoft, card.X + 16f, y);
            Theme.DrawText(g, "• " + perIp + " запросов в сутки с одного IP", Theme.Small, Theme.TextSoft, card.X + 16f, y + 20f);
            Theme.DrawText(g, "• владелец (этот HWID) — без лимита", Theme.Small, Green, card.X + 16f, y + 40f);
        }

        private void DrawUsers(Graphics g)
        {
            RectangleF card = UsersCard;
            Theme.DrawCardSurface(g, card, Theme.CardRadius, 1f);

            Theme.DrawText(g, "ПОЛЬЗОВАТЕЛИ", Theme.CardLabel, Theme.Text, card.X + 16f, card.Y + 12f);
            int count = _state == null ? 0 : _state.Users.Count;
            Theme.DrawText(g, count + " ключей · блокировка и доп. запросы", Theme.Tiny, Theme.MutedDim,
                card.X + 16f, card.Y + 30f);

            RectangleF refresh = new RectangleF(card.Right - 106f, card.Y + 12f, 90f, 24f);
            DrawChip(g, refresh, _busy ? "…" : "ОБНОВИТЬ", "reload", "");

            RectangleF view = UsersView;
            if (view.Height < 40f) return;

            if (count == 0)
            {
                Theme.DrawTextCentered(g, _busy ? "загружаю…" : "пока никого нет — сгенерируйте первый ключ",
                    Theme.Small, Theme.MutedDim, view);
                return;
            }

            g.SetClip(view);
            _maxScroll = Math.Max(0f, count * RowHeight - view.Height);
            if (_scroll > _maxScroll) _scroll = _maxScroll;

            for (int i = 0; i < count; i++)
            {
                float top = view.Y + i * RowHeight - _scroll;
                if (top > view.Bottom || top + RowHeight < view.Y) continue;
                DrawUserRow(g, _state.Users[i], new RectangleF(view.X, top, view.Width, RowHeight - 6f));
            }

            g.ResetClip();

            if (_maxScroll > 0.5f)
            {
                float ratio = view.Height / (count * RowHeight);
                float barHeight = Math.Max(28f, view.Height * ratio);
                float barY = view.Y + (view.Height - barHeight) * (_maxScroll <= 0f ? 0f : _scroll / _maxScroll);
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(view.Right - 4f, barY, 3f, barHeight), 1.5f))
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.Text, 40)))
                {
                    g.FillPath(b, path);
                }
            }
        }

        private void DrawUserRow(Graphics g, AdminUser user, RectangleF row)
        {
            using (GraphicsPath path = Theme.RoundRect(row, Theme.RadiusSmall))
            {
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Color.White, 7))) g.FillPath(b, path);
                if (user.Blocked)
                {
                    using (Pen pen = new Pen(Theme.Alpha(Theme.Danger, 110), 1f)) g.DrawPath(pen, path);
                }
            }

            bool mine = _state != null && _state.Me != null &&
                        string.Equals(_state.Me.Key, user.Key, StringComparison.OrdinalIgnoreCase);

            Theme.DrawText(g, user.Key, Theme.MonoBold, user.Blocked ? Theme.Muted : Theme.Text, row.X + 12f, row.Y + 8f);
            if (mine)
            {
                float shift = g.MeasureString(user.Key, Theme.MonoBold).Width + 8f;
                Theme.DrawText(g, "ВЫ", Theme.MonoSmall, Theme.Accent, row.X + 12f + shift, row.Y + 8f);
            }

            string usage = user.UsedText;
            float usageWidth = g.MeasureString(usage, Theme.MonoSmall).Width;
            Theme.DrawText(g, usage, Theme.MonoSmall,
                user.IsAdmin ? Green : (user.Load >= 0.9f ? Theme.Danger : Theme.TextSoft),
                row.Right - 12f - usageWidth, row.Y + 8f);

            string machine = string.IsNullOrEmpty(user.Hwid) ? "не активирован" : user.Hwid;
            Theme.DrawText(g, machine, Theme.MonoSmall, Theme.MutedDim, row.X + 12f, row.Y + 28f);

            if (user.Blocked)
            {
                Theme.DrawText(g, "ЗАБЛОКИРОВАН", Theme.MonoSmall, Theme.Danger, row.X + 12f, row.Y + 45f);
            }

            RectangleF bonus = new RectangleF(row.Right - 182f, row.Y + 40f, 44f, 20f);
            RectangleF block = new RectangleF(row.Right - 132f, row.Y + 40f, 72f, 20f);
            RectangleF reset = new RectangleF(row.Right - 54f, row.Y + 40f, 50f, 20f);

            DrawTiny(g, bonus, "+5", "bonus", user.Key, Theme.Accent);
            if (mine)
            {
                Theme.DrawPill(g, block, Theme.Alpha(Green, 18), Theme.Alpha(Green, 60), "ЭТО ВЫ", Theme.MonoSmall,
                    Theme.Alpha(Green, 170));
            }
            else
            {
                DrawTiny(g, block, user.Blocked ? "РАЗБЛОК" : "БЛОК", user.Blocked ? "unblock" : "block", user.Key,
                    user.Blocked ? Green : Theme.Danger);
            }
            DrawTiny(g, reset, "СБРОС", "reset", user.Key, Theme.Muted);
        }

        private void DrawTiny(Graphics g, RectangleF rect, string label, string op, string key, Color color)
        {
            bool hot = string.Equals(_hoverOp, op, StringComparison.Ordinal) &&
                       string.Equals(_hoverKey, key, StringComparison.OrdinalIgnoreCase);
            Color fill = hot ? Theme.Alpha(color, 60) : Theme.Alpha(color, 24);
            Theme.DrawPill(g, rect, fill, Theme.Alpha(color, hot ? 160 : 80), label, Theme.MonoSmall, color);
            _hits.Add(new Hit { Rect = rect, Op = op, Key = key });
        }

        private void DrawChip(Graphics g, RectangleF rect, string label, string op, string key)
        {
            bool hot = string.Equals(_hoverOp, op, StringComparison.Ordinal) &&
                       (string.IsNullOrEmpty(key) || string.Equals(_hoverKey, key, StringComparison.OrdinalIgnoreCase));
            Color fill = hot ? Theme.Alpha(Color.White, 18) : Theme.Alpha(Color.White, 8);
            Theme.DrawPill(g, rect, fill, Theme.Alpha(Color.White, hot ? 52 : 26), label, Theme.MonoSmall,
                hot ? Theme.Text : Theme.TextSoft);
            _hits.Add(new Hit { Rect = rect, Op = op, Key = key });
        }

        private void DrawButtonAccent(Graphics g, RectangleF rect, string label, string op)
        {
            bool hot = string.Equals(_hoverOp, op, StringComparison.Ordinal);
            Theme.FillAccent(g, rect, 10f, hot ? 0.9f : 0.5f);
            Theme.DrawTextCentered(g, label, Theme.Button, Color.White, rect);
            _hits.Add(new Hit { Rect = rect, Op = op });
        }

        // ---------- мышь ----------

        private Hit FindHit(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(p)) return _hits[i];
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit hit = FindHit(e.Location);
            string op = hit == null ? "" : hit.Op;
            string key = hit == null ? "" : hit.Key;
            if (op == _hoverOp && key == _hoverKey) return;
            _hoverOp = op;
            _hoverKey = key;
            Cursor = hit == null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverOp = "";
            _hoverKey = "";
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Hit hit = FindHit(e.Location);
            if (hit == null) return;

            if (hit.Op == "close")
            {
                if (Closed != null) Closed(this, EventArgs.Empty);
                return;
            }
            if (hit.Op == "reload")
            {
                Reload();
                return;
            }
            if (hit.Op == "gen1")
            {
                Generate(1);
                return;
            }
            if (hit.Op == "gen5")
            {
                Generate(5);
                return;
            }
            if (hit.Op == "copykey")
            {
                string text = string.IsNullOrEmpty(_lastKey) ? License.Key : _lastKey;
                TryClipboard(text);
                Status("ключ скопирован", Green);
                return;
            }
            if (string.IsNullOrEmpty(hit.Key)) return;

            if (hit.Op == "block") RunOp("block", hit.Key, "блокировка");
            else if (hit.Op == "unblock") RunOp("unblock", hit.Key, "разблокировка");
            else if (hit.Op == "bonus") RunOp("bonus", hit.Key, "+5 запросов", 5);
            else if (hit.Op == "reset") RunOp("reset", hit.Key, "сброс счётчика");
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0f) return;
            _scroll -= e.Delta / 120f * RowHeight * 0.6f;
            if (_scroll < 0f) _scroll = 0f;
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            Invalidate();
        }
    }
}