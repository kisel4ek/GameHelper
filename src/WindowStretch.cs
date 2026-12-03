using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GameHelper
{
    internal static class WindowStretch
    {
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_CAPTION = 0x00C00000L;
        private const long WS_THICKFRAME = 0x00040000L;
        private const long WS_SYSMENU = 0x00080000L;
        private const long WS_MINIMIZEBOX = 0x00020000L;
        private const long WS_MAXIMIZEBOX = 0x00010000L;
        private const long WS_POPUP = 0x80000000L;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int SW_RESTORE = 9;

        private sealed class WindowState
        {
            public IntPtr Handle;
            public long Style;
            public long ExStyle;
            public NativeRect Rect;
        }

        private static readonly Dictionary<IntPtr, WindowState> Saved = new Dictionary<IntPtr, WindowState>();

        public static string StretchToMonitor(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return "Окно игры не найдено. Запустите игру и выберите её окно.";
            if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);

            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return "Не удалось определить монитор игры.";
            MonitorInfo info = new MonitorInfo();
            info.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetMonitorInfo(monitor, ref info)) return "Не удалось получить размер монитора.";

            WindowState state;
            if (!Saved.TryGetValue(hwnd, out state))
            {
                state = new WindowState();
                state.Handle = hwnd;
                state.Style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                state.ExStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                GetWindowRect(hwnd, out state.Rect);
                Saved[hwnd] = state;
            }

            long style = state.Style;
            style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
            style |= WS_POPUP;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));

            bool ok = SetWindowPos(
                hwnd,
                IntPtr.Zero,
                info.Monitor.Left,
                info.Monitor.Top,
                Math.Max(320, info.Monitor.Right - info.Monitor.Left),
                Math.Max(240, info.Monitor.Bottom - info.Monitor.Top),
                SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOZORDER);

            if (!ok) return "Windows не разрешила изменить окно. Попробуйте оконный или безрамочный режим в самой игре.";
            SetForegroundWindow(hwnd);
            return "Окно растянуто на " + (info.Monitor.Right - info.Monitor.Left) + " × " + (info.Monitor.Bottom - info.Monitor.Top) + " без смены разрешения Windows. Вернуть — кнопкой ниже.";
        }

        /// <summary>
        /// Подгоняет окно игры под выбранный размер без смены режима экрана:
        /// убирает рамку и ставит окно по центру монитора.
        /// </summary>
        public static string ApplySize(IntPtr hwnd, int width, int height)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return "Окно игры не найдено. Запустите игру и выберите её .exe.";
            if (width < 320 || height < 240) return "Слишком маленький размер окна.";
            if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);

            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return "Не удалось определить монитор игры.";
            MonitorInfo info = new MonitorInfo();
            info.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetMonitorInfo(monitor, ref info)) return "Не удалось получить размер монитора.";

            WindowState state;
            if (!Saved.TryGetValue(hwnd, out state))
            {
                state = new WindowState();
                state.Handle = hwnd;
                state.Style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                state.ExStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                GetWindowRect(hwnd, out state.Rect);
                Saved[hwnd] = state;
            }

            long style = state.Style;
            style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
            style |= WS_POPUP;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));

            int monWidth = info.Monitor.Right - info.Monitor.Left;
            int monHeight = info.Monitor.Bottom - info.Monitor.Top;
            int x = info.Monitor.Left + Math.Max(0, (monWidth - width) / 2);
            int y = info.Monitor.Top + Math.Max(0, (monHeight - height) / 2);

            bool ok = SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height,
                SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOZORDER);
            if (!ok) return "Windows не разрешила изменить окно. Попробуйте оконный режим в самой игре.";
            SetForegroundWindow(hwnd);
            return "Окно игры выставлено на " + width + " × " + height + " без смены режима Windows.";
        }

        public static string Restore(IntPtr hwnd)
        {
            WindowState state;
            if (hwnd == IntPtr.Zero || !Saved.TryGetValue(hwnd, out state)) return "Нет сохранённого окна. Сначала растяните игру.";
            if (!IsWindow(hwnd)) return "Окно игры уже закрыто.";

            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(state.Style));
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(state.ExStyle));
            bool ok = SetWindowPos(
                hwnd,
                IntPtr.Zero,
                state.Rect.Left,
                state.Rect.Top,
                Math.Max(1, state.Rect.Right - state.Rect.Left),
                Math.Max(1, state.Rect.Bottom - state.Rect.Top),
                SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOZORDER);
            if (!ok) return "Не удалось вернуть исходное окно.";
            Saved.Remove(hwnd);
            SetForegroundWindow(hwnd);
            return "Исходный размер и рамка окна восстановлены.";
        }

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
        {
            if (IntPtr.Size == 8) return GetWindowLongPtr64(hWnd, index);
            return new IntPtr(GetWindowLong32(hWnd, index));
        }

        private static void SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, index, value);
            else SetWindowLong32(hWnd, index, value.ToInt32());
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int command);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int index, int value);
    }
}
