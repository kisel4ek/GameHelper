using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class ResolutionCustomDialog : Form
    {
        private readonly TextBox _width;
        private readonly TextBox _height;
        private readonly TextBox _refresh;

        public int WidthValue { get; private set; }
        public int HeightValue { get; private set; }
        public int RefreshValue { get; private set; }

        public ResolutionCustomDialog(int width, int height, int refresh)
        {
            Text = "Своё разрешение";
            ClientSize = new Size(390, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            Font = Theme.Body;

            Label title = new Label();
            title.Text = "РЕЖИМ ЭКРАНА";
            title.Font = Theme.Tiny;
            title.ForeColor = Theme.MutedDim;
            title.SetBounds(22, 16, 340, 18);
            Controls.Add(title);

            Label hint = new Label();
            hint.Text = "Введите ширину, высоту и частоту. 0 Гц — авто.";
            hint.Font = Theme.Tiny;
            hint.ForeColor = Theme.Muted;
            hint.SetBounds(22, 36, 340, 20);
            Controls.Add(hint);

            _width = MakeBox(22, 86, width.ToString(CultureInfo.InvariantCulture));
            _height = MakeBox(146, 86, height.ToString(CultureInfo.InvariantCulture));
            _refresh = MakeBox(270, 86, refresh > 0 ? refresh.ToString(CultureInfo.InvariantCulture) : "0");

            AddLabel("ШИРИНА", 22, 66);
            AddLabel("ВЫСОТА", 146, 66);
            AddLabel("ГЦ", 270, 66);

            Label note = new Label();
            note.Text = "Монитор может отклонить нестандартный режим.\nВыбирайте только поддерживаемые монитором значения.";
            note.Font = Theme.Tiny;
            note.ForeColor = Theme.MutedDim;
            note.SetBounds(22, 128, 346, 38);
            Controls.Add(note);

            Button cancel = new Button();
            cancel.Text = "Отмена";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(206, 188, 78, 30);
            StyleButton(cancel);
            Controls.Add(cancel);

            Button ok = new Button();
            ok.Text = "Применить";
            ok.SetBounds(292, 188, 78, 30);
            StyleButton(ok);
            ok.Click += delegate { ValidateAndClose(); };
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private TextBox MakeBox(int x, int y, string value)
        {
            TextBox box = new TextBox();
            box.Text = value;
            box.SetBounds(x, y, 100, 26);
            box.BackColor = Theme.SurfaceRaised;
            box.ForeColor = Theme.Text;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = Theme.Body;
            Controls.Add(box);
            return box;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Окно всегда целиком на экране, даже если родитель у самого края.
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(Left, wa.Right - Width - 8));
            int y = Math.Max(wa.Top + 8, Math.Min(Top, wa.Bottom - Height - 8));
            Location = new Point(x, y);
        }

        private void AddLabel(string text, int x, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.Tiny;
            label.ForeColor = Theme.MutedDim;
            label.SetBounds(x, y, 100, 18);
            Controls.Add(label);
        }

        private static void StyleButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Theme.BorderSoft;
            button.BackColor = Theme.SurfaceRaised;
            button.ForeColor = Theme.Text;
        }

        private void ValidateAndClose()
        {
            int w;
            int h;
            int r;
            if (!int.TryParse(_width.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out w) ||
                !int.TryParse(_height.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out h) ||
                !int.TryParse(_refresh.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ||
                w < 640 || h < 480 || w > 10000 || h > 10000 || r < 0 || r > 500)
            {
                MessageBox.Show(this, "Проверьте значения: ширина 640–10000, высота 480–10000, частота 0–500.", "Своё разрешение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            WidthValue = w;
            HeightValue = h;
            RefreshValue = r;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}