using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class CrosshairPage : GamePage
    {
        public readonly PresetCard[] Cards;
        public readonly PreviewControl Preview;
        public readonly SettingsPanel Settings;
        public event Action<PresetCard> PresetClicked;

        public CrosshairPage(CrosshairSettings settings, AppPreferences prefs)
            : base("Прицел", "Форма, размер и поведение оверлея")
        {
            Cards = new PresetCard[Presets.All.Length];
            for (int i = 0; i < Presets.All.Length; i++)
            {
                PresetCard card = new PresetCard(Presets.All[i]);
                int col = i % 3;
                int row = i / 3;
                card.SetBounds(16 + col * 128, 76 + row * 80, 118, 74);
                card.BackColor = Color.Transparent;
                card.Click += delegate(object sender, EventArgs e)
                {
                    Action<PresetCard> h = PresetClicked;
                    if (h != null) h((PresetCard)sender);
                };
                Cards[i] = card;
                Controls.Add(card);
            }

            Preview = new PreviewControl(settings);
            Preview.SetBounds(406, 8, 618, 282);
            Preview.BackColor = Color.Transparent;
            Controls.Add(Preview);

            Settings = new SettingsPanel(settings, prefs);
            Settings.SetBounds(406, 300, 618, 356);
            Settings.BackColor = Color.Transparent;
            Controls.Add(Settings);
        }

        public void SelectCard(string id)
        {
            for (int i = 0; i < Cards.Length; i++)
            {
                Cards[i].Selected = Cards[i].Preset != null && string.Equals(Cards[i].Preset.Id, id, StringComparison.OrdinalIgnoreCase);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(0f, 0f, Width, Height),
                Theme.Bg,
                Theme.Mix(Theme.Bg, Theme.BgDeep, 0.6f),
                35f))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            using (SolidBrush glow = new SolidBrush(Theme.Alpha(Theme.Accent, 12)))
            {
                g.FillEllipse(glow, Width - 280f, -150f, 420f, 300f);
            }

            Theme.DrawText(g, "БИБЛИОТЕКА", Theme.Section, Theme.MutedDim, 16f, 18f);
            Theme.DrawText(g, Presets.All.Length + " ФОРМ  ·  ВЫБЕРИТЕ ПРИЦЕЛ", Theme.Tiny, Theme.Muted, 16f, 36f);
        }

        public override void ApplyPalette()
        {
            base.ApplyPalette();
            for (int i = 0; i < Cards.Length; i++) Cards[i].BackColor = Color.Transparent;
            Preview.BackColor = Color.Transparent;
            Settings.BackColor = Color.Transparent;
            Invalidate(true);
        }
    }
}
