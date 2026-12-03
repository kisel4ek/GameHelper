using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GameHelper
{
    internal sealed class DisplayMode
    {
        public int Width;
        public int Height;
        public int Refresh;

        public DisplayMode(int width, int height, int refresh)
        {
            Width = width;
            Height = height;
            Refresh = refresh;
        }

        public float Aspect
        {
            get { return Height <= 0 ? 0f : Width / (float)Height; }
        }

        public string Label
        {
            get
            {
                if (Refresh > 0) return Width + " × " + Height + "  ·  " + Refresh + " Гц";
                return Width + " × " + Height;
            }
        }

        public string AspectLabel
        {
            get
            {
                if (Math.Abs(Aspect - 4f / 3f) < 0.02f) return "4:3";
                if (Math.Abs(Aspect - 16f / 9f) < 0.02f) return "16:9";
                if (Math.Abs(Aspect - 16f / 10f) < 0.02f) return "16:10";
                if (Math.Abs(Aspect - 21f / 9f) < 0.02f) return "21:9";
                return Aspect.ToString("0.00") + ":1";
            }
        }
    }

    internal static class DisplayManager
    {
        public const int ENUM_CURRENT_SETTINGS = -1;
        private const int DM_PELSWIDTH = 0x00080000;
        private const int DM_PELSHEIGHT = 0x00100000;
        private const int DM_DISPLAYFREQUENCY = 0x00400000;
        private const int CDS_UPDATEREGISTRY = 0x00000001;
        private const int DISP_CHANGE_SUCCESSFUL = 0;
        private const int DISP_CHANGE_RESTART = 1;

        public static DisplayMode GetCurrent()
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm)) return new DisplayMode(0, 0, 0);
            return new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
        }

        public static List<DisplayMode> GetModes()
        {
            List<DisplayMode> modes = new List<DisplayMode>();
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < 1500; i++)
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(null, i, ref dm)) break;
                string key = dm.dmPelsWidth + "x" + dm.dmPelsHeight + "@" + dm.dmDisplayFrequency;
                if (!seen.Add(key)) continue;
                modes.Add(new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
            }
            modes.Sort(delegate(DisplayMode a, DisplayMode b)
            {
                int c = b.Width.CompareTo(a.Width);
                if (c != 0) return c;
                c = b.Height.CompareTo(a.Height);
                if (c != 0) return c;
                return b.Refresh.CompareTo(a.Refresh);
            });
            return modes;
        }

        public static DisplayMode FindPreferred(float aspect, int targetHeight)
        {
            List<DisplayMode> modes = GetModes();
            DisplayMode best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < modes.Count; i++)
            {
                DisplayMode m = modes[i];
                if (Math.Abs(m.Aspect - aspect) > 0.035f) continue;
                if (m.Width < 640 || m.Height < 480) continue;
                float score = Math.Abs(m.Height - targetHeight) * 2f + Math.Abs(m.Width - targetHeight * aspect);
                if (m.Refresh > 0 && m.Refresh < 50) score += 20f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = m;
                }
            }
            return best;
        }

        public static bool HasExact(int width, int height, int refresh)
        {
            List<DisplayMode> modes = GetModes();
            for (int i = 0; i < modes.Count; i++)
            {
                DisplayMode m = modes[i];
                if (m.Width == width && m.Height == height && (refresh <= 0 || m.Refresh == refresh)) return true;
            }
            return false;
        }

        public static string Apply(int width, int height, int refresh)
        {
            if (width < 640 || height < 480 || width > 10000 || height > 10000) return "Некорректное разрешение.";
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm)) return "Не удалось прочитать текущий режим экрана.";
            dm.dmPelsWidth = width;
            dm.dmPelsHeight = height;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
            if (refresh > 0)
            {
                dm.dmDisplayFrequency = refresh;
                dm.dmFields |= DM_DISPLAYFREQUENCY;
            }
            int result = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (result == DISP_CHANGE_SUCCESSFUL) return null;
            if (result == DISP_CHANGE_RESTART) return "Windows применит режим после перезагрузки.";
            if (result == -2) return "Этот режим не поддерживается монитором.";
            if (result == -1) return "Драйвер видеокарты отклонил смену режима.";
            if (result == -3) return "Не удалось записать режим в реестр.";
            if (result == -4) return "Режим не удалось применить.";
            return "Windows вернула код " + result + ".";
        }

        public static string Restore(DisplayMode mode)
        {
            if (mode == null || mode.Width <= 0) return "Нет сохранённого режима.";
            return Apply(mode.Width, mode.Height, mode.Refresh);
        }

        public static bool IsAspect(DisplayMode mode, float aspect)
        {
            return mode != null && Math.Abs(mode.Aspect - aspect) < 0.025f;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int ChangeDisplaySettingsEx(string deviceName, ref DEVMODE devMode, IntPtr hwnd, int flags, IntPtr lParam);
    }
}
