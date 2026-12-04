using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Свет, тянущийся за курсором по всему окну: хвост из недавних точек.
    /// Точки пишутся в экранных координатах (главная форма, 50 кадров/с),
    /// каждая поверхность — фон страниц, сайдбар, шапка, футер — рисует
    /// хвост у себя, поэтому свет проходит и сквозь стеклянные карточки.
    /// </summary>
    internal static class CursorLight
    {
        private sealed class TrailPoint
        {
            public int X, Y, T;
        }

        private static readonly List<TrailPoint> Points = new List<TrailPoint>(40);
        private const int LifeMs = 300;

        public static void Record(Point screen)
        {
            int now = Environment.TickCount;
            Points.Add(new TrailPoint { X = screen.X, Y = screen.Y, T = now });
            for (int i = Points.Count - 1; i >= 0; i--)
            {
                if (now - Points[i].T > LifeMs) Points.RemoveAt(i);
            }
            if (Points.Count > 24) Points.RemoveRange(0, Points.Count - 24);
        }

        /// <summary>Прямоугольник хвоста в локальных координатах контрола — для Invalidate.</summary>
        public static Rectangle DirtyRect(Control c, float radius)
        {
            int now = Environment.TickCount;
            Rectangle r = Rectangle.Empty;
            for (int i = 0; i < Points.Count; i++)
            {
                if (now - Points[i].T > LifeMs) continue;
                Point lp;
                try { lp = c.PointToClient(new Point(Points[i].X, Points[i].Y)); }
                catch { return Rectangle.Empty; }
                Rectangle one = new Rectangle(lp.X - (int)radius - 2, lp.Y - (int)radius - 2, (int)radius * 2 + 4, (int)radius * 2 + 4);
                r = r.IsEmpty ? one : Rectangle.Union(r, one);
            }
            return r;
        }

        /// <summary>
        /// Рисует хвост и ядро света. coreAlpha/кadr — яркость точки под курсором,
        /// tailAlpha/хвост — гаснущие следы. Цвет подбирается под тему.
        /// </summary>
        public static void Draw(Graphics g, Control c, int coreAlpha, float coreRadius, int tailAlpha, float tailRadius)
        {
            int now = Environment.TickCount;
            Color tint = Theme.IsLight ? Color.FromArgb(255, 120, 130, 145) : Color.White;
            for (int i = 0; i < Points.Count; i++)
            {
                int ageMs = now - Points[i].T;
                if (ageMs > LifeMs) continue;
                float age = 1f - ageMs / (float)LifeMs; // 1 = свежая точка
                Point lp;
                try { lp = c.PointToClient(new Point(Points[i].X, Points[i].Y)); }
                catch { return; }
                bool fresh = i == Points.Count - 1;
                float rad = fresh ? coreRadius : tailRadius * (0.45f + 0.55f * age);
                int alpha = fresh ? coreAlpha : (int)(tailAlpha * age * age);
                if (alpha <= 2 || rad < 2f) continue;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(lp.X - rad, lp.Y - rad, rad * 2f, rad * 2f);
                    using (PathGradientBrush br = new PathGradientBrush(gp))
                    {
                        br.CenterColor = Color.FromArgb(alpha, tint);
                        br.SurroundColors = new Color[] { Color.FromArgb(0, tint) };
                        br.FocusScales = new PointF(0.4f, 0.4f);
                        g.FillPath(br, gp);
                    }
                }
            }
        }
    }
}
