using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameHelper
{
    /// <summary>
    /// Честный FPS без внедрения в игру: смотрим на экран в центре активного окна
    /// и считаем, сколько раз картинка реально сменилась. Так видно ровно то,
    /// что игрок видит глазами — presented frames, а не внутренний счётчик движка.
    /// </summary>
    internal sealed class FrameProbe : IDisposable
    {
        private const int SRCCOPY = 0x00CC0020;
        private const int DIB_RGB_COLORS = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER Header;
            public uint Color;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr dst, int x, int y, int width, int height, IntPtr src, int srcX, int srcY, uint rop);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        private Thread _thread;
        private volatile bool _stop;
        private volatile bool _enabled = true;
        private volatile int _fps;

        // Ресурсы потока: создаются один раз и живут до остановки.
        private IntPtr _screenDc;
        private IntPtr _memoryDc;
        private IntPtr _bitmap;
        private IntPtr _oldBitmap;
        private IntPtr _bits;
        private int _size;
        private byte[] _frame;
        private readonly int[] _rects = new int[6];
        private int _hash;
        private int _lastHash = -1;

        public int Fps
        {
            get { return _fps; }
        }

        public bool Enabled
        {
            get { return _enabled; }
            set { _enabled = value; }
        }

        public void Start()
        {
            if (_thread != null && _thread.IsAlive) return;
            _stop = false;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "GameHelper frames";
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
        }

        private void Loop()
        {
            Stopwatch clock = Stopwatch.StartNew();
            int frames = 0;
            long windowTick = 0;
            int regionSize = 0;

            while (!_stop)
            {
                if (!_enabled)
                {
                    Thread.Sleep(250);
                    continue;
                }

                if (clock.ElapsedMilliseconds - windowTick > 900 || regionSize == 0)
                {
                    windowTick = clock.ElapsedMilliseconds;
                    RECT rect;
                    IntPtr target = GetForegroundWindow();
                    if (target == IntPtr.Zero || IsIconic(target) || !GetWindowRect(target, out rect)) regionSize = 0;
                    else
                    {
                        int width = rect.Right - rect.Left;
                        int height = rect.Bottom - rect.Top;
                        regionSize = Math.Min(44, Math.Min(width, height) / 6);
                        if (regionSize < 12) regionSize = 0;
                        else
                        {
                            int cx = rect.Left + (width - regionSize) / 2;
                            _rects[0] = cx;
                            _rects[1] = rect.Top + height / 5;
                            _rects[2] = cx;
                            _rects[3] = rect.Top + height / 2 - regionSize / 2;
                            _rects[4] = cx;
                            _rects[5] = rect.Bottom - height / 5;
                            Prepare(regionSize);
                        }
                    }
                }

                if (regionSize == 0)
                {
                    _fps = 0;
                    frames = 0;
                    Thread.Sleep(200);
                    continue;
                }

                if (Sample(regionSize))
                {
                    if (_lastHash >= 0 && _hash != _lastHash) frames++;
                    _lastHash = _hash;
                }

                if (clock.ElapsedMilliseconds >= 500)
                {
                    int measured = (int)(frames * 1000L / Math.Max(1L, clock.ElapsedMilliseconds));
                    _fps = measured;
                    frames = 0;
                    clock.Reset();
                    clock.Start();
                    _lastHash = -1;
                }

                Thread.Sleep(5);
            }

            Release();
        }

        private void Prepare(int size)
        {
            if (_size == size && _bitmap != IntPtr.Zero) return;
            Release();

            _size = size;
            _frame = new byte[size * size * 4];
            _screenDc = GetDC(IntPtr.Zero);
            _memoryDc = CreateCompatibleDC(_screenDc);

            BITMAPINFO info = new BITMAPINFO();
            info.Header.Size = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            info.Header.Width = size;
            info.Header.Height = -size;
            info.Header.Planes = 1;
            info.Header.BitCount = 32;
            info.Header.Compression = 0;
            _bitmap = CreateDIBSection(_screenDc, ref info, DIB_RGB_COLORS, out _bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero) return;
            _oldBitmap = SelectObject(_memoryDc, _bitmap);
        }

        private bool Sample(int size)
        {
            if (_bitmap == IntPtr.Zero || _screenDc == IntPtr.Zero) return false;
            int hash = -2128831035;
            for (int r = 0; r < 3; r++)
            {
                int x = _rects[r * 2];
                int y = _rects[r * 2 + 1];
                if (!BitBlt(_memoryDc, 0, 0, size, size, _screenDc, x, y, SRCCOPY)) continue;
                Marshal.Copy(_bits, _frame, 0, _frame.Length);
                for (int i = 0; i < _frame.Length; i += 12) hash = (hash ^ _frame[i]) * 16777619;
            }
            _hash = hash;
            return true;
        }

        private void Release()
        {
            if (_oldBitmap != IntPtr.Zero && _memoryDc != IntPtr.Zero)
            {
                SelectObject(_memoryDc, _oldBitmap);
                _oldBitmap = IntPtr.Zero;
            }
            if (_bitmap != IntPtr.Zero)
            {
                DeleteObject(_bitmap);
                _bitmap = IntPtr.Zero;
            }
            if (_memoryDc != IntPtr.Zero)
            {
                DeleteDC(_memoryDc);
                _memoryDc = IntPtr.Zero;
            }
            if (_screenDc != IntPtr.Zero)
            {
                ReleaseDC(IntPtr.Zero, _screenDc);
                _screenDc = IntPtr.Zero;
            }
            _size = 0;
        }

        public void Dispose()
        {
            Stop();
            Thread thread = _thread;
            if (thread != null && thread.IsAlive) thread.Join(600);
            Release();
        }
    }
}
