using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>
    /// Шрифты приложения: Inter для интерфейса, JetBrains Mono для чисел и AI.
    /// Файлы берутся из папки "fonts" рядом с EXE (PrivateFontCollection);
    /// если их нет — используются системные Segoe UI и Consolas, затем Cascadia Code.
    /// </summary>
    internal static class FontManager
    {
        private static bool _loaded;
        private static readonly PrivateFontCollection Collection = new PrivateFontCollection();
        private static readonly Dictionary<string, string> Loaded = new Dictionary<string, string>();

        public static string UiFamily = "Segoe UI";
        public static string MonoFamily = "Consolas";

        public static string UiSource
        {
            get { return string.Equals(UiFamily, "Segoe UI", StringComparison.OrdinalIgnoreCase) ? "системный" : "из fonts/"; }
        }

        private static void Ensure()
        {
            if (_loaded) return;
            _loaded = true;

            string folder = Path.Combine(Application.StartupPath, "fonts");
            if (Directory.Exists(folder))
            {
                TryLoad(folder, "Inter", new string[] { "Inter-Regular.ttf", "Inter.ttf", "Inter-Medium.ttf" });
                TryLoad(folder, "Mono", new string[] {
                    "JetBrainsMono-Regular.ttf", "JetBrainsMono.ttf", "JetBrains Mono Regular.ttf",
                    "CascadiaMono.ttf", "CascadiaCode.ttf"
                });
            }

            string ui;
            if (Loaded.TryGetValue("Inter", out ui)) UiFamily = ui;

            string mono;
            if (Loaded.TryGetValue("Mono", out mono)) MonoFamily = mono;
            else if (!Installed("Consolas")) MonoFamily = Installed("Cascadia Code") ? "Cascadia Code" : "Courier New";

            if (!Installed(UiFamily)) UiFamily = "Segoe UI";
        }

        private static void TryLoad(string folder, string slot, string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                string path = Path.Combine(folder, names[i]);
                if (!File.Exists(path)) continue;
                try
                {
                    Collection.AddFontFile(path);
                    int index = Collection.Families.Length - 1;
                    if (index < 0) return;
                    Loaded[slot] = Collection.Families[index].Name;
                    return;
                }
                catch
                {
                }
            }
        }

        private static bool Installed(string family)
        {
            try
            {
                using (Font font = new Font(family, 9f))
                {
                    return string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }

        public static Font Ui(float size, FontStyle style)
        {
            Ensure();
            return Create(UiFamily, size, style);
        }

        public static Font Mono(float size, FontStyle style)
        {
            Ensure();
            return Create(MonoFamily, size, style);
        }

        private static Font Create(string family, float size, FontStyle style)
        {
            try
            {
                Font font = new Font(family, size, style, GraphicsUnit.Point);
                if (string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase)) return font;
                font.Dispose();
            }
            catch
            {
            }

            try
            {
                return new Font(family, size, style, GraphicsUnit.Point);
            }
            catch
            {
                return new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Point);
            }
        }
    }
}
