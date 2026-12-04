using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class ThemePalette
    {
        public string Key;
        public string Name;
        public Color Bg;
        public Color BgDeep;
        public Color Surface;
        public Color SurfaceRaised;
        public Color SurfaceHover;
        public Color Border;
        public Color BorderSoft;
        public Color Text;
        public Color TextSoft;
        public Color Muted;
        public Color MutedDim;
        public Color Accent;
        public Color AccentBright;
        public Color AccentDark;
        public Color AccentLine;
        public Color Danger;
        public Color Warning;
        public Color CardTop;
        public Color CardBottom;
        public Color CardMid;
        public Color AccentFrom;
        public Color AccentTo;
        public Color GlassFill;
        public Color GlassFillRaised;
        public Color Specular;
    }

    /// <summary>Кольцо-волна, расходящееся от нажатой кнопки.</summary>
    internal struct SpecRing
    {
        public PointF Center;
        public float Radius;
        public float Alpha;
    }

    internal static class Theme
    {
        private static ThemePalette _palette;

        /// <summary>Glass geometry: generous outer radius with smaller nested control radii.</summary>
        public const float CardRadius = 20f;
        public const float ControlRadius = 14f;
        public const float Radius = 999f;
        public const float RadiusSmall = 12f;
        public const float WindowRadius = 24f;

        public static readonly Color GlassBorder = Color.FromArgb(22, 255, 255, 255);

        public static readonly Color SwatchWhite = Color.FromArgb(241, 245, 249);
        public static readonly Color SwatchMint = Color.FromArgb(52, 211, 153);
        public static readonly Color SwatchYellow = Color.FromArgb(232, 163, 61);
        public static readonly Color SwatchCyan = Color.FromArgb(56, 189, 248);
        public static readonly Color SwatchPink = Color.FromArgb(244, 114, 182);
        public static readonly Color SwatchOrange = Color.FromArgb(251, 146, 60);

        // Типографика: Inter (fallback Segoe UI) и JetBrains Mono (fallback Consolas).
        public static readonly Font Brand = FontManager.Ui(12.5f, FontStyle.Bold);
        public static readonly Font BrandSub = FontManager.Ui(8f, FontStyle.Regular);
        public static readonly Font Section = FontManager.Ui(10f, FontStyle.Bold);
        public static readonly Font Heading = FontManager.Ui(18f, FontStyle.Bold);
        public static readonly Font CardTitle = FontManager.Ui(13.5f, FontStyle.Bold);
        public static readonly Font Body = FontManager.Ui(9.5f, FontStyle.Regular);
        public static readonly Font BodyBold = FontManager.Ui(9.5f, FontStyle.Bold);
        public static readonly Font Small = FontManager.Ui(9f, FontStyle.Regular);
        public static readonly Font SmallBold = FontManager.Ui(9f, FontStyle.Bold);
        public static readonly Font Tiny = FontManager.Ui(8.5f, FontStyle.Regular);
        public static readonly Font CardLabel = FontManager.Ui(9f, FontStyle.Bold);
        public static readonly Font Button = FontManager.Ui(9f, FontStyle.Bold);
        public static readonly Font Logo = FontManager.Ui(10f, FontStyle.Bold);
        public static readonly Font Mono = FontManager.Mono(9.5f, FontStyle.Regular);
        public static readonly Font MonoSmall = FontManager.Mono(8.5f, FontStyle.Regular);
        public static readonly Font MonoBold = FontManager.Mono(8.5f, FontStyle.Bold);

        static Theme()
        {
            Apply("graphite");
        }

        public static string[] ThemeKeys
        {
            get { return new string[] { "graphite", "midnight", "mocha", "emerald" }; }
        }

        public static string[] ThemeNames
        {
            get { return new string[] { "Графит", "Полночь", "Мокко", "Хвоя" }; }
        }

        public static string CurrentKey
        {
            get { return _palette == null ? "graphite" : _palette.Key; }
        }

        public static string CurrentName
        {
            get { return _palette == null ? "Графит" : _palette.Name; }
        }

        public static bool IsLiquid
        {
            get { return _palette != null && _palette.Key.StartsWith("liquid", StringComparison.OrdinalIgnoreCase); }
        }

        public static bool IsLight
        {
            get
            {
                if (_palette == null) return false;
                return (_palette.Bg.R + _palette.Bg.G + _palette.Bg.B) > 430;
            }
        }

        public static Color Bg { get { return _palette.Bg; } }
        public static Color BgDeep { get { return _palette.BgDeep; } }
        public static Color Surface { get { return _palette.Surface; } }
        public static Color SurfaceRaised { get { return _palette.SurfaceRaised; } }
        public static Color SurfaceHover { get { return _palette.SurfaceHover; } }
        public static Color Border { get { return _palette.Border; } }
        public static Color BorderSoft { get { return _palette.BorderSoft; } }
        public static Color Text { get { return _palette.Text; } }
        public static Color TextSoft { get { return _palette.TextSoft; } }
        public static Color Muted { get { return _palette.Muted; } }
        public static Color MutedDim { get { return _palette.MutedDim; } }
        public static Color Accent { get { return _palette.Accent; } }
        public static Color AccentBright { get { return _palette.AccentBright; } }
        public static Color AccentDark { get { return _palette.AccentDark; } }
        public static Color AccentLine { get { return _palette.AccentLine; } }
        public static Color Danger { get { return _palette.Danger; } }
        public static Color Warning { get { return _palette.Warning; } }

        /// <summary>Мягкий градиент карточки и её средний тон — свои в каждой теме.</summary>
        public static Color CardTop { get { return _palette.CardTop; } }
        public static Color CardBottom { get { return _palette.CardBottom; } }
        public static Color CardMid { get { return _palette.CardMid; } }
        public static Color GlassFill { get { return _palette.GlassFill; } }
        public static Color GlassFillRaised { get { return _palette.GlassFillRaised; } }
        public static Color Specular { get { return _palette.Specular; } }

        /// <summary>Фон контролов внутри карточек: совпадает со средним тоном, чтобы не было «квадратов».</summary>
        public static Color ControlBg { get { return _palette.CardMid; } }

        /// <summary>Сочный градиент акцента: индиго #6366F1 → небесно-голубой #0EA5E9 в графите.</summary>
        public static Color AccentFrom { get { return _palette.AccentFrom; } }
        public static Color AccentTo { get { return _palette.AccentTo; } }

        public static void Apply(string key)
        {
            string k = string.IsNullOrEmpty(key) ? "graphite" : key.Trim().ToLowerInvariant();
            ThemePalette p;
            switch (k)
            {
                case "midnight": p = MakeMidnight(); break;
                case "mocha": p = MakeMocha(); break;
                case "emerald": p = MakeEmerald(); break;
                default: p = MakeGraphite(); break;
            }
            _palette = p;
        }

        private static void FillGlass(ThemePalette p,
            int gr, int gg, int gb, int grR, int ggR, int gbR)
        {
            p.GlassFill = Color.FromArgb(164, gr, gg, gb);
            p.GlassFillRaised = Color.FromArgb(205, grR, ggR, gbR);
            p.Specular = Color.FromArgb(58, 255, 255, 255);
        }

        /// <summary>Графит: чистый монохром.</summary>
        private static ThemePalette MakeGraphite()
        {
            ThemePalette p = Base();
            p.Key = "graphite";
            p.Name = "Графит";
            p.Bg = Color.FromArgb(11, 12, 14);
            p.BgDeep = Color.FromArgb(7, 8, 10);
            p.Surface = Color.FromArgb(20, 22, 26);
            p.SurfaceRaised = Color.FromArgb(27, 29, 34);
            p.SurfaceHover = Color.FromArgb(36, 38, 44);
            p.Border = Color.FromArgb(46, 49, 55);
            p.Text = Color.FromArgb(245, 245, 247);
            p.TextSoft = Color.FromArgb(210, 212, 217);
            p.Muted = Color.FromArgb(142, 146, 155);
            p.MutedDim = Color.FromArgb(105, 109, 117);
            p.Accent = Color.FromArgb(219, 221, 225);
            p.AccentBright = Color.FromArgb(248, 248, 250);
            p.AccentDark = Color.FromArgb(42, 44, 49);
            p.AccentLine = Color.FromArgb(77, 80, 87);
            p.CardTop = Color.FromArgb(28, 30, 34);
            p.CardBottom = Color.FromArgb(20, 22, 26);
            p.CardMid = Color.FromArgb(24, 26, 30);
            p.AccentFrom = Color.FromArgb(234, 235, 238);
            p.AccentTo = Color.FromArgb(198, 201, 207);
            FillGlass(p, 24, 26, 30, 29, 31, 36);
            return p;
        }

        /// <summary>Полночь: глубокий сине-фиолетовый стеклянный тон.</summary>
        private static ThemePalette MakeMidnight()
        {
            ThemePalette p = Base();
            p.Key = "midnight";
            p.Name = "Полночь";
            p.Bg = Color.FromArgb(10, 11, 19);
            p.BgDeep = Color.FromArgb(6, 7, 12);
            p.Surface = Color.FromArgb(20, 22, 34);
            p.SurfaceRaised = Color.FromArgb(27, 30, 45);
            p.SurfaceHover = Color.FromArgb(35, 39, 56);
            p.Border = Color.FromArgb(44, 49, 70);
            p.Text = Color.FromArgb(244, 245, 250);
            p.TextSoft = Color.FromArgb(208, 212, 226);
            p.Muted = Color.FromArgb(140, 146, 168);
            p.MutedDim = Color.FromArgb(103, 109, 130);
            p.Accent = Color.FromArgb(214, 222, 245);
            p.AccentBright = Color.FromArgb(240, 244, 252);
            p.AccentDark = Color.FromArgb(36, 41, 58);
            p.AccentLine = Color.FromArgb(88, 96, 128);
            p.CardTop = Color.FromArgb(27, 29, 44);
            p.CardBottom = Color.FromArgb(19, 21, 32);
            p.CardMid = Color.FromArgb(23, 25, 38);
            p.AccentFrom = Color.FromArgb(222, 228, 247);
            p.AccentTo = Color.FromArgb(186, 196, 226);
            FillGlass(p, 22, 24, 36, 28, 30, 44);
            return p;
        }

        /// <summary>Мокко: тёплый кофейно-бежевый тон.</summary>
        private static ThemePalette MakeMocha()
        {
            ThemePalette p = Base();
            p.Key = "mocha";
            p.Name = "Мокко";
            p.Bg = Color.FromArgb(14, 12, 10);
            p.BgDeep = Color.FromArgb(9, 8, 7);
            p.Surface = Color.FromArgb(26, 22, 18);
            p.SurfaceRaised = Color.FromArgb(34, 29, 24);
            p.SurfaceHover = Color.FromArgb(44, 38, 31);
            p.Border = Color.FromArgb(58, 50, 41);
            p.Text = Color.FromArgb(247, 244, 239);
            p.TextSoft = Color.FromArgb(216, 210, 200);
            p.Muted = Color.FromArgb(152, 143, 130);
            p.MutedDim = Color.FromArgb(113, 105, 94);
            p.Accent = Color.FromArgb(228, 218, 202);
            p.AccentBright = Color.FromArgb(250, 246, 238);
            p.AccentDark = Color.FromArgb(46, 40, 33);
            p.AccentLine = Color.FromArgb(92, 81, 67);
            p.CardTop = Color.FromArgb(33, 28, 23);
            p.CardBottom = Color.FromArgb(24, 20, 17);
            p.CardMid = Color.FromArgb(29, 25, 20);
            p.AccentFrom = Color.FromArgb(235, 225, 208);
            p.AccentTo = Color.FromArgb(203, 191, 172);
            FillGlass(p, 28, 24, 20, 34, 29, 24);
            return p;
        }

        /// <summary>Хвоя: глубокий зелёный стеклянный тон.</summary>
        private static ThemePalette MakeEmerald()
        {
            ThemePalette p = Base();
            p.Key = "emerald";
            p.Name = "Хвоя";
            p.Bg = Color.FromArgb(10, 14, 12);
            p.BgDeep = Color.FromArgb(7, 10, 9);
            p.Surface = Color.FromArgb(18, 26, 22);
            p.SurfaceRaised = Color.FromArgb(25, 34, 29);
            p.SurfaceHover = Color.FromArgb(32, 43, 37);
            p.Border = Color.FromArgb(43, 57, 49);
            p.Text = Color.FromArgb(243, 248, 244);
            p.TextSoft = Color.FromArgb(206, 216, 209);
            p.Muted = Color.FromArgb(139, 152, 143);
            p.MutedDim = Color.FromArgb(102, 113, 105);
            p.Accent = Color.FromArgb(216, 232, 222);
            p.AccentBright = Color.FromArgb(242, 250, 245);
            p.AccentDark = Color.FromArgb(32, 44, 37);
            p.AccentLine = Color.FromArgb(80, 99, 87);
            p.CardTop = Color.FromArgb(25, 34, 29);
            p.CardBottom = Color.FromArgb(18, 25, 21);
            p.CardMid = Color.FromArgb(22, 30, 25);
            p.AccentFrom = Color.FromArgb(222, 238, 227);
            p.AccentTo = Color.FromArgb(189, 208, 195);
            FillGlass(p, 22, 30, 25, 28, 38, 32);
            return p;
        }

        private static ThemePalette Base()
        {
            ThemePalette p = new ThemePalette();
            p.Danger = Color.FromArgb(229, 72, 77);
            p.Warning = Color.FromArgb(178, 138, 78);
            p.BorderSoft = Color.FromArgb(20, 255, 255, 255);
            p.CardTop = Color.FromArgb(28, 30, 34);
            p.CardBottom = Color.FromArgb(20, 22, 26);
            p.CardMid = Color.FromArgb(24, 26, 30);
            p.AccentFrom = Color.FromArgb(234, 235, 238);
            p.AccentTo = Color.FromArgb(198, 201, 207);
            p.Specular = Color.FromArgb(58, 255, 255, 255);
            return p;
        }

        /// <summary>
        /// Жёсткая обрезка контрола по скруглённой форме: вне формы не рисуется
        /// ничего, поэтому устаревшие фоновые снапшоты не протекают в углы.
        /// radius = 0 означает пилюлю (радиус от высоты).
        /// </summary>
        public static void ClipShape(Control c, float radius)
        {
            EventHandler apply = delegate
            {
                if (c.Width <= 0 || c.Height <= 0 || c.IsDisposed) return;
                float r = radius <= 0f ? c.Height / 2f : radius;
                float d = Math.Max(0f, Math.Min(r, Math.Min(c.Width, c.Height) / 2f - 0.5f));
                if (d < 1f) return;
                using (GraphicsPath path = RoundRect(new RectangleF(0f, 0f, c.Width, c.Height), d))
                {
                    c.Region = new Region(path);
                }
            };
            c.Resize += apply;
            c.HandleCreated += delegate { apply(c, EventArgs.Empty); };
            apply(c, EventArgs.Empty);
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(0f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2f));
            if (d <= 0.1f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d * 2f, d * 2f, 180f, 90f);
            p.AddArc(r.Right - d * 2f, r.Y, d * 2f, d * 2f, 270f, 90f);
            p.AddArc(r.Right - d * 2f, r.Bottom - d * 2f, d * 2f, d * 2f, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d * 2f, d * 2f, d * 2f, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static Color Alpha(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * amount),
                (int)(a.R + (b.R - a.R) * amount),
                (int)(a.G + (b.G - a.G) * amount),
                (int)(a.B + (b.B - a.B) * amount));
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y)
        {
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, x, y);
            }
        }

        public static void DrawTextCentered(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, font, b, rect, sf);
            }
        }

        /// <summary>Обрезает строку по ширине, добавляя многоточие.</summary>
        public static string Fit(string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (TextRenderer.MeasureText(text, font).Width <= width) return text;
            for (int len = text.Length - 1; len > 0; len--)
            {
                string probe = text.Substring(0, len).TrimEnd() + "…";
                if (TextRenderer.MeasureText(probe, font).Width <= width) return probe;
            }
            return "…";
        }

        public static void DrawTextRight(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, font, b, rect, sf);
            }
        }

        public static LinearGradientBrush CardBrush(RectangleF rect)
        {
            LinearGradientBrush b = new LinearGradientBrush(rect, CardTop, CardBottom, 90f);
            return b;
        }

        public static LinearGradientBrush AccentBrush(RectangleF rect, float angle)
        {
            return new LinearGradientBrush(rect, AccentFrom, AccentTo, angle);
        }

        /// <summary>Глубокая мягкая тень под стеклянной панелью: три слоя чёрного.</summary>
        public static void DrawDepth(Graphics g, RectangleF rect, float radius, float alpha)
        {
            for (int i = 3; i >= 1; i--)
            {
                RectangleF r = rect;
                float grow = 4f * i;
                r.Inflate(grow, grow);
                r.Y += i * 2f;
                using (GraphicsPath path = RoundRect(r, radius + grow))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(2, (int)(alpha / (i * 2.2f))), 0, 0, 0)))
                {
                    g.FillPath(b, path);
                }
            }
        }

        /// <summary>Мягкое свечение без размытия: три расширяющихся слоя с малой альфой.</summary>
        public static void DrawGlow(Graphics g, RectangleF rect, float radius, Color color, int alpha, float spread)
        {
            for (int i = 3; i >= 1; i--)
            {
                RectangleF r = rect;
                float grow = spread * i / 3f;
                r.Inflate(grow, grow);
                using (GraphicsPath path = RoundRect(r, radius + grow))
                using (SolidBrush b = new SolidBrush(Alpha(color, Math.Max(3, alpha / (i * 3)))))
                {
                    g.FillPath(b, path);
                }
            }
        }

        /// <summary>
        /// Стеклянная карточка: дымчатый полупрозрачный корпус, зеркало по верхней
        /// грани, мягкое внутреннее свечение и specular-пятно под курсором.
        /// </summary>
        public static void DrawCardSurface(Graphics g, RectangleF rect, float radius, float lift, PointF? hot = null, float specAlpha = 1f, float radiusScale = 1f, SpecRing ring = default(SpecRing))
        {
            DrawDepth(g, rect, radius, 70);

            using (GraphicsPath path = RoundRect(rect, radius))
            {
                // Дымчатое стекло: верхняя половина чуть светлее нижней.
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(rect.X, rect.Y, rect.Width, rect.Height + 1f),
                    GlassFillRaised, GlassFill, 90f))
                {
                    b.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(b, path);
                }

                // Внутреннее свечение под верхней гранью — как inset 0 0 20px white 3%.
                using (PathGradientBrush sheen = new PathGradientBrush(path))
                {
                    sheen.CenterColor = Color.FromArgb(22, 255, 255, 255);
                    sheen.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                    sheen.CenterPoint = new PointF(rect.X + rect.Width * 0.5f, rect.Y + 2f);
                    sheen.FocusScales = new PointF(0.92f, 0.30f);
                    g.FillPath(sheen, path);
                }

                // Specular-блик: компактное радиальное пятно вокруг курсора,
                // обрезанное по карточке. Градиент строится по локальному эллипсу,
                // а не по всему пути карточки — пятно не расползается на всю
                // поверхность и не мерцает при движении.
                if (hot.HasValue && rect.Contains(hot.Value) && specAlpha > 0.02f)
                {
                    float rad = Math.Min(96f, Math.Min(rect.Width, rect.Height) * 0.62f) * Math.Max(0.5f, radiusScale);
                    RectangleF er = new RectangleF(hot.Value.X - rad, hot.Value.Y - rad, rad * 2f, rad * 2f);
                    using (GraphicsPath ep = new GraphicsPath())
                    {
                        ep.AddEllipse(er);
                        using (PathGradientBrush spec = new PathGradientBrush(ep))
                        {
                            spec.CenterColor = Alpha(Color.White, Math.Max(3, (int)(52f * specAlpha)));
                            spec.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                            spec.FocusScales = new PointF(0.62f, 0.62f);
                            GraphicsState state = g.Save();
                            g.SetClip(path);
                            g.FillPath(spec, ep);
                            g.Restore(state);
                        }
                    }
                }

                // Волна от нажатия: расходящееся кольцо, затухает по мере разлёта.
                if (ring.Radius > 1f && ring.Alpha > 0.01f)
                {
                    GraphicsState rs = g.Save();
                    g.SetClip(path);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float fade = Math.Max(0f, Math.Min(1f, ring.Alpha));
                    using (GraphicsPath rp = new GraphicsPath())
                    {
                        rp.AddEllipse(ring.Center.X - ring.Radius, ring.Center.Y - ring.Radius,
                            ring.Radius * 2f, ring.Radius * 2f);
                        using (Pen p = new Pen(Alpha(Color.White, (int)(78f * fade)), 7f + 4f * fade))
                        {
                            p.StartCap = LineCap.Round;
                            p.EndCap = LineCap.Round;
                            g.DrawPath(p, rp);
                        }
                        using (Pen inner = new Pen(Alpha(Color.White, (int)(34f * fade)), 2.5f))
                        {
                            float r2 = ring.Radius * 0.86f;
                            g.DrawEllipse(inner, ring.Center.X - r2, ring.Center.Y - r2, r2 * 2f, r2 * 2f);
                        }
                    }
                    g.Restore(rs);
                }

                // Зеркальная кромка по верхнему краю — inset 0 1px 1px white 22%.
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new RectangleF(rect.X, rect.Y, rect.Width, Math.Max(2f, rect.Height)),
                    Color.FromArgb(96, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255), 90f))
                using (Pen p = new Pen(edge, 1f))
                {
                    g.DrawPath(p, path);
                }

                using (Pen p = new Pen(GlassBorder, 1f)) g.DrawPath(p, path);
            }
        }

        /// <summary>Главная кнопка: белая пилюля с мягким свечением.</summary>
        public static void FillAccent(Graphics g, RectangleF rect, float radius, float glow)
        {
            if (glow > 0.02f)
            {
                DrawGlow(g, rect, radius, Color.White, (int)(40f * glow), 7f);
            }
            using (GraphicsPath path = RoundRect(rect, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(rect.X, rect.Y, rect.Width, rect.Height + 1f),
                Color.FromArgb(250, 250, 251), Color.FromArgb(224, 226, 230), 90f))
            {
                b.WrapMode = WrapMode.TileFlipXY;
                g.FillPath(b, path);
                using (Pen top = new Pen(Color.FromArgb(110, 255, 255, 255), 1f)) g.DrawPath(top, path);
            }
        }

        public static void DrawPill(Graphics g, RectangleF rect, Color fill, Color border, string text, Font font, Color textColor)
        {
            using (GraphicsPath p = RoundRect(rect, Radius))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, p);
                if (border.A > 0)
                {
                    using (Pen pen = new Pen(border, 1f))
                    {
                        g.DrawPath(pen, p);
                    }
                }
            }
            if (!string.IsNullOrEmpty(text))
            {
                DrawTextCentered(g, text, font, textColor, rect);
            }
        }
    }
}
