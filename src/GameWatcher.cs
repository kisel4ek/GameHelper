using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace GameHelper
{
    /// <summary>
    /// Определяет игру в фокусе через обычные WinAPI окна.
    /// Никакого чтения памяти, инжекта и хуков рендера.
    /// </summary>
    internal static class GameWatcher
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        public static string ForegroundExe()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";

                using (Process process = Process.GetProcessById((int)pid))
                {
                    try
                    {
                        return process.MainModule != null && process.MainModule.FileName != null
                            ? process.MainModule.FileName
                            : "";
                    }
                    catch
                    {
                        return process.ProcessName == null ? "" : process.ProcessName;
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        public static string ShortName(string pathOrName)
        {
            if (string.IsNullOrEmpty(pathOrName)) return "";
            string value = pathOrName.Trim();
            try
            {
                string name = Path.GetFileNameWithoutExtension(value);
                return string.IsNullOrEmpty(name) ? value : name;
            }
            catch
            {
                return value;
            }
        }

        private static readonly string[] ShellProcesses = new string[]
        {
            "gamehelper", "explorer", "chrome", "msedge", "firefox", "opera", "brave", "yandex",
            "discord", "telegram", "code", "devenv", "notepad", "notepad++", "wt", "cmd",
            "powershell", "steam", "steamwebhelper", "epicgameslauncher", "battle.net", "taskmgr",
            "searchhost", "shellexperiencehost", "applicationframehost", "radeonsoftware",
            "nvidia geforce experience", "nvcplui"
        };

        /// <summary>
        /// Отсекает рабочий стол, браузеры и лаунчеры, чтобы индикатор игры
        /// не показывал случайное окно.
        /// </summary>
        public static bool LooksLikeGame(string pathOrName)
        {
            string name = ShortName(pathOrName).ToLowerInvariant();
            if (name.Length == 0) return false;
            for (int i = 0; i < ShellProcesses.Length; i++)
            {
                if (name == ShellProcesses[i]) return false;
            }
            return true;
        }

        public static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
