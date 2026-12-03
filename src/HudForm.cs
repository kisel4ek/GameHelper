using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace GameHelper
{
    internal sealed class HudPingService : IDisposable
    {
        private const int History = 30;

        private Thread _thread;
        private volatile bool _stop;
        private volatile int _ms = -1;
        private volatile string _target = "";
        private volatile bool _tcp;
        private volatile bool _auto = true;
        private volatile string _host = "1.1.1.1";
        private readonly Queue<bool> _losses = new Queue<bool>();

        public int Milliseconds
        {
            get { return _ms; }
        }

        /// <summary>Адрес, до которого реально измеряется задержка.</summary>
        public string Target
        {
            get { return _target; }
        }

        /// <summary>ICMP закрыт — задержка снята по TCP-рукопожатию.</summary>
        public bool IsTcp
        {
            get { return _tcp; }
        }

        /// <summary>Потери за последние замеры, в процентах.</summary>
        public int Loss
        {
            get
            {
                lock (_losses)
                {
                    if (_losses.Count == 0) return 0;
                    int bad = 0;
                    foreach (bool lost in _losses) if (lost) bad++;
                    return bad * 100 / _losses.Count;
                }
            }
        }

        public void Start(string host, bool auto)
        {
            if (!string.IsNullOrEmpty(host)) _host = host;
            _auto = auto;
            if (_thread != null && _thread.IsAlive) return;
            _stop = false;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "GameHelper ping";
            _thread.Start();
        }

        public void SetTarget(string host, bool auto)
        {
            if (!string.IsNullOrEmpty(host)) _host = host;
            _auto = auto;
            _ms = -1;
            _target = "";
            lock (_losses) _losses.Clear();
        }

        public void Stop()
        {
            _stop = true;
        }

        private void Loop()
        {
            NetPeer peer = null;
            long peerTick = -100000;

            while (!_stop)
            {
                try
                {
                    int rtt = -1;
                    bool tcp = false;
                    if (_auto)
                    {
                        long now = Environment.TickCount;
                        if (peer == null || now - peerTick > 4000)
                        {
                            NetPeer found = NetProbe.FindGamePeer(0);
                            if (found != null) peer = found;
                            peerTick = now;
                        }
                        if (peer != null)
                        {
                            rtt = NetProbe.Icmp(peer.Address, 800);
                            if (rtt <= 0 && peer.Port > 0)
                            {
                                // ICMP бывает перехвачен провайдером и врёт «0 мс»:
                                // сверяемся с настоящим TCP-рукопожатием до сервера.
                                int check = NetProbe.Tcp(peer.Address, peer.Port, 700);
                                if (check > 2)
                                {
                                    rtt = check;
                                    tcp = true;
                                }
                            }
                            _target = peer.Address;
                        }
                        else
                        {
                            _target = "";
                        }
                    }
                    else
                    {
                        string host = _host;
                        rtt = NetProbe.Icmp(host, 1000);
                        if (rtt <= 0)
                        {
                            int port = 443;
                            int split = host.LastIndexOf(':');
                            if (split > 0)
                            {
                                int parsed;
                                if (int.TryParse(host.Substring(split + 1), out parsed) && parsed > 0 && parsed < 65536) port = parsed;
                                host = host.Substring(0, split);
                            }
                            rtt = NetProbe.Tcp(host, port, 1000);
                            tcp = rtt >= 0;
                        }
                        _target = host;
                    }

                    _tcp = tcp;
                    _ms = rtt;
                    if (!string.IsNullOrEmpty(_target))
                    {
                        lock (_losses)
                        {
                            _losses.Enqueue(rtt < 0);
                            while (_losses.Count > History) _losses.Dequeue();
                        }
                    }
                }
                catch
                {
                    _ms = -1;
                }
                for (int i = 0; i < 10 && !_stop; i++) Thread.Sleep(100);
            }
        }

        public void Dispose()
        {
            Stop();
            Thread t = _thread;
            if (t != null && t.IsAlive) t.Join(600);
        }
    }

    internal sealed class HudForm : Form
    {
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private AppPreferences _prefs;
        private readonly Timer _timer;
        private readonly Timer _displayTimer;
        private readonly HudPingService _ping = new HudPingService();
        private readonly FrameProbe _frames = new FrameProbe();
        private readonly Queue<int> _pingHistory = new Queue<int>();
        private int _cpuPercent;
        private int _ramPercent;

        public HudForm(AppPreferences prefs)
        {
            _prefs = prefs.Copy();
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            BackColor = Color.Black;
            Size = new Size(300, BaseHeight());

            _timer = new Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { OnTick(); };


            _displayTimer = new Timer();
            _displayTimer.Interval = 300;
            _displayTimer.Tick += delegate
            {
                _displayTimer.Stop();
                UpdatePlacement();
                Redraw();
            };

            _ping.Start(_prefs.HudPingHost, _prefs.HudPingAuto);
            _frames.Enabled = _prefs.HudShowFps;
            _frames.Start();
            UpdatePlacement();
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
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void Apply(AppPreferences prefs)
        {
            if (prefs == null) return;
            _prefs = prefs.Copy();
            _ping.SetTarget(_prefs.HudPingHost, _prefs.HudPingAuto);
            _frames.Enabled = _prefs.HudShowFps;
            _pingHistory.Clear();
            UpdatePlacement();
            if (IsHandleCreated && Visible) Redraw();
        }

        public void Redraw()
        {
            if (!IsHandleCreated) return;
            UpdateLayeredBitmap();
        }

        protected override void OnShown(EventArgs e)
        {
            UpdatePlacement();
            Redraw();
            _timer.Start();
            base.OnShown(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                _timer.Start();
                if (IsHandleCreated) Redraw();
            }
            else
            {
                _timer.Stop();
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x007E)
            {
                UpdatePlacement();
                Redraw();
                _displayTimer.Stop();
                _displayTimer.Start();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _timer.Stop();
            _displayTimer.Stop();
            _timer.Dispose();
            _displayTimer.Dispose();
            _ping.Dispose();
            _frames.Dispose();
            base.OnFormClosing(e);
        }

        private int BaseHeight()
        {
            int height = 92;
            if (_prefs.HudShowCpu || _prefs.HudShowRam) height += 28;
            if (_prefs.HudShowGraph) height += 54;
            return height;
        }

        private void OnTick()
        {
            if (_prefs.HudShowCpu) _cpuPercent = SystemMetrics.CpuPercent();
            if (_prefs.HudShowRam) _ramPercent = SystemMetrics.RamPercent();
            if (_prefs.HudShowGraph)
            {
                _pingHistory.Enqueue(_ping.Milliseconds);
                while (_pingHistory.Count > 30) _pingHistory.Dequeue();
            }
            UpdatePlacement();
            Redraw();
        }

        private void UpdatePlacement()
        {
            int scale = Math.Max(70, Math.Min(150, _prefs.HudScale));
            int w = 300 * scale / 100;
            int h = BaseHeight() * scale / 100;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int margin = 18;
            int x = area.Left + margin;
            int y = area.Top + margin;
            switch (_prefs.HudPosition)
            {
                case "top-right": x = area.Right - w - margin; break;
                case "bottom-left": y = area.Bottom - h - margin; break;
                case "bottom-right": x = area.Right - w - margin; y = area.Bottom - h - margin; break;
            }
            Bounds = new Rectangle(x, y, w, h);
        }

        private void UpdateLayeredBitmap()
        {
            if (Width <= 0 || Height <= 0) return;
            using (Bitmap bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    float scale = Width / 300f;
                    g.ScaleTransform(scale, scale);
                    DrawHud(g);
                }
                Premultiply(bitmap, _prefs.HudOpacity);
                PushLayered(bitmap);
            }
        }

        private void DrawHud(Graphics g)
        {
            Theme.Setup(g);
            float alpha = 238f;
            int bodyHeight = BaseHeight();
            RectangleF outer = new RectangleF(0.5f, 0.5f, 299f, bodyHeight - 1f);
            using (GraphicsPath path = Theme.RoundRect(outer, Theme.CardRadius))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)alpha, Theme.BgDeep)))
                {
                    g.FillPath(b, path);
                }
                using (Pen p = new Pen(Theme.Alpha(Theme.Accent, 65), 1f))
                {
                    g.DrawPath(p, path);
                }
            }

            RectangleF logo = new RectangleF(13f, 15f, 62f, 62f);
            using (GraphicsPath path = Theme.RoundRect(logo, Theme.ControlRadius))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(logo, Theme.AccentDark, Theme.SurfaceRaised, 45f))
                {
                    g.FillPath(b, path);
                }
                using (Pen p = new Pen(Theme.Alpha(Theme.Accent, 120), 1f))
                {
                    g.DrawPath(p, path);
                }
            }
            DrawLogo(g, 44f, 46f);

            Theme.DrawText(g, "GAMEHELPER", Theme.SmallBold, Theme.Accent, 88f, 20f);
            Theme.DrawText(g, "HUD  ·  " + Theme.CurrentName.ToUpperInvariant(), Theme.Tiny, Theme.Muted, 88f, 37f);

            float x = _prefs.HudShowFps && _prefs.HudShowPing ? 166f : (_prefs.HudShowPing ? 205f : 170f);
            if (_prefs.HudShowFps)
            {
                DrawMetric(g, x, "FPS", FpsText(), Theme.Text);
                x += 70f;
            }
            if (_prefs.HudShowPing)
            {
                DrawMetric(g, x, "PING", PingText(), Theme.Accent);
            }

            using (SolidBrush dot = new SolidBrush(Theme.Alpha(Theme.Accent, 190)))
            {
                g.FillEllipse(dot, 88f, 71f, 5f, 5f);
            }
            Theme.DrawTextRight(g, Theme.Fit(DetailText(), Theme.Tiny, 198f), Theme.Tiny, Theme.MutedDim, new RectangleF(96f, 64f, 196f, 15f));

            float rowY = 82f;
            if (_prefs.HudShowCpu)
            {
                Theme.DrawText(g, "CPU  " + _cpuPercent + "%", Theme.SmallBold, Theme.Text, 88f, rowY);
            }
            if (_prefs.HudShowRam)
            {
                Theme.DrawText(g, "RAM  " + _ramPercent + "%", Theme.SmallBold, Theme.Accent, _prefs.HudShowCpu ? 178f : 88f, rowY);
            }
            if (_prefs.HudShowGraph) DrawPingGraph(g, 92f + ((_prefs.HudShowCpu || _prefs.HudShowRam) ? 32f : 0f));
        }

        private void DrawPingGraph(Graphics g, float top)
        {
            RectangleF box = new RectangleF(10f, top, 279f, 46f);
            using (GraphicsPath path = Theme.RoundRect(box, Theme.ControlRadius))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, Theme.BgDeep)))
            {
                g.FillPath(b, path);
            }
            using (Pen grid = new Pen(Theme.Alpha(Theme.BorderSoft, 120), 1f))
            {
                g.DrawLine(grid, box.X + 4f, box.Y + 15f, box.Right - 4f, box.Y + 15f);
                g.DrawLine(grid, box.X + 4f, box.Y + 30f, box.Right - 4f, box.Y + 30f);
            }
            int count = _pingHistory.Count;
            if (count > 1)
            {
                int max = 50;
                foreach (int value in _pingHistory) if (value > max) max = value;
                PointF[] points = new PointF[count];
                int index = 0;
                foreach (int value in _pingHistory)
                {
                    float px = box.X + 5f + (box.Width - 10f) * index / (count - 1);
                    int safe = value < 0 ? 0 : Math.Min(value, max);
                    float py = box.Bottom - 4f - (box.Height - 8f) * safe / max;
                    points[index] = new PointF(px, py);
                    index++;
                }
                using (Pen line = new Pen(Theme.Accent, 1.6f)) g.DrawLines(line, points);
            }
            Theme.DrawText(g, "PING · " + (_ping.IsTcp ? "TCP" : "ICMP") + " · 30 с", Theme.Tiny, Theme.MutedDim, box.X + 7f, box.Y + 5f);
            Theme.DrawText(g, PingText(), Theme.Tiny, Theme.Muted, box.Right - 58f, box.Y + 5f);
        }

        private static void DrawMetric(Graphics g, float x, string label, string value, Color color)
        {
            Theme.DrawText(g, label, Theme.Tiny, Theme.Muted, x, 22f);
            using (Font f = new Font("Segoe UI Semibold", 19f, FontStyle.Bold, GraphicsUnit.Point))
            {
                Theme.DrawText(g, value, f, color, x, 36f);
            }
        }

        private string DetailText()
        {
            if (_prefs.HudShowPing)
            {
                string target = _ping.Target;
                if (!string.IsNullOrEmpty(target))
                {
                    int loss = _ping.Loss;
                    return target + (loss > 0 ? " · " + loss + "%" : "");
                }
            }
            if (_prefs.HudShowFps) return "кадры экрана";
            return "оверлей активен";
        }

        private string FpsText()
        {
            int fps = _frames.Fps;
            return fps > 0 ? fps.ToString() : "—";
        }

        private string PingText()
        {
            int ms = _ping.Milliseconds;
            if (ms < 0) return "—";
            return ms == 0 ? "<1 ms" : ms + " ms";
        }

        private static void DrawLogo(Graphics g, float cx, float cy)
        {
            using (Pen p = new Pen(Theme.AccentBright, 2.2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 16f, cy, cx - 6f, cy);
                g.DrawLine(p, cx + 6f, cy, cx + 16f, cy);
                g.DrawLine(p, cx, cy - 16f, cx, cy - 6f);
                g.DrawLine(p, cx, cy + 6f, cx, cy + 16f);
            }
            using (SolidBrush b = new SolidBrush(Theme.AccentBright))
            {
                g.FillEllipse(b, cx - 2.2f, cy - 2.2f, 4.4f, 4.4f);
            }
        }

        private void Premultiply(Bitmap bitmap, int opacity)
        {
            Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                int count = stride * bitmap.Height;
                byte[] pixels = new byte[count];
                Marshal.Copy(data.Scan0, pixels, 0, count);
                int alphaScale = Math.Max(0, Math.Min(100, opacity));
                for (int y = 0; y < bitmap.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        int i = row + x * 4;
                        int a = pixels[i + 3];
                        if (a == 0) { pixels[i] = 0; pixels[i + 1] = 0; pixels[i + 2] = 0; continue; }
                        int effective = a * alphaScale / 100;
                        pixels[i] = (byte)(pixels[i] * effective / 255);
                        pixels[i + 1] = (byte)(pixels[i + 1] * effective / 255);
                        pixels[i + 2] = (byte)(pixels[i + 2] * effective / 255);
                        pixels[i + 3] = (byte)effective;
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, count);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private void PushLayered(Bitmap bitmap)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);
                SIZE size = new SIZE(bitmap.Width, bitmap.Height);
                POINT source = new POINT(0, 0);
                POINT top = new POINT(Left, Top);
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = AC_SRC_ALPHA;
                UpdateLayeredWindow(Handle, screenDc, ref top, ref size, memDc, ref source, 0, ref blend, ULW_ALPHA);
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int Width;
            public int Height;
            public SIZE(int width, int height) { Width = width; Height = height; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hDc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hDc, IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd,
            IntPtr hdcDst,
            ref POINT pptDst,
            ref SIZE psize,
            IntPtr hdcSrc,
            ref POINT pprSrc,
            int crKey,
            ref BLENDFUNCTION pblend,
            int dwFlags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    }
}
