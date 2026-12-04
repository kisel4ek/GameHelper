using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Окно захвата клавиши: стеклянная карточка по центру приложения,
    /// всегда в границах экрана. Пользователь нажимает клавишу или кнопку
    /// мыши — она становится биндом. Esc отменяет.
    /// Опрос через GetAsyncKeyState (15 мс): ловятся и боковые кнопки мыши
    /// независимо от фокуса, а обычные клавиши — только когда окно активно.
    /// </summary>
    internal sealed class KeyCaptureDialog : Form
    {
        public int CapturedVk;

        private readonly Timer _poll = new Timer();
        private bool _armed;

        public string Title = "ЗАПИСЬ БИНДА";

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT p);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        public KeyCaptureDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true; // окно записи всегда поверх — его видно из любой игры в окне
            DoubleBuffered = true;
            Size = new Size(470, 168);
            BackColor = Theme.Surface;
            KeyPreview = true;

            _poll.Tick += OnPoll;

            Paint += delegate(object s, PaintEventArgs e) { Draw(e.Graphics); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // Держим окно целиком на экране: если родитель у самого края — подтягиваем.
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(Left, wa.Right - Width - 8));
            int y = Math.Max(wa.Top + 8, Math.Min(Top, wa.Bottom - Height - 8));
            Location = new Point(x, y);

            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Theme.CardRadius))
            {
                Region = new Region(path);
            }

            Activate();
            _poll.Start();

            Timer warmup = new Timer();
            warmup.Interval = 350; // не ловим клавиши, ещё зажатые с клика по строке
            warmup.Tick += delegate
            {
                _armed = true;
                warmup.Stop();
                warmup.Dispose();
            };
            warmup.Start();
        }

        protected override bool ShowWithoutActivation { get { return false; } }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        private int _pulseTick;

        private void OnPoll(object sender, EventArgs e)
        {
            if (Disposing || IsDisposed) return;
            if (!_armed) return;

            // Пульсирующая рамка — видно, что окно ждёт нажатие.
            if (++_pulseTick % 6 == 0) Invalidate();

            // Клавиатура пишется только когда окно в фокусе И курсор над ним:
            // открытая игра или браузер не забивают бинд своими клавишами.
            bool foreground = GetForegroundWindow() == Handle;
            POINT curChk = new POINT();
            GetCursorPos(out curChk);
            Rectangle self = new Rectangle(Location, Size);
            foreground = foreground && self.Contains(curChk.X, curChk.Y);

            if (foreground && (GetAsyncKeyState(0x1B) & 0x8000) != 0) // Esc — отмена
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            POINT cur = curChk;
            Rectangle bounds = self;

            for (int vk = 0x01; vk <= 0xFE; vk++)
            {
                if (IsSkipped(vk)) continue;
                if ((GetAsyncKeyState(vk) & 0x8000) == 0) continue;

                if (vk == 0x01 || vk == 0x02)
                {
                    // ЛКМ/ПКМ записываются только кликом по самому окну записи —
                    // иначе случайные клики по интерфейсу забивают бинд.
                    if (!bounds.Contains(cur.X, cur.Y)) continue;
                }
                else if (vk > 0x06 && !foreground)
                {
                    continue; // обычные клавиши — только в фокусе окна записи
                }
                // 0x04..0x06 (средняя, Mouse 4/5) — глобально: это явное намерение.

                CapturedVk = vk;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
        }

        /// <summary>Чистые модификаторы биндом не становятся; ЛКМ/ПКМ записываются по желанию.</summary>
        private static bool IsSkipped(int vk)
        {
            if (vk >= 0x10 && vk <= 0x14) return true;   // Shift, Ctrl, Alt, Caps, Win-клавиши управления
            if (vk >= 0x5B && vk <= 0x5C) return true;   // Win
            if (vk >= 0xA0 && vk <= 0xA5) return true;   // Shift/Ctrl/Alt слева и справа
            if (vk >= 0xE0 && vk <= 0xE8) return true;   // резервные
            return false;
        }

        private void Draw(Graphics g)
        {
            float pulse = 0.5f + 0.5f * (float)Math.Sin(Environment.TickCount / 450.0 * Math.PI * 2.0);
            RectangleF rr = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(rr, Theme.CardRadius))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(0, 0, Width, Height + 1f),
                    Theme.SurfaceRaised, Theme.Surface, 90f))
                {
                    g.FillPath(b, path);
                }
                using (Pen p = new Pen(Theme.Alpha(Theme.Accent, (int)(70f + 80f * pulse)), 1.4f)) g.DrawPath(p, path);
            }

            // Акцентная планка слева от заголовка.
            using (GraphicsPath bar = Theme.RoundRect(new RectangleF(24f, 21f, 3f, 14f), 1.5f))
            using (SolidBrush accent = new SolidBrush(Theme.Accent))
            {
                g.FillPath(accent, bar);
            }

            Theme.DrawText(g, Title, Theme.Tiny, Theme.Accent, 34f, 21f);
            Theme.DrawText(g, "Нажми клавишу или кнопку мыши", Theme.CardTitle, Theme.Text, 24f, 44f);

            Theme.DrawText(g, "Клавиши — окно в фокусе, курсор на нём", Theme.Small, Theme.Muted, 24f, 76f);
            Theme.DrawText(g, "ЛКМ и ПКМ — клик по этому окну", Theme.Small, Theme.Muted, 24f, 96f);
            Theme.DrawText(g, "Mouse 4/5 и средняя — где угодно", Theme.Small, Theme.Muted, 24f, 116f);
            Theme.DrawText(g, "Esc — отмена", Theme.Tiny, Theme.MutedDim, 24f, 140f);
        }

        /// <summary>Читаемое имя клавиши для отображения в списке.</summary>
        public static string KeyName(int vk)
        {
            if (vk <= 0) return "Выключено";
            switch (vk)
            {
                case 0x01: return "ЛКМ";
                case 0x02: return "ПКМ";
                case 0x04: return "Средняя мышь";
                case 0x05: return "Mouse 4";
                case 0x06: return "Mouse 5";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Пробел";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x5D: return "Menu";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6E: return "Num .";
                case 0x6F: return "Num /";
                case 0x90: return "Num Lock";
                case 0x91: return "Scroll Lock";
            }
            if (vk >= 0x30 && vk <= 0x39) return ((char)('0' + (vk - 0x30))).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)('A' + (vk - 0x41))).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return "Клавиша 0x" + vk.ToString("X2");
        }
    }
}
