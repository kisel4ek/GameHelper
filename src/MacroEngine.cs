using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class MacroEngine : IDisposable
    {
        private Thread _worker;
        private volatile bool _cancel;
        private volatile bool _running;
        private MacroConfig _config;

        public event EventHandler StateChanged;

        public bool IsRunning
        {
            get { return _running; }
        }

        public void Play(MacroConfig config)
        {
            if (config == null || _running) return;
            _config = config.Copy();
            _config.Sanitize();
            _cancel = false;
            _running = true;
            RaiseChanged();
            _worker = new Thread(Run);
            _worker.IsBackground = true;
            _worker.Name = "GameHelper macro";
            _worker.Start();
        }

        public void Stop()
        {
            _cancel = true;
        }

        private void Run()
        {
            try
            {
                Random random = new Random();
                int repeat = Math.Max(1, Math.Min(20, _config.Repeat));
                for (int pass = 0; pass < repeat && !_cancel; pass++)
                {
                    for (int i = 0; i < _config.Steps.Count; i++)
                    {
                        if (_cancel) break;
                        MacroStep step = _config.Steps[i];
                        SendStep(step);
                        int delay = step.DelayMs;
                        if (_config.RandomDelayMs > 0) delay += random.Next(0, _config.RandomDelayMs + 1);
                        if (delay > 0 && _cancel == false) Thread.Sleep(delay);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _running = false;
                RaiseChanged();
            }
        }

        private void RaiseChanged()
        {
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public static void SendStep(MacroStep step)
        {
            if (step == null) return;
            switch (step.Action)
            {
                case MacroAction.LeftClick:
                    SendMouse(MouseFlags.LeftDown);
                    SendMouse(MouseFlags.LeftUp);
                    break;
                case MacroAction.RightClick:
                    SendMouse(MouseFlags.RightDown);
                    SendMouse(MouseFlags.RightUp);
                    break;
                case MacroAction.MiddleClick:
                    SendMouse(MouseFlags.MiddleDown);
                    SendMouse(MouseFlags.MiddleUp);
                    break;
                case MacroAction.WheelUp:
                    SendWheel(120);
                    break;
                case MacroAction.WheelDown:
                    SendWheel(-120);
                    break;
                default:
                    SendGesture(step.Key);
                    break;
            }
        }

        public static string EncodeGesture(Keys key, bool ctrl, bool shift, bool alt)
        {
            string main = KeyName(key);
            if (main.Length == 0 || main == "ControlKey" || main == "Menu" || main == "ShiftKey") return "";
            List<string> parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(main);
            return string.Join("+", parts.ToArray());
        }

        private static string KeyName(Keys key)
        {
            switch (key)
            {
                case Keys.ControlKey:
                case Keys.LControlKey:
                case Keys.RControlKey:
                    return "ControlKey";
                case Keys.Menu:
                case Keys.LMenu:
                case Keys.RMenu:
                    return "Menu";
                case Keys.ShiftKey:
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                    return "ShiftKey";
                case Keys.Return: return "Enter";
                case Keys.Escape: return "Escape";
                case Keys.Space: return "Space";
                case Keys.Back: return "Backspace";
                case Keys.Delete: return "Delete";
                case Keys.Insert: return "Insert";
                case Keys.Oemtilde: return "Oemtilde";
                case Keys.Oemplus: return "Oemplus";
                case Keys.OemMinus: return "OemMinus";
                default:
                    return key.ToString();
            }
        }

        public static string KeyLabel(string gesture)
        {
            if (string.IsNullOrEmpty(gesture)) return "—";
            return gesture.Replace("ControlKey", "Ctrl").Replace("Menu", "Alt").Replace("ShiftKey", "Shift");
        }

        private static void SendGesture(string gesture)
        {
            if (string.IsNullOrEmpty(gesture)) return;
            string[] parts = gesture.Split('+');
            List<ushort> mods = new List<ushort>();
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string m = parts[i].Trim().ToUpperInvariant();
                if (m == "CTRL" || m == "CONTROL") mods.Add(0x11);
                else if (m == "ALT" || m == "MENU") mods.Add(0x12);
                else if (m == "SHIFT") mods.Add(0x10);
                else if (m == "WIN" || m == "LWIN") mods.Add(0x5B);
            }
            string main = parts[parts.Length - 1].Trim();
            ushort vk = ToVirtualKey(main);
            if (vk == 0) return;
            for (int i = 0; i < mods.Count; i++) SendKey(mods[i], false);
            SendKey(vk, false);
            Thread.Sleep(14);
            SendKey(vk, true);
            for (int i = mods.Count - 1; i >= 0; i--) SendKey(mods[i], true);
        }

        private static ushort ToVirtualKey(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            string t = text.Trim();
            string upper = t.ToUpperInvariant();
            if (upper == "CTRL" || upper == "CONTROL") return 0x11;
            if (upper == "ALT" || upper == "MENU") return 0x12;
            if (upper == "SHIFT") return 0x10;
            if (upper == "WIN" || upper == "LWIN") return 0x5B;
            if (upper == "ENTER" || upper == "RETURN") return 0x0D;
            if (upper == "ESC" || upper == "ESCAPE") return 0x1B;
            if (upper == "SPACE") return 0x20;
            if (upper == "TAB") return 0x09;
            if (upper == "BACKSPACE" || upper == "BACK") return 0x08;
            if (upper == "DELETE" || upper == "DEL") return 0x2E;
            if (upper == "INSERT" || upper == "INS") return 0x2D;
            if (upper == "UP") return 0x26;
            if (upper == "DOWN") return 0x28;
            if (upper == "LEFT") return 0x25;
            if (upper == "RIGHT") return 0x27;
            if (upper == "HOME") return 0x24;
            if (upper == "END") return 0x23;
            if (upper == "PAGEUP" || upper == "PGUP") return 0x21;
            if (upper == "PAGEDOWN" || upper == "PGDN") return 0x22;
            if (upper.StartsWith("F") && upper.Length <= 3)
            {
                int f;
                if (int.TryParse(upper.Substring(1), out f) && f >= 1 && f <= 24) return (ushort)(0x70 + f - 1);
            }
            if (upper.Length == 1)
            {
                char c = upper[0];
                if (c >= 'A' && c <= 'Z') return (ushort)c;
                if (c >= '0' && c <= '9') return (ushort)c;
            }
            try
            {
                Keys key = (Keys)Enum.Parse(typeof(Keys), t, true);
                int vk = (int)key;
                if (vk > 0 && vk < 256) return (ushort)vk;
            }
            catch
            {
            }
            return 0;
        }

        private static void SendKey(ushort vk, bool up)
        {
            INPUT input = new INPUT();
            input.type = 1u;

            // Games and DirectInput often read hardware scan codes, not virtual-key
            // messages. Send the scan code when Windows can map it; otherwise fall
            // back to the virtual key so normal desktop apps keep working.
            uint scan = MapVirtualKey(vk, 0);
            if (scan != 0)
            {
                input.U.ki.wVk = 0;
                input.U.ki.wScan = (ushort)scan;
                input.U.ki.dwFlags = 0x0008u | (up ? 0x0002u : 0u);
                if (IsExtendedKey(vk)) input.U.ki.dwFlags |= 0x0001u;
            }
            else
            {
                input.U.ki.wVk = vk;
                input.U.ki.wScan = 0;
                input.U.ki.dwFlags = up ? 0x0002u : 0u;
            }
            input.U.ki.time = 0;
            input.U.ki.dwExtraInfo = UIntPtr.Zero;
            INPUT[] data = new INPUT[] { input };
            SendInput(1, data, Marshal.SizeOf(typeof(INPUT)));
        }

        private static bool IsExtendedKey(ushort vk)
        {
            return vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28 ||
                   vk == 0x24 || vk == 0x23 || vk == 0x21 || vk == 0x22 ||
                   vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C ||
                   vk == 0x90 || vk == 0x91;
        }

        private static void SendMouse(uint flag)
        {
            INPUT input = new INPUT();
            input.type = 0;
            input.U.mi.dx = 0;
            input.U.mi.dy = 0;
            input.U.mi.mouseData = 0;
            input.U.mi.dwFlags = flag;
            input.U.mi.time = 0;
            input.U.mi.dwExtraInfo = UIntPtr.Zero;
            INPUT[] data = new INPUT[] { input };
            SendInput(1, data, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendWheel(int delta)
        {
            INPUT input = new INPUT();
            input.type = 0;
            input.U.mi.mouseData = (uint)delta;
            input.U.mi.dwFlags = 0x0800;
            INPUT[] data = new INPUT[] { input };
            SendInput(1, data, Marshal.SizeOf(typeof(INPUT)));
        }

        public void Dispose()
        {
            Stop();
            Thread t = _worker;
            if (t != null && t.IsAlive) t.Join(800);
        }

        private static class MouseFlags
        {
            public const uint LeftDown = 0x0002;
            public const uint LeftUp = 0x0004;
            public const uint RightDown = 0x0008;
            public const uint RightUp = 0x0010;
            public const uint MiddleDown = 0x0020;
            public const uint MiddleUp = 0x0040;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);
    }

    internal sealed class GlobalMouseHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_XBUTTONDOWN = 0x020B;
        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        private readonly HookProc _proc;
        private IntPtr _hook = IntPtr.Zero;

        public event Action<int> ExtraButtonPressed;

        public GlobalMouseHook()
        {
            _proc = Callback;
        }

        public bool Start()
        {
            if (_hook != IntPtr.Zero) return true;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            return _hook != IntPtr.Zero;
        }

        public void Stop()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && wParam.ToInt32() == WM_XBUTTONDOWN)
            {
                MSLLHOOKSTRUCT data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                int button = (int)((data.mouseData >> 16) & 0xFFFF);
                Action<int> h = ExtraButtonPressed;
                if (h != null) h(button);
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            Stop();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
    }
}
