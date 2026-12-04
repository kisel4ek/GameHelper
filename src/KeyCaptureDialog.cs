using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Модальное окно захвата клавиши: пользователь нажимает любую клавишу
    /// или кнопку мыши — она становится биндом. Esc отменяет.
    /// Опрос идёт через GetAsyncKeyState (15 мс), поэтому ловятся и клавиши,
    /// и боковые кнопки мыши независимо от фокуса.
    /// </summary>
    internal sealed class KeyCaptureDialog : Form
    {
        public int CapturedVk;

        private readonly Timer _poll = new Timer();
        private bool _armed;

        public string Title = "НОВЫЙ БИНД";

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        public KeyCaptureDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Size = new Size(430, 116);
            BackColor = Theme.Surface;
            KeyPreview = true;

            _poll.Interval = 15;
            _poll.Tick += OnPoll;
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

            Paint += delegate(object s, PaintEventArgs e) { Draw(e.Graphics); };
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

        private void OnPoll(object sender, EventArgs e)
        {
            if (Disposing || IsDisposed) return;
            if (!_armed) return;

            if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) // Esc — отмена
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            for (int vk = 0x04; vk <= 0xFE; vk++)
            {
                if (IsSkipped(vk)) continue;
                if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    CapturedVk = vk;
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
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
            RectangleF rr = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(rr, Theme.CardRadius))
            {
                using (SolidBrush b = new SolidBrush(Theme.SurfaceRaised)) g.FillPath(b, path);
                using (Pen p = new Pen(Theme.Alpha(Theme.Accent, 120), 1f)) g.DrawPath(p, path);
            }
            Theme.DrawText(g, Title, Theme.Tiny, Theme.Accent, 24f, 20f);
            Theme.DrawText(g, "Нажмите клавишу или кнопку мыши", Theme.CardTitle, Theme.Text, 24f, 40f);
            Theme.DrawText(g, "Кнопки мыши записываются · Esc — отмена", Theme.Tiny, Theme.MutedDim, 24f, 72f);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            _poll.Stop();
            _poll.Dispose();
        }

        /// <summary>Читаемое имя клавиши для отображения в списке.</summary>
        public static string Name(int vk)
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
