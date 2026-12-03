using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace GameHelper
{
    internal static class CrosshairRenderer
    {
        private const float Diagonal = 0.70710678f;
        private static readonly object ImageLock = new object();
        private static Image _cachedImage;
        private static string _cachedPath = "";
        private static DateTime _cachedWrite;

        public static void Draw(Graphics g, float cx, float cy, CrosshairSettings settings, float scale)
        {
            if (settings == null) return;
            if (scale <= 0f) scale = 1f;

            SmoothingMode oldSmoothing = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float zoom = Math.Max(0.5f, Math.Min(2f, settings.Scale / 100f));
            float effectiveScale = scale * zoom;

            GraphicsState state = g.Save();
            float drawX = cx;
            float drawY = cy;
            if (settings.Rotation != 0)
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(settings.Rotation);
                drawX = 0f;
                drawY = 0f;
            }

            if (DrawCustomImage(g, drawX, drawY, settings, effectiveScale))
            {
                g.Restore(state);
                g.SmoothingMode = oldSmoothing;
                g.PixelOffsetMode = oldPixel;
                return;
            }

            if (settings.Glow && settings.GlowStrength > 0)
            {
                float glowWidth = Math.Max(2f, (settings.OutlineWidth * 2f + settings.Thickness) *
                    effectiveScale * (0.8f + settings.GlowStrength / 45f));
                int alphaOuter = 12 + settings.GlowStrength * 30 / 100;
                int alphaInner = 10 + settings.GlowStrength * 22 / 100;
                DrawPass(g, drawX, drawY, settings, effectiveScale, false,
                    Color.FromArgb(alphaOuter, settings.Color), glowWidth);
                DrawPass(g, drawX, drawY, settings, effectiveScale, false,
                    Color.FromArgb(alphaInner, settings.Color), glowWidth * 0.55f);
            }

            if (settings.Outline)
            {
                DrawPass(g, drawX, drawY, settings, effectiveScale, true, Color.Empty, 0f);
            }
            DrawPass(g, drawX, drawY, settings, effectiveScale, false, Color.Empty, 0f);

            g.Restore(state);
            g.SmoothingMode = oldSmoothing;
            g.PixelOffsetMode = oldPixel;
        }

        private static bool DrawCustomImage(Graphics g, float cx, float cy, CrosshairSettings s, float scale)
        {
            if (string.IsNullOrEmpty(s.ImagePath) || !File.Exists(s.ImagePath)) return false;
            Image image = LoadImage(s.ImagePath);
            if (image == null) return false;

            float sizeScale = s.ImageScale / 100f * scale;
            float w = Math.Max(4f, image.Width * sizeScale);
            float h = Math.Max(4f, image.Height * sizeScale);
            float max = 512f;
            if (w > max || h > max)
            {
                float fit = Math.Min(max / w, max / h);
                w *= fit;
                h *= fit;
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, cx - w / 2f, cy - h / 2f, w, h);
            return true;
        }

        private static Image LoadImage(string path)
        {
            try
            {
                DateTime write = File.GetLastWriteTimeUtc(path);
                lock (ImageLock)
                {
                    if (_cachedImage != null &&
                        string.Equals(_cachedPath, path, StringComparison.OrdinalIgnoreCase) &&
                        _cachedWrite == write)
                    {
                        return _cachedImage;
                    }

                    if (_cachedImage != null)
                    {
                        _cachedImage.Dispose();
                        _cachedImage = null;
                    }

                    using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image source = Image.FromStream(stream))
                    {
                        _cachedImage = new Bitmap(source);
                    }
                    _cachedPath = path;
                    _cachedWrite = write;
                    return _cachedImage;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void DrawPass(
            Graphics g,
            float cx,
            float cy,
            CrosshairSettings s,
            float scale,
            bool outlinePass,
            Color overrideColor,
            float extraWidth)
        {
            float r = Math.Max(1.5f, s.Size * scale / 2f);
            float mainWidth = Math.Max(1f, s.Thickness * scale);
            float outlineWidth = s.Outline ? Math.Max(1f, s.OutlineWidth * scale) : 0f;
            float width = outlinePass ? mainWidth + outlineWidth * 2f : mainWidth;
            width += extraWidth;
            Color color = overrideColor.IsEmpty
                ? (outlinePass ? Color.FromArgb(220, 2, 5, 8) : s.Color)
                : overrideColor;
            float gap = Math.Min(s.Gap * scale, r * 0.72f);
            float extraRadius = extraWidth / 2f;

            using (Pen pen = new Pen(color, width))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = s.RoundCaps ? LineCap.Round : LineCap.Flat;
                pen.EndCap = s.RoundCaps ? LineCap.Round : LineCap.Flat;
                pen.LineJoin = LineJoin.Miter;
                pen.MiterLimit = 3f;

                switch (s.Style)
                {
                    case CrosshairStyle.Dot:
                        DrawCircle(g, brush, cx, cy, r,
                            (outlinePass ? outlineWidth : 0f) + extraRadius);
                        break;

                    case CrosshairStyle.Cross:
                        g.DrawLine(pen, cx - gap, cy, cx - r, cy);
                        g.DrawLine(pen, cx + gap, cy, cx + r, cy);
                        g.DrawLine(pen, cx, cy - gap, cx, cy - r);
                        g.DrawLine(pen, cx, cy + gap, cx, cy + r);
                        break;

                    case CrosshairStyle.TShape:
                        g.DrawLine(pen, cx - gap, cy, cx - r, cy);
                        g.DrawLine(pen, cx + gap, cy, cx + r, cy);
                        g.DrawLine(pen, cx, cy + gap, cx, cy + r);
                        break;

                    case CrosshairStyle.XShape:
                    {
                        float start = gap * Diagonal;
                        float end = r * Diagonal;
                        g.DrawLine(pen, cx - start, cy - start, cx - end, cy - end);
                        g.DrawLine(pen, cx + start, cy - start, cx + end, cy - end);
                        g.DrawLine(pen, cx - start, cy + start, cx - end, cy + end);
                        g.DrawLine(pen, cx + start, cy + start, cx + end, cy + end);
                        break;
                    }

                    case CrosshairStyle.Circle:
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                        break;

                    case CrosshairStyle.Diamond:
                    {
                        PointF[] points = new PointF[]
                        {
                            new PointF(cx, cy - r),
                            new PointF(cx + r, cy),
                            new PointF(cx, cy + r),
                            new PointF(cx - r, cy)
                        };
                        g.DrawPolygon(pen, points);
                        break;
                    }

                    case CrosshairStyle.Chevron:
                        g.DrawLine(pen, cx - r, cy - r * 0.72f, cx, cy);
                        g.DrawLine(pen, cx, cy, cx + r, cy - r * 0.72f);
                        break;

                    case CrosshairStyle.Brackets:
                    {
                        float arm = Math.Max(3f * scale, r * 0.55f);
                        float left = cx - r;
                        float right = cx + r;
                        float top = cy - r;
                        float bottom = cy + r;
                        g.DrawLine(pen, left, top, left + arm, top);
                        g.DrawLine(pen, left, top, left, top + arm);
                        g.DrawLine(pen, right, top, right - arm, top);
                        g.DrawLine(pen, right, top, right, top + arm);
                        g.DrawLine(pen, left, bottom, left + arm, bottom);
                        g.DrawLine(pen, left, bottom, left, bottom - arm);
                        g.DrawLine(pen, right, bottom, right - arm, bottom);
                        g.DrawLine(pen, right, bottom, right, bottom - arm);
                        break;
                    }

                    case CrosshairStyle.FourDots:
                    {
                        float offset = Math.Max(2f * scale, r * 0.62f);
                        float dotRadius = Math.Max(1f * scale, mainWidth * 0.55f);
                        if (outlinePass) dotRadius += outlineWidth;
                        dotRadius += extraRadius;
                        DrawFilledCircle(g, brush, cx - offset, cy - offset, dotRadius);
                        DrawFilledCircle(g, brush, cx + offset, cy - offset, dotRadius);
                        DrawFilledCircle(g, brush, cx - offset, cy + offset, dotRadius);
                        DrawFilledCircle(g, brush, cx + offset, cy + offset, dotRadius);
                        break;
                    }

                    case CrosshairStyle.Square:
                        g.DrawRectangle(pen, cx - r, cy - r, r * 2f, r * 2f);
                        break;

                    case CrosshairStyle.CrossCircle:
                    {
                        float inner = r * 0.68f;
                        g.DrawLine(pen, cx - gap, cy, cx - inner, cy);
                        g.DrawLine(pen, cx + gap, cy, cx + inner, cy);
                        g.DrawLine(pen, cx, cy - gap, cx, cy - inner);
                        g.DrawLine(pen, cx, cy + gap, cx, cy + inner);
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                        break;
                    }

                    case CrosshairStyle.Triangle:
                    {
                        PointF[] points = new PointF[]
                        {
                            new PointF(cx, cy - r),
                            new PointF(cx + r * 0.9f, cy + r * 0.62f),
                            new PointF(cx - r * 0.9f, cy + r * 0.62f)
                        };
                        g.DrawPolygon(pen, points);
                        break;
                    }

                    case CrosshairStyle.Hexagon:
                    {
                        PointF[] points = new PointF[6];
                        for (int i = 0; i < 6; i++)
                        {
                            double a = Math.PI / 180.0 * (60.0 * i - 90.0);
                            points[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
                        }
                        g.DrawPolygon(pen, points);
                        break;
                    }

                    case CrosshairStyle.Star:
                    {
                        float body = r + (outlinePass ? outlineWidth * 0.5f : 0f) + extraRadius;
                        float inner = body * 0.36f;
                        PointF[] points = new PointF[8];
                        for (int i = 0; i < 8; i++)
                        {
                            double a = Math.PI / 180.0 * (45.0 * i - 90.0);
                            float radius = (i % 2 == 0) ? body : inner;
                            points[i] = new PointF(cx + (float)Math.Cos(a) * radius, cy + (float)Math.Sin(a) * radius);
                        }
                        g.FillPolygon(brush, points);
                        break;
                    }

                    case CrosshairStyle.Aperture:
                    {
                        float ring = r * 0.74f;
                        g.DrawEllipse(pen, cx - ring, cy - ring, ring * 2f, ring * 2f);
                        float arm = Math.Max(2f * scale, r * 0.28f);
                        g.DrawLine(pen, cx - ring - arm, cy, cx - ring, cy);
                        g.DrawLine(pen, cx + ring, cy, cx + ring + arm, cy);
                        g.DrawLine(pen, cx, cy - ring - arm, cx, cy - ring);
                        g.DrawLine(pen, cx, cy + ring, cx, cy + ring + arm);
                        break;
                    }

                    case CrosshairStyle.Ticks:
                    {
                        float from = r * 0.6f;
                        g.DrawLine(pen, cx - r, cy, cx - from, cy);
                        g.DrawLine(pen, cx + from, cy, cx + r, cy);
                        g.DrawLine(pen, cx, cy - r, cx, cy - from);
                        g.DrawLine(pen, cx, cy + from, cx, cy + r);
                        break;
                    }

                    case CrosshairStyle.DoubleArc:
                    {
                        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 205f, 130f);
                        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 25f, 130f);
                        break;
                    }

                    case CrosshairStyle.SideBrackets:
                    {
                        float half = r * 0.92f;
                        g.DrawLine(pen, cx - r, cy - half, cx - r, cy + half);
                        g.DrawLine(pen, cx + r, cy - half, cx + r, cy + half);
                        break;
                    }
                }

                if (s.ShowDot && s.Style != CrosshairStyle.Dot)
                {
                    float dotRadius = Math.Max(1.1f * scale, s.DotSize * scale * 0.5f);
                    if (outlinePass) dotRadius += outlineWidth;
                    dotRadius += extraRadius;
                    DrawFilledCircle(g, brush, cx, cy, dotRadius);
                }
            }
        }

        private static void DrawCircle(Graphics g, SolidBrush brush, float cx, float cy, float radius, float extraRadius)
        {
            DrawFilledCircle(g, brush, cx, cy, radius + extraRadius);
        }

        private static void DrawFilledCircle(Graphics g, SolidBrush brush, float cx, float cy, float radius)
        {
            if (radius <= 0f) return;
            g.FillEllipse(brush, cx - radius, cy - radius, radius * 2f, radius * 2f);
        }
    }
}
