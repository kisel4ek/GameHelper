using System;
using System.IO;
using System.Runtime.InteropServices;

namespace GameHelper
{
    /// <summary>Готовые цветовые профили — те же имена, что привычны по ReShade.</summary>
    internal static class GradePreset
    {
        public static readonly string[] Names = new string[]
        {
            "Нейтраль", "Кинематограф", "Тёплый", "Холодный", "Контраст+", "Ночь", "Киберпанк"
        };

        public struct Values
        {
            public int Brightness;
            public int Contrast;
            public int Gamma;
            public int Shadows;
            public int Highlights;
            public int Temperature;
            public int Tint;
        }

        public static Values Get(int index)
        {
            Values v = new Values();
            v.Gamma = 100;
            switch (index)
            {
                case 1:
                    v.Contrast = 12; v.Shadows = 18; v.Highlights = 10; v.Temperature = 8;
                    break;
                case 2:
                    v.Brightness = 4; v.Temperature = 36; v.Contrast = 6; v.Highlights = 6;
                    break;
                case 3:
                    v.Temperature = -34; v.Contrast = 10; v.Shadows = 6;
                    break;
                case 4:
                    v.Contrast = 26; v.Shadows = 10; v.Highlights = 12;
                    break;
                case 5:
                    v.Gamma = 72; v.Brightness = -4; v.Temperature = 16; v.Shadows = 28;
                    break;
                case 6:
                    v.Tint = 36; v.Temperature = -22; v.Contrast = 18; v.Gamma = 112;
                    break;
            }
            return v;
        }
    }

    /// <summary>
    /// Цветокоррекция дисплея через 256-точечную GPU-таблицу гаммы (SetDeviceGammaRamp).
    /// Это настоящая аппаратная кривая: ни внедрения в игру, ни чтения памяти процесса,
    /// ни потери кадров — изображение меняет сама видеокарта.
    /// </summary>
    internal static class ColorGrade
    {
        [DllImport("gdi32.dll")]
        private static extern bool SetDeviceGammaRamp(IntPtr hdc, ushort[] ramp);
        [DllImport("gdi32.dll")]
        private static extern bool GetDeviceGammaRamp(IntPtr hdc, ushort[] ramp);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        private static ushort[] _original;
        private static bool _active;

        public static bool Active { get { return _active; } }

        private static string StashPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameHelper");
            try { Directory.CreateDirectory(dir); }
            catch { }
            return Path.Combine(dir, "gamma-original.bin");
        }

        /// <summary>
        /// Если прошлый запуск не успел вернуть кривую (закрытие через диспетчер задач,
        /// зависание), при старте возвращаем экран к сохранённому оригиналу.
        /// </summary>
        public static void RestoreStale()
        {
            try
            {
                string path = StashPath();
                if (!File.Exists(path)) return;
                byte[] data = File.ReadAllBytes(path);
                if (data.Length == 1536)
                {
                    ushort[] ramp = new ushort[768];
                    Buffer.BlockCopy(data, 0, ramp, 0, 1536);
                    SetRamp(ramp);
                }
                File.Delete(path);
            }
            catch { }
        }

        public static void Capture()
        {
            if (_original != null) return;
            ushort[] ramp = new ushort[768];
            bool ok = false;
            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc != IntPtr.Zero)
            {
                try { ok = GetDeviceGammaRamp(dc, ramp); }
                catch { ok = false; }
                ReleaseDC(IntPtr.Zero, dc);
            }
            if (!ok) FillLinear(ramp);
            _original = ramp;
            try
            {
                byte[] data = new byte[1536];
                Buffer.BlockCopy(ramp, 0, data, 0, 1536);
                File.WriteAllBytes(StashPath(), data);
            }
            catch { }
        }

        private static void SetRamp(ushort[] ramp)
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return;
            try { SetDeviceGammaRamp(dc, ramp); }
            catch { }
            ReleaseDC(IntPtr.Zero, dc);
        }

        private static void FillLinear(ushort[] ramp)
        {
            for (int i = 0; i < 256; i++)
            {
                ushort v = (ushort)(i * 257);
                ramp[i] = v;
                ramp[i + 256] = v;
                ramp[i + 512] = v;
            }
        }

        public static bool Apply(int brightness, int contrast, int gamma, int shadows, int highlights, int temperature, int tint)
        {
            Capture();
            if (_original == null) return false;
            ushort[] ramp = new ushort[768];
            Build(brightness, contrast, gamma, shadows, highlights, temperature, tint, ramp);
            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;
            bool ok = false;
            try { ok = SetDeviceGammaRamp(dc, ramp); }
            catch { ok = false; }
            ReleaseDC(IntPtr.Zero, dc);
            _active = ok;
            return ok;
        }

        public static void Restore()
        {
            _active = false;
            if (_original == null) return;
            SetRamp((ushort[])_original.Clone());
            try { File.Delete(StashPath()); }
            catch { }
        }

        /// <summary>Считает кривую в 768 значений (R, G, B по 256 точек).</summary>
        public static void Build(int brightness, int contrast, int gamma, int shadows, int highlights,
            int temperature, int tint, ushort[] ramp)
        {
            if (ramp == null || ramp.Length < 768) return;
            double b = brightness / 100.0 * 0.40;
            double c = 1.0 + contrast / 100.0;
            double g = Math.Max(0.30, gamma / 100.0);
            double s = Math.Max(0, Math.Min(1.0, shadows / 100.0));
            double h = Math.Max(0, Math.Min(1.0, highlights / 100.0));
            double tr = temperature / 100.0;
            double tn = tint / 100.0;
            double gainR = 1.0 + tr * 0.22 - tn * 0.09;
            double gainG = 1.0 - tn * 0.15;
            double gainB = 1.0 - tr * 0.22 - tn * 0.09;
            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;
                if (s > 0.0) x = 1.0 - Math.Pow(1.0 - x, 1.0 + s * 0.95);
                if (h > 0.0) x -= h * 0.12 * Math.Pow(x, 3.0);
                x = (x - 0.5) * c + 0.5;
                x += b;
                if (x < 0.0) x = 0.0;
                if (x > 1.0) x = 1.0;
                x = Math.Pow(x, 1.0 / g);
                ramp[i] = ToRamp(x * gainR);
                ramp[i + 256] = ToRamp(x * gainG);
                ramp[i + 512] = ToRamp(x * gainB);
            }
            ramp[0] = 0;
            ramp[256] = 0;
            ramp[512] = 0;
            ramp[255] = 65535;
            ramp[511] = 65535;
            ramp[767] = 65535;
            for (int ch = 0; ch < 3; ch++)
            {
                int off = ch * 256;
                for (int i = 1; i < 256; i++)
                {
                    if (ramp[off + i] < ramp[off + i - 1]) ramp[off + i] = ramp[off + i - 1];
                }
            }
        }

        private static ushort ToRamp(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 1.0) return 65535;
            return (ushort)Math.Round(v * 65535.0);
        }
    }
}