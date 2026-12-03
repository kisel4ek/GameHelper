using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class OverlayForm : Form
    {
        private CrosshairSettings _settings;
        private AppPreferences _prefs;
        private readonly Timer _refreshTimer;
        private readonly Timer _tickTimer;
        private readonly Timer _displayTimer;
        private bool _dirty;

        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public OverlayForm(CrosshairSettings settings, AppPreferences prefs)
        {
            _settings = settings.Copy();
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
            Size = new Size(320, 320);
            UpdateBoundsOnly();

            _refreshTimer = new Timer();
            _refreshTimer.Interval = 45;
            _refreshTimer.Tick += delegate
            {
                _refreshTimer.Stop();
                _dirty = false;
                UpdateBoundsAndBitmap(true);
            };

            _tickTimer = new Timer();
            _tickTimer.Interval = 850;
            _tickTimer.Tick += delegate { TickOverlay(); };

            // После смены разрешения Windows не всегда успевает обновить
            // Screen.Bounds к моменту WM_DISPLAYCHANGE. Повторяем пересчёт
            // с небольшой задержкой, чтобы центр не «уезжал».
            _displayTimer = new Timer();
            _displayTimer.Interval = 300;
            _displayTimer.Tick += delegate
            {
                _displayTimer.Stop();
                if (!IsDisposed && IsHandleCreated) UpdateBoundsAndBitmap(true);
            };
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

        public void ApplySettings(CrosshairSettings settings, AppPreferences prefs)
        {
            _settings = settings.Copy();
            _prefs = prefs.Copy();
            _dirty = true;
            if (!IsHandleCreated)
            {
                UpdateBoundsOnly();
                return;
            }
            _refreshTimer.Stop();
            _refreshTimer.Start();
        }

        public void RefreshOverlay()
        {
            _refreshTimer.Stop();
            UpdateBoundsAndBitmap(true);
        }

        protected override void OnShown(EventArgs e)
        {
            UpdateBoundsAndBitmap(true);
            _tickTimer.Start();
            base.OnShown(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                if (IsHandleCreated) _tickTimer.Start();
            }
            else
            {
                _refreshTimer.Stop();
                _tickTimer.Stop();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Окно рисуется через UpdateLayeredWindow: настоящая попиксельная прозрачность.
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DISPLAYCHANGE)
            {
                UpdateBoundsAndBitmap(true);
                _displayTimer.Stop();
                _displayTimer.Start();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _refreshTimer.Stop();
            _tickTimer.Stop();
            _displayTimer.Stop();
            _refreshTimer.Dispose();
            _tickTimer.Dispose();
            _displayTimer.Dispose();
            base.OnFormClosing(e);
        }

        private void TickOverlay()
        {
            if (!Visible || _prefs == null) return;
            if (_prefs.KeepOnTop)
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }

            // Проверяем геометрию во всех режимах: после смены разрешения
            // компактное окно тоже должно переехать в новый центр экрана.
            Rectangle next = ComputeBounds();
            if (next != Bounds)
            {
                UpdateBoundsAndBitmap(true);
            }
        }

        private void UpdateBoundsOnly()
        {
            Rectangle bounds = ComputeBounds();
            if (Bounds != bounds) Bounds = bounds;
        }

        private void UpdateBoundsAndBitmap(bool redraw)
        {
            Rectangle bounds = ComputeBounds();
            bool changed = Bounds != bounds;
            if (changed) Bounds = bounds;
            if (changed || redraw || _dirty)
            {
                _dirty = false;
                UpdateLayeredBitmap();
            }
        }

        private Rectangle ComputeBounds()
        {
            Screen screen = GetScreen();
            Rectangle target = screen.Bounds;
            if (_prefs.AnchorToGameWindow)
            {
                Rectangle game;
                if (TryGetGameClientRect(screen, out game)) target = game;
            }

            bool fullscreen = _prefs.Mode == OverlayMode.Fullscreen ||
                (_prefs.Mode == OverlayMode.Auto && IsForegroundFullscreen(screen));
            if (fullscreen) return target;

            const int side = 320;
            return new Rectangle(
                target.Left + (target.Width - side) / 2,
                target.Top + (target.Height - side) / 2,
                side,
                side);
        }

        private bool TryGetGameClientRect(Screen screen, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return false;

            StringBuilder cls = new StringBuilder(64);
            GetClassName(hwnd, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" ||
                name == "Shell_SecondaryTrayWnd") return false;

            RECT client;
            if (!GetClientRect(hwnd, out client)) return false;
            POINT topLeft = new POINT(client.Left, client.Top);
            POINT bottomRight = new POINT(client.Right, client.Bottom);
            if (!ClientToScreen(hwnd, ref topLeft)) return false;
            if (!ClientToScreen(hwnd, ref bottomRight)) return false;

            rect = Rectangle.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            if (rect.Width < 80 || rect.Height < 80) return false;
            if (!rect.IntersectsWith(screen.Bounds)) return false;
            return true;
        }

        private Screen GetScreen()
        {
            Screen[] screens = Screen.AllScreens;
            if (screens == null || screens.Length == 0) return Screen.PrimaryScreen;
            int index = Math.Max(0, Math.Min(screens.Length - 1, _prefs.MonitorIndex));
            return screens[index];
        }

        private static bool IsForegroundFullscreen(Screen screen)
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return false;
            if (!IsWindowVisible(hwnd)) return false;

            StringBuilder cls = new StringBuilder(64);
            GetClassName(hwnd, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd") return false;

            RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            Rectangle b = screen.Bounds;
            return r.Left <= b.Left + 10 &&
                   r.Top <= b.Top + 10 &&
                   r.Right >= b.Right - 10 &&
                   r.Bottom >= b.Bottom - 10;
        }

        private void UpdateLayeredBitmap()
        {
            using (Bitmap bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    float cx = Width / 2f + _prefs.OffsetX;
                    float cy = Height / 2f + _prefs.OffsetY;
                    CrosshairRenderer.Draw(g, cx, cy, _settings, 1f);
                }

                Premultiply(bitmap, _settings.Opacity);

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
                }
                finally
                {
                    if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                    if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }
        }

        private static void Premultiply(Bitmap bitmap, int opacity)
        {
            Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                int bytesCount = stride * bitmap.Height;
                byte[] pixels = new byte[bytesCount];
                Marshal.Copy(data.Scan0, pixels, 0, bytesCount);
                int alphaScale = Math.Max(0, Math.Min(100, opacity));
                for (int y = 0; y < bitmap.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        int i = row + x * 4;
                        int a = pixels[i + 3];
                        if (a == 0)
                        {
                            pixels[i] = 0;
                            pixels[i + 1] = 0;
                            pixels[i + 2] = 0;
                            continue;
                        }
                        int effective = a * alphaScale / 100;
                        pixels[i] = (byte)(pixels[i] * effective / 255);
                        pixels[i + 1] = (byte)(pixels[i + 1] * effective / 255);
                        pixels[i + 2] = (byte)(pixels[i + 2] * effective / 255);
                        pixels[i + 3] = (byte)effective;
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, bytesCount);
            }
            finally
            {
                bitmap.UnlockBits(data);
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

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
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
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, int uFlags);
    }
}
