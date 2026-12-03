using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Окно с закреплённым ответом AI поверх игры.
    /// Обычное topmost-окно: без инжекта, без слоёв DirectX.
    /// </summary>
    internal sealed class PinOverlay : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int Padding_ = 18;
        private const int CardWidth = 460;
        private const int MaxHeight = 620;

        private readonly Font _kickerFont = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _bodyFont = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _tinyFont = new Font("Segoe UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _closeFont = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Point);

        private readonly List<string> _lines = new List<string>();
        private string _source = "";
        private bool _dragging;
        private Point _dragStart;
        private Point _dragOrigin;
        private Rectangle _closeRect;
        private int _contentHeight = 240;

        public PinOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(18, 18, 26);
            Opacity = 0.97;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            Size = new Size(CardWidth, 260);
            Cursor = Cursors.SizeAll;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void ShowAnswer(string text, string source)
        {
            _source = source == null ? "" : source.Trim();
            WrapText(text == null ? "" : text);
            PlaceOnScreen();
            if (!Visible) Show();
            BringToFront();
            Invalidate();
        }

        public void ClearAnswer()
        {
            _lines.Clear();
            _source = "";
            Hide();
        }

        private void WrapText(string text)
        {
            _lines.Clear();

            using (Bitmap measureBitmap = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(measureBitmap))
            {
                float inner = CardWidth - Padding_ * 2f - 6f;
                string[] paragraphs = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                for (int p = 0; p < paragraphs.Length; p++)
                {
                    string paragraph = paragraphs[p].TrimEnd();
                    if (paragraph.Length == 0)
                    {
                        _lines.Add("");
                        continue;
                    }

                    string[] words = paragraph.Split(' ');
                    string current = "";
                    for (int i = 0; i < words.Length; i++)
                    {
                        string candidate = current.Length == 0 ? words[i] : current + " " + words[i];
                        SizeF size = g.MeasureString(candidate, _bodyFont);
                        if (size.Width > inner && current.Length > 0)
                        {
                            _lines.Add(current);
                            current = words[i];
                        }
                        else
                        {
                            current = candidate;
                        }
                    }
                    if (current.Length > 0) _lines.Add(current);
                }
            }

            float lineHeight = _bodyFont.GetHeight();
            int headerHeight = 52;
            int footerHeight = 30;
            int maxLines = (int)Math.Floor((MaxHeight - headerHeight - footerHeight) / lineHeight);
            if (maxLines < 4) maxLines = 4;

            if (_lines.Count > maxLines)
            {
                _lines.RemoveRange(maxLines - 1, _lines.Count - (maxLines - 1));
                _lines.Add("…");
            }

            _contentHeight = headerHeight + footerHeight + (int)Math.Ceiling(_lines.Count * lineHeight);
            Height = Math.Max(150, Math.Min(MaxHeight, _contentHeight));
        }

        private void PlaceOnScreen()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int x = area.Right - Width - 28;
            int y = area.Top + 96;
            if (x < area.Left + 8) x = area.Left + 8;
            Location = new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);

            RectangleF card = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(card, Theme.CardRadius))
            using (SolidBrush fill = new SolidBrush(BackColor))
            {
                g.FillPath(fill, path);
                using (Pen border = new Pen(Color.FromArgb(110, 124, 92, 255), 1.2f))
                {
                    g.DrawPath(border, path);
                }
            }

            using (SolidBrush accent = new SolidBrush(Color.FromArgb(124, 92, 255)))
            {
                g.FillRectangle(accent, 0, 16, 3, Height - 32);
            }

            Theme.DrawText(g, "GAMEHELPER · AI", _kickerFont, Color.FromArgb(124, 92, 255), Padding_, 14f);
            if (!string.IsNullOrEmpty(_source))
            {
                Theme.DrawText(g, _source.ToUpperInvariant(), _kickerFont, Color.FromArgb(140, 150, 170), Padding_ + 128f, 14f);
            }
            else
            {
                Theme.DrawText(g, "ЗАКРЕПЛЕННЫЙ ОТВЕТ", _kickerFont, Color.FromArgb(140, 150, 170), Padding_ + 128f, 14f);
            }

            _closeRect = new Rectangle(Width - 34, 10, 24, 24);
            Theme.DrawTextCentered(g, "×", _closeFont,
                Color.FromArgb(170, 180, 200), new RectangleF(_closeRect.X, _closeRect.Y, _closeRect.Width, _closeRect.Height));

            float y = 44f;
            float lineHeight = _bodyFont.GetHeight();
            using (SolidBrush text = new SolidBrush(Color.FromArgb(238, 238, 246)))
            {
                for (int i = 0; i < _lines.Count; i++)
                {
                    if (_lines[i].Length > 0)
                    {
                        g.DrawString(_lines[i], _bodyFont, text, Padding_, y);
                    }
                    y += lineHeight;
                }
            }

            using (Pen line = new Pen(Color.FromArgb(70, 60, 70, 95), 1f))
            {
                g.DrawLine(line, Padding_, Height - 26f, Width - Padding_, Height - 26f);
            }
            Theme.DrawText(g, "ЛКМ — перетащить · × — закрыть", _tinyFont, Color.FromArgb(120, 130, 150), Padding_, Height - 21f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                Hide();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (_closeRect.Contains(e.Location))
            {
                Hide();
                return;
            }

            _dragging = true;
            _dragStart = Cursor.Position;
            _dragOrigin = Location;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                Point now = Cursor.Position;
                Location = new Point(
                    _dragOrigin.X + (now.X - _dragStart.X),
                    _dragOrigin.Y + (now.Y - _dragStart.Y));
            }
            Cursor = _closeRect.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Окно живёт всё время работы программы и просто скрывается.
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
