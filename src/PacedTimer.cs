using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Точный таймер анимаций.
    /// Обычный WinForms Timer шлёт WM_TIMER, а система генерирует WM_TIMER
    /// только когда очередь сообщений пуста: во время движения мыши и активной
    /// перерисовки тики «голодают», и анимация дёргается — это и есть рывки
    /// вместо 60 FPS. PacedTimer использует мультимедийный timeSetEvent
    /// (разрешение 1 мс) и доставляет тики обычным сообщением очереди,
    /// которое обрабатывается всегда, независимо от загрузки.
    /// </summary>
    internal sealed class PacedTimer : IDisposable
    {
        public event EventHandler Tick;

        /// <summary>Шаг тика в миллисекундах. 16 мс ≈ 60 FPS.</summary>
        public int Interval = 16;

        private uint _id;
        private TimeProc _proc;

        [DllImport("winmm.dll")]
        private static extern uint timeSetEvent(uint delayMs, uint resolutionMs, TimeProc proc, IntPtr user, uint flags);

        [DllImport("winmm.dll")]
        private static extern uint timeKillEvent(uint id);

        private delegate void TimeProc(uint id, uint msg, IntPtr user, IntPtr dw1, IntPtr dw2);

        public bool Enabled { get { return _id != 0 || (_fallback != null && _fallback.Enabled); } }

        private Timer _fallback; // запасной WinForms-таймер, если timeSetEvent недоступен

        private void StartFallback()
        {
            if (_fallback == null)
            {
                _fallback = new Timer();
                _fallback.Interval = Math.Max(1, Interval);
                _fallback.Tick += delegate { if (Tick != null) Tick(this, EventArgs.Empty); };
            }
            _fallback.Start();
        }

        public void Start()
        {
            if (_fallback != null) { _fallback.Start(); return; }
            if (_id != 0) return;
            Router.Init();
            _proc = OnNativeTick;
            _id = timeSetEvent((uint)Math.Max(1, Interval), 1, _proc, IntPtr.Zero, 1 /* TIME_PERIODIC */);
            if (_id != 0)
                Router.Register(_id, this);
            else
                StartFallback(); // мультимедийный таймер недоступен — не оставляем UI без анимаций
        }

        public void Stop()
        {
            if (_fallback != null) { _fallback.Stop(); return; }
            if (_id == 0) return;
            uint id = _id;
            _id = 0;
            timeKillEvent(id);
            Router.Remove(id);
        }

        public void Dispose()
        {
            Stop();
            if (_fallback != null) { _fallback.Dispose(); _fallback = null; }
        }

        private void OnNativeTick(uint id, uint msg, IntPtr user, IntPtr w, IntPtr l)
        {
            if (_id != id) return; // уже остановлен: калбэк мог остаться в полёте
            Router.Post(id);
        }

        /// <summary>Скрытое message-only окно маршрутизирует тики на UI-поток.</summary>
        private static class Router
        {
            private const int WmTick = 0x8000; // WM_APP

            private static IntPtr _hwnd;
            private static WndProcDelegate _procDelegate;
            private static readonly Dictionary<uint, PacedTimer> Active = new Dictionary<uint, PacedTimer>();

            private delegate IntPtr WndProcDelegate(IntPtr hWnd, int msg, IntPtr w, IntPtr l);

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct WndClass
            {
                public uint Style;
                public IntPtr WndProc;
                public int ClsExtra;
                public int WndExtra;
                public IntPtr Instance;
                public IntPtr Icon;
                public IntPtr Cursor;
                public IntPtr Brush;
                public string Menu;
                public string Name;
            }

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern ushort RegisterClassW(ref WndClass wc);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr CreateWindowExW(int exStyle, string cls, string name, int style,
                int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

            [DllImport("user32.dll")]
            private static extern IntPtr DefWindowProcW(IntPtr h, int m, IntPtr w, IntPtr l);

            [DllImport("user32.dll")]
            private static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

            [DllImport("kernel32.dll")]
            private static extern IntPtr GetModuleHandleW(string name);

            public static void Init()
            {
                if (_hwnd != IntPtr.Zero) return;
                _procDelegate = Route;
                WndClass wc = new WndClass();
                wc.WndProc = Marshal.GetFunctionPointerForDelegate(_procDelegate);
                wc.Instance = GetModuleHandleW(null);
                wc.Name = "GameHelperPacedRouter";
                RegisterClassW(ref wc);
                // HWND_MESSAGE = (IntPtr)(-3): message-only окно, не видно нигде.
                _hwnd = CreateWindowExW(0, wc.Name, "", 0, 0, 0, 0, 0,
                    (IntPtr)(-3), IntPtr.Zero, wc.Instance, IntPtr.Zero);
            }

            private static IntPtr Route(IntPtr hWnd, int msg, IntPtr w, IntPtr l)
            {
                if (msg == WmTick && l != IntPtr.Zero)
                {
                    PacedTimer timer;
                    bool found;
                    lock (Active) found = Active.TryGetValue((uint)l.ToInt64(), out timer);
                    if (found && timer != null && timer.Tick != null) timer.Tick(timer, EventArgs.Empty);
                    return IntPtr.Zero;
                }
                return DefWindowProcW(hWnd, msg, w, l);
            }

            public static void Register(uint id, PacedTimer timer)
            {
                lock (Active) Active[id] = timer;
            }

            public static void Remove(uint id)
            {
                lock (Active) Active.Remove(id);
            }

            public static void Post(uint id)
            {
                if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, WmTick, IntPtr.Zero, (IntPtr)id);
            }
        }
    }
}
