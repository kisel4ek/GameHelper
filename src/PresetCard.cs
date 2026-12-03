using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class PresetCard : BufferedControl
    {
        private bool _selected;
        private float _hoverAmount;
        private float _selectedAmount;
        private float _hoverTarget;
        private float _selectedTarget;
        private readonly PacedTimer _anim;
        public readonly CrosshairPreset Preset;

        public PresetCard(CrosshairPreset preset)
        {
            Preset = preset;
            Cursor = Cursors.Hand;
            TabStop = false;
            Size = new Size(118, 74);

            _anim = new PacedTimer();
            _anim.Interval = Anim.FrameMs;
            _anim.Tick += OnAnimTick;
        }

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                _selectedTarget = value ? 1f : 0f;
                StartAnim();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hoverTarget = 1f;
            StartAnim();
            base.OnMouseEnter(e);
        }

        // Блик следует за курсором по стеклу пресета.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverTarget = 0f;
            StartAnim();
            base.OnMouseLeave(e);
        }

        private void StartAnim()
        {
            if (!_anim.Enabled) _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            _hoverAmount = Approach(_hoverAmount, _hoverTarget, ref moving);
            _selectedAmount = Approach(_selectedAmount, _selectedTarget, ref moving);
            Invalidate();
            if (!moving) _anim.Stop();
        }

        private static float Approach(float current, float target, ref bool moving)
        {
            float next = current + (target - current) * 0.28f;
            if (Math.Abs(target - next) < 0.006f)
            {
                return target;
            }
            moving = true;
            return next;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);

            GraphicsState state = g.Save();

            RectangleF rr = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            if (_selectedAmount > 0.04f)
            {
                Theme.DrawGlow(g, rr, Theme.CardRadius, Theme.Accent, (int)(70f * _selectedAmount), 5f);
            }

            using (GraphicsPath path = Theme.RoundRect(rr, Theme.CardRadius))
            {
                using (LinearGradientBrush b = Theme.CardBrush(rr)) g.FillPath(b, path);
                // Specular-блик от курсора: плавно разгорается вместе с hover.
                try
                {
                    Point mp = PointToClient(Cursor.Position);
                    if (mp.X >= 0 && mp.Y >= 0 && mp.X <= Width && mp.Y <= Height && _hoverAmount > 0.04f)
                    {
                        using (PathGradientBrush spec = new PathGradientBrush(path))
                        {
                            spec.CenterColor = Theme.Alpha(Color.White, Math.Max(3, (int)(58f * _hoverAmount)));
                            spec.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                            spec.CenterPoint = new PointF(mp.X, mp.Y);
                            spec.FocusScales = new PointF(0.35f, 0.35f);
                            g.FillPath(spec, path);
                        }
                    }
                }
                catch { }
                float lift = Math.Max(_hoverAmount * 0.6f, _selectedAmount * 0.5f);
                if (lift > 0.01f)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(22f * lift), 255, 255, 255)))
                    {
                        g.FillPath(hb, path);
                    }
                }
                // Зеркальная кромка по верхней грани.
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(rr.X, rr.Y, rr.Width, rr.Height * 2f),
                    Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f))
                {
                    g.DrawPath(p, path);
                }
                Color border = Theme.Mix(Theme.GlassBorder, Theme.Accent, _selectedAmount);
                using (Pen p = new Pen(border, 1f + _selectedAmount * 0.7f))
                {
                    g.DrawPath(p, path);
                }
            }

            CrosshairSettings cs = Preset.ToSettings(
                Theme.Mix(Theme.TextSoft, Theme.Accent, _selectedAmount),
                true,
                100);

            float iconScale;
            if (Preset.Style == CrosshairStyle.Dot) iconScale = 3.2f;
            else if (Preset.Style == CrosshairStyle.FourDots) iconScale = 3.4f;
            else if (Preset.Style == CrosshairStyle.Brackets) iconScale = 1.55f;
            else if (Preset.Style == CrosshairStyle.Star) iconScale = 1.75f;
            else if (Preset.Style == CrosshairStyle.Ticks) iconScale = 1.42f;
            else if (Preset.Style == CrosshairStyle.Aperture) iconScale = 1.48f;
            else if (Preset.Style == CrosshairStyle.DoubleArc) iconScale = 1.55f;
            else if (Preset.Style == CrosshairStyle.SideBrackets) iconScale = 1.5f;
            else if (Preset.Style == CrosshairStyle.Hexagon) iconScale = 1.7f;
            else iconScale = Math.Min(2.15f, 33f / Math.Max(8f, Preset.Size));

            CrosshairRenderer.Draw(g, Width / 2f, 29f, cs, iconScale);

            Theme.DrawTextCentered(
                g,
                Preset.Name,
                Theme.CardLabel,
                Theme.Mix(Theme.TextSoft, Theme.Text, _selectedAmount),
                new RectangleF(4f, 47f, Width - 8f, 21f));

            g.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _anim.Stop();
                _anim.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class PreviewControl : BufferedControl
    {
        private readonly CrosshairSettings _settings;
        private readonly PacedTimer _anim;
        private float _phase;

        public PreviewControl(CrosshairSettings settings)
        {
            _settings = settings;
            SetStyle(ControlStyles.UserPaint, true);
            Size = new Size(590, 262);

            _anim = new PacedTimer();
            _anim.Interval = 45;
            _anim.Tick += delegate
            {
                _phase += 0.055f;
                if (_phase > 1000f) _phase = 0f;
                Invalidate();
            };
        }

        public void RefreshPreview()
        {
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible) _anim.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _anim.Start();
            else _anim.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _anim.Stop();
                _anim.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            using (GraphicsPath clip = Theme.RoundRect(rect, Theme.CardRadius))
            {
                g.SetClip(clip);

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new RectangleF(0f, 0f, Width, Height),
                    Theme.Mix(Theme.Surface, Theme.Accent, 0.07f),
                    Theme.BgDeep,
                    38f))
                {
                    g.FillRectangle(bg, rect);
                }

                float cx = Width / 2f;
                float cy = Height / 2f - 2f;

                DrawGlow(g, cx, cy);
                DrawGrid(g);
                DrawSceneMarks(g, cx, cy);

                CrosshairSettings preview = _settings.Copy();
                float zoom = Math.Max(0.5f, Math.Min(1.6f, preview.Scale / 100f));
                preview.Scale = 100;
                CrosshairRenderer.Draw(g, cx, cy, preview, 2.15f * zoom);

                DrawCaption(g);
                DrawInset(g);

                int shadeAlpha = Theme.IsLight ? 26 : 105;
                using (LinearGradientBrush shade = new LinearGradientBrush(
                    new RectangleF(0f, Height - 74f, Width, 74f),
                    Color.FromArgb(0, 0, 0, 0),
                    Color.FromArgb(shadeAlpha, 0, 0, 0),
                    90f))
                {
                    g.FillRectangle(shade, new RectangleF(0f, Height - 74f, Width, 74f));
                }

                float textY = Height - 25f;
                Theme.DrawText(g, "ЦЕНТР ЭКРАНА", Theme.Tiny, Theme.Muted, 20f, textY);
            }

            g.ResetClip();
            using (GraphicsPath border = Theme.RoundRect(rect, Theme.CardRadius))
            using (Pen pen = new Pen(Theme.BorderSoft, 1f))
            {
                g.DrawPath(pen, border);
            }
        }

        private void DrawGlow(Graphics g, float cx, float cy)
        {
            float breathe = 0.5f + 0.5f * (float)Math.Sin(_phase);
            RectangleF glowRect = new RectangleF(cx - 190f, cy - 120f, 380f, 240f);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(glowRect);
                using (PathGradientBrush glow = new PathGradientBrush(path))
                {
                    glow.CenterColor = Theme.Alpha(Theme.Accent, 18 + (int)(12f * breathe));
                    glow.SurroundColors = new Color[] { Color.FromArgb(0, Theme.Accent) };
                    g.FillEllipse(glow, glowRect);
                }
            }
        }

        private void DrawGrid(Graphics g)
        {
            using (Pen grid = new Pen(Theme.Alpha(Theme.Text, 14), 1f))
            {
                for (int x = 24; x < Width; x += 30)
                {
                    g.DrawLine(grid, x, 0, x, Height);
                }
                for (int y = 12; y < Height; y += 30)
                {
                    g.DrawLine(grid, 0, y, Width, y);
                }
            }
            using (Pen horizon = new Pen(Theme.Alpha(Theme.Accent, 30), 1f))
            {
                g.DrawLine(horizon, 0, Height * 0.68f, Width, Height * 0.68f);
            }
            using (Pen diag = new Pen(Theme.Alpha(Theme.Accent, 16), 1f))
            {
                g.DrawLine(diag, Width / 2f, Height * 0.68f, 0, Height);
                g.DrawLine(diag, Width / 2f, Height * 0.68f, Width, Height);
            }
        }

        private void DrawSceneMarks(Graphics g, float cx, float cy)
        {
            using (Pen p = new Pen(Theme.Alpha(Theme.Text, 24), 1f))
            {
                p.DashStyle = DashStyle.Dot;
                g.DrawEllipse(p, cx - 45f, cy - 45f, 90f, 90f);
                g.DrawEllipse(p, cx - 91f, cy - 91f, 182f, 182f);
            }
            using (Pen bracket = new Pen(Theme.Alpha(Theme.Text, 44), 1.2f))
            {
                float m = 19f;
                float arm = 13f;
                g.DrawLine(bracket, m, m, m + arm, m);
                g.DrawLine(bracket, m, m, m, m + arm);
                g.DrawLine(bracket, Width - m, m, Width - m - arm, m);
                g.DrawLine(bracket, Width - m, m, Width - m, m + arm);
                g.DrawLine(bracket, m, Height - m, m + arm, Height - m);
                g.DrawLine(bracket, m, Height - m, m, Height - m - arm);
                g.DrawLine(bracket, Width - m, Height - m, Width - m - arm, Height - m);
                g.DrawLine(bracket, Width - m, Height - m, Width - m, Height - m - arm);
            }

            float angle = (_phase * 14f) % 360f;
            using (Pen arc = new Pen(Color.FromArgb(64, Theme.Accent), 1.2f))
            {
                arc.StartCap = LineCap.Round;
                arc.EndCap = LineCap.Round;
                g.DrawArc(arc, cx - 67f, cy - 67f, 134f, 134f, angle, 44f);
            }
        }

        private void DrawCaption(Graphics g)
        {
            RectangleF label = new RectangleF(18f, 14f, 115f, 24f);
            Theme.DrawPill(
                g,
                label,
                Theme.Alpha(Theme.BgDeep, 205),
                Theme.Alpha(Theme.Text, 32),
                "",
                Theme.Tiny,
                Theme.Muted);
            Theme.DrawText(g, "ПРЕДПРОСМОТР", Theme.Tiny, Theme.TextSoft, label.X + 12f, label.Y + 6f);

            string value = _settings.Scale + "%  ·  " + _settings.Size.ToString() + " PX";
            RectangleF sizeLabel = new RectangleF(Width - 138f, 14f, 120f, 24f);
            Theme.DrawPill(
                g,
                sizeLabel,
                Theme.Alpha(Theme.BgDeep, 205),
                Theme.Alpha(Theme.Text, 32),
                value,
                Theme.Tiny,
                Theme.TextSoft);
        }

        private void DrawInset(Graphics g)
        {
            RectangleF box = new RectangleF(Width - 118f, Height - 104f, 100f, 88f);
            using (GraphicsPath path = Theme.RoundRect(box, Theme.ControlRadius))
            using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.BgDeep, 235)))
            {
                g.FillPath(b, path);
                using (Pen p = new Pen(Theme.BorderSoft, 1f))
                {
                    g.DrawPath(p, path);
                }
            }

            using (Pen grid = new Pen(Theme.Alpha(Theme.Text, 20), 1f))
            {
                g.DrawLine(grid, box.X + 10f, box.Y + 44f, box.Right - 10f, box.Y + 44f);
                g.DrawLine(grid, box.X + 50f, box.Y + 24f, box.X + 50f, box.Bottom - 10f);
            }

            Theme.DrawText(g, "1:1", Theme.Tiny, Theme.MutedDim, box.X + 9f, box.Y + 6f);
            CrosshairRenderer.Draw(g, box.X + 50f, box.Y + 48f, _settings, 1f);
        }
    }
}
