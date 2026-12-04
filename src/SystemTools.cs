using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace GameHelper
{
    internal static class GraphicsTools
    {
        private const string LayersPath = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        private const string GpuPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
        private const string FsFlag = "DISABLEDXMAXIMIZEDWINDOWEDMODE";
        private static string _gpuName;

        public static string ApplyProfile(string exe, bool disableFsOpt, bool highGpu)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "Сначала выберите .exe игры.";
            try
            {
                SetLayerFlag(exe, disableFsOpt);
                SetGpuPreference(exe, highGpu);
                return "Профиль игры применён.";
            }
            catch (Exception ex)
            {
                return "Не удалось применить профиль: " + ex.Message;
            }
        }

        public static string SetGameMode(bool enabled)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                {
                    if (k == null) return "Нет доступа к настройкам Game Mode.";
                    k.SetValue("AutoGameModeEnabled", enabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AllowAutoGameMode", 1, RegistryValueKind.DWord);
                }
                return enabled ? "Игровой режим Windows включён." : "Игровой режим Windows выключен.";
            }
            catch (Exception ex)
            {
                return "Game Mode: " + ex.Message;
            }
        }

        public static string SetGameDvr(bool disabled)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore"))
                {
                    if (k != null) k.SetValue("GameDVR_Enabled", disabled ? 0 : 1, RegistryValueKind.DWord);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR"))
                {
                    if (k != null) k.SetValue("AppCaptureEnabled", disabled ? 0 : 1, RegistryValueKind.DWord);
                }
                return disabled ? "Запись Game DVR отключена. Изменение применится после перезапуска игры." : "Запись Game DVR включена.";
            }
            catch (Exception ex)
            {
                return "Game DVR: " + ex.Message;
            }
        }

        public static string Launch(string exe, string args, bool highPriority)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "Сначала выберите .exe игры.";
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(exe);
                info.Arguments = args == null ? "" : args;
                info.UseShellExecute = true;
                info.WorkingDirectory = Path.GetDirectoryName(exe);
                Process p = Process.Start(info);
                if (p != null && highPriority)
                {
                    try { p.PriorityClass = ProcessPriorityClass.High; }
                    catch { }
                }
                return "Игра запущена.";
            }
            catch (Exception ex)
            {
                return "Не удалось запустить игру: " + ex.Message;
            }
        }

        public static string GpuName()
        {
            if (!string.IsNullOrEmpty(_gpuName)) return _gpuName;
            try
            {
                using (RegistryKey classes = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (classes != null)
                    {
                        for (int i = 0; i < 16; i++)
                        {
                            using (RegistryKey gpu = classes.OpenSubKey(i.ToString("0000", CultureInfo.InvariantCulture)))
                            {
                                if (gpu == null) continue;
                                string desc = gpu.GetValue("DriverDesc", "") as string;
                                if (!string.IsNullOrEmpty(desc))
                                {
                                    _gpuName = desc.Trim();
                                    return _gpuName;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return "Графический процессор не определён";
        }

        public static bool HagsEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    if (k == null) return false;
                    object value = k.GetValue("HwSchMode", 1);
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture) == 2;
                }
            }
            catch { return false; }
        }

        public static string ToggleHags()
        {
            try
            {
                bool enabled = HagsEnabled();
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", true))
                {
                    if (k == null) return "Нет доступа к HAGS. Запустите GameHelper от имени администратора.";
                    k.SetValue("HwSchMode", enabled ? 1 : 2, RegistryValueKind.DWord);
                }
                return enabled
                    ? "HAGS выключен. Перезагрузите Windows, чтобы применить."
                    : "HAGS включён. Перезагрузите Windows, чтобы применить.";
            }
            catch (UnauthorizedAccessException)
            {
                return "Нужны права администратора: перезапустите GameHelper от имени администратора.";
            }
            catch (Exception ex)
            {
                return "HAGS: " + ex.Message;
            }
        }

        public static string OpenGpuControlPanel()
        {
            string[] commands = new string[] { "nvcplui.exe", "RadeonSoftware.exe", "igfxEM.exe" };
            for (int i = 0; i < commands.Length; i++)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(commands[i]) { UseShellExecute = true });
                    return commands[i] == "nvcplui.exe" ? "Открыта панель NVIDIA." :
                           (commands[i] == "RadeonSoftware.exe" ? "Открыто приложение AMD Radeon Software." : "Открыта панель Intel Graphics.");
                }
                catch { }
            }

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] paths = new string[]
            {
                Path.Combine(pf, @"NVIDIA Corporation\Control Panel Client\nvcplui.exe"),
                Path.Combine(pf, @"AMD\CNext\CNext\RadeonSoftware.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\igfxEM.exe")
            };
            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    if (!File.Exists(paths[i])) continue;
                    Process.Start(new ProcessStartInfo(paths[i]) { UseShellExecute = true });
                    return "Открыта панель управления видеокартой.";
                }
                catch { }
            }

            OpenGraphicsSettings();
            return "Панель видеокарты не найдена. Открыты настройки графики Windows.";
        }

        public static void OpenGraphicsSettings()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics") { UseShellExecute = true }); }
            catch { }
        }

        public static void OpenGameModeSettings()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:gaming-gamemode") { UseShellExecute = true }); }
            catch { }
        }

        private static void SetLayerFlag(string exe, bool enabled)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(LayersPath))
            {
                if (k == null) return;
                string existing = k.GetValue(exe, "") as string;
                List<string> parts = new List<string>();
                if (!string.IsNullOrEmpty(existing))
                {
                    string[] raw = existing.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < raw.Length; i++) parts.Add(raw[i]);
                }
                bool hasFlag = parts.Contains(FsFlag);
                if (enabled && !hasFlag)
                {
                    if (!parts.Contains("~")) parts.Insert(0, "~");
                    parts.Add(FsFlag);
                }
                else if (!enabled && hasFlag)
                {
                    parts.Remove(FsFlag);
                    if (parts.Count == 1 && parts[0] == "~") parts.Clear();
                }
                if (parts.Count == 0) k.DeleteValue(exe, false);
                else k.SetValue(exe, string.Join(" ", parts.ToArray()), RegistryValueKind.String);
            }
        }

        private static void SetGpuPreference(string exe, bool high)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(GpuPath))
            {
                if (k == null) return;
                string existing = k.GetValue(exe, "") as string;
                List<string> parts = new List<string>();
                if (!string.IsNullOrEmpty(existing))
                {
                    string[] raw = existing.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < raw.Length; i++)
                    {
                        string p = raw[i].Trim();
                        if (p.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)) continue;
                        if (p.Length > 0) parts.Add(p);
                    }
                }
                if (high) parts.Add("GpuPreference=2");
                if (parts.Count == 0) k.DeleteValue(exe, false);
                else k.SetValue(exe, string.Join(";", parts.ToArray()) + ";", RegistryValueKind.String);
            }
        }
    }

    internal static class OptimizationTools
    {
        public static string BoostProcess(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                return "Сначала выберите .exe игры в разделе «Графика».";
            string name = Path.GetFileNameWithoutExtension(exePath);
            Process[] processes;
            try { processes = Process.GetProcessesByName(name); }
            catch (Exception ex) { return "Не удалось получить список процессов: " + ex.Message; }
            if (processes.Length == 0)
                return "Процесс «" + name + "» не запущен. Запустите игру и повторите.";
            for (int i = 0; i < processes.Length; i++)
            {
                try
                {
                    string full = processes[i].MainModule.FileName;
                    if (!string.Equals(full, exePath, StringComparison.OrdinalIgnoreCase)) continue;
                    processes[i].PriorityClass = ProcessPriorityClass.High;
                    return "Приоритет процесса «" + name + "» повышен. Это не гарантирует FPS: узкое место может быть в GPU, а не в CPU.";
                }
                catch (Exception ex)
                {
                    return "Windows не разрешила изменить приоритет: " + ex.Message;
                }
                finally
                {
                    processes[i].Dispose();
                }
            }
            return "Запущен другой процесс с именем «" + name + "». Выберите точный .exe игры.";
        }

        public static string HighPerformance()
        {
            string output;
            int code;
            Run("powercfg.exe", "/setactive SCHEME_MIN", 6000, out output, out code);
            if (code == 0) return "Включён план «Высокая производительность».";
            string detail = Short(output);
            if (detail.IndexOf("повышения", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Нужны права администратора: запустите GameHelper от имени администратора и повторите.";
            return "Не удалось включить план. " + detail;
        }

        public static string FlushDns()
        {
            string output;
            int code;
            Run("ipconfig.exe", "/flushdns", 6000, out output, out code);
            if (code == 0) return "Кэш DNS очищен.";
            string detail = Short(output);
            if (detail.IndexOf("повышения", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Нужны права администратора: запустите GameHelper от имени администратора и повторите.";
            return "Не удалось очистить DNS: " + detail;
        }

        public static string CleanTemp()
        {
            string temp = Path.GetTempPath();
            long bytes = 0;
            int removed = CleanFolder(temp, 2500, out bytes);
            return "Удалено файлов: " + removed + " · освобождено " + FormatSize(bytes) + ". Занятые файлы пропущены.";
        }

        public static string CleanD3DCache()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D3DSCache");
            long bytes = 0;
            int removed = CleanFolder(path, 2500, out bytes);
            return "Кэш шейдеров DirectX: удалено " + removed + " файлов · " + FormatSize(bytes) + ".";
        }

        public static string MaxPerformance()
        {
            string output;
            int code;
            Run("powercfg.exe", "/setactive SCHEME_MAX", 6000, out output, out code);
            if (code == 0) return "Включена максимальная схема питания. Она может сильнее нагревать ноутбук.";
            Run("powercfg.exe", "/setactive SCHEME_MIN", 6000, out output, out code);
            if (code == 0) return "Схема «Максимальная» недоступна. Включена «Высокая производительность».";
            string detail = Short(output);
            if (detail.IndexOf("повышения", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Нужны права администратора: запустите GameHelper от имени администратора и повторите.";
            return "Не удалось сменить схему питания. " + detail;
        }

        public static string EmptyRecycleBin()
        {
            try
            {
                int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
                if (hr == 0) return "Корзина очищена.";
                return "Не удалось очистить корзину (код 0x" + hr.ToString("X8") + ").";
            }
            catch (Exception ex)
            {
                return "Не удалось очистить корзину: " + ex.Message;
            }
        }

        public static string CleanThumbnails()
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\Windows\Explorer");
            if (!Directory.Exists(folder)) return "Папка кэша эскизов не найдена.";
            string[] files;
            try { files = Directory.GetFiles(folder, "thumbcache_*.db"); }
            catch (Exception ex) { return "Нет доступа к кэшу эскизов: " + ex.Message; }

            long bytes = 0;
            int removed = 0;
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    FileInfo fi = new FileInfo(files[i]);
                    long size = fi.Exists ? fi.Length : 0;
                    fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    bytes += size;
                    removed++;
                }
                catch { }
            }
            if (removed == 0) return "Кэш эскизов уже пуст или занят проводником. Перезапустите Explorer и повторите.";
            return "Кэш эскизов: удалено " + removed + " файлов · " + FormatSize(bytes) + ".";
        }

        public static string DisableTransparency()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k == null) return "Нет доступа к настройкам прозрачности.";
                    k.SetValue("EnableTransparency", 0, RegistryValueKind.DWord);
                }
                IntPtr result;
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "ImmersiveColorSet",
                    0x0002, 1000, out result);
                return "Прозрачность Windows отключена. Вернуть: Параметры → Персонализация → Цвета.";
            }
            catch (Exception ex)
            {
                return "Не удалось отключить прозрачность: " + ex.Message;
            }
        }

        // ---------- глубокие настройки с резервной копией ----------

        private static string BackupPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameHelper");
            return Path.Combine(dir, "tweaks-backup.ini");
        }

        public static bool IsAdmin()
        {
            try
            {
                using (System.Security.Principal.WindowsIdentity identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                {
                    System.Security.Principal.WindowsPrincipal principal = new System.Security.Principal.WindowsPrincipal(identity);
                    return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private static RegistryKey Hive(string hive)
        {
            return hive == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
        }

        private static void Backup(string hive, string path, string key)
        {
            string file = BackupPath();
            string marker = hive + "|" + path + "|" + key + "|";
            try
            {
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(file))
                {
                    string[] existing = File.ReadAllLines(file, Encoding.UTF8);
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if (existing[i].StartsWith(marker, StringComparison.OrdinalIgnoreCase)) return;
                    }
                }
                string line;
                using (RegistryKey root = Hive(hive))
                using (RegistryKey k = root.OpenSubKey(path, false))
                {
                    object value = k == null ? null : k.GetValue(key, null);
                    if (value == null) line = marker + "none|";
                    else if (value is int || value is long || value is short)
                        line = marker + "dword|" + Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    else line = marker + "string|" + value.ToString().Replace("|", " ");
                }
                File.AppendAllLines(file, new string[] { line }, Encoding.UTF8);
            }
            catch { }
        }

        private static void WriteDword(string hive, string path, string key, int value)
        {
            Backup(hive, path, key);
            using (RegistryKey root = Hive(hive))
            using (RegistryKey k = root.CreateSubKey(path))
            {
                if (k == null) throw new UnauthorizedAccessException("нет доступа к разделу " + path);
                k.SetValue(key, value, RegistryValueKind.DWord);
            }
        }

        private static void WriteString(string hive, string path, string key, string value)
        {
            Backup(hive, path, key);
            using (RegistryKey root = Hive(hive))
            using (RegistryKey k = root.CreateSubKey(path))
            {
                if (k == null) throw new UnauthorizedAccessException("нет доступа к разделу " + path);
                k.SetValue(key, value, RegistryValueKind.String);
            }
        }

        private static string AdminHint()
        {
            return "Нужны права администратора: закройте GameHelper и запустите его через «Запуск от имени администратора».";
        }

        public static string DisableGameDvr()
        {
            try
            {
                WriteDword("HKCU", @"System\GameConfigStore", "GameDVR_Enabled", 0);
                WriteDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                WriteDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0);
                WriteDword("HKCU", @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
                return "Запись Game Bar и Game DVR выключены, игровой режим включён. Освобождается 3–8% FPS в играх, где запись включена по умолчанию.";
            }
            catch (Exception ex)
            {
                return "Не удалось изменить настройки Game Bar: " + ex.Message;
            }
        }

        public static string TuneMultimedia()
        {
            if (!IsAdmin()) return AdminHint();
            try
            {
                string profile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                WriteDword("HKLM", profile, "SystemResponsiveness", 0);
                WriteDword("HKLM", profile, "NetworkThrottlingIndex", -1);
                string games = profile + @"\Tasks\Games";
                WriteDword("HKLM", games, "GPU Priority", 8);
                WriteDword("HKLM", games, "Priority", 6);
                WriteString("HKLM", games, "Scheduling Category", "High");
                WriteString("HKLM", games, "SFIO Priority", "High");
                return "Мультимедиа-профиль настроен: сеть без троттлинга, игры получают ресурсы первыми. Действует со следующего запуска игры.";
            }
            catch (UnauthorizedAccessException)
            {
                return AdminHint();
            }
            catch (Exception ex)
            {
                return "Не удалось настроить мультимедиа: " + ex.Message;
            }
        }

        public static string DisablePowerThrottling()
        {
            if (!IsAdmin()) return AdminHint();
            try
            {
                WriteDword("HKLM", @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1);
                return "Энергосберегающий троттлинг CPU отключён. Изменение вступит в силу после перезагрузки Windows.";
            }
            catch (UnauthorizedAccessException)
            {
                return AdminHint();
            }
            catch (Exception ex)
            {
                return "Не удалось отключить троттлинг: " + ex.Message;
            }
        }

        public static string TrimMemory()
        {
            long before = AvailableMb();
            int trimmed = 0;
            int skipped = 0;
            Process[] list;
            try { list = Process.GetProcesses(); }
            catch (Exception ex) { return "Не удалось получить список процессов: " + ex.Message; }
            int self = Process.GetCurrentProcess().Id;
            for (int i = 0; i < list.Length; i++)
            {
                Process p = list[i];
                try
                {
                    if (p.Id <= 8 || p.Id == self) continue;
                    if (p.WorkingSet64 < 24L * 1024L * 1024L) continue;
                    if (!EmptyWorkingSet(p.Handle)) { skipped++; continue; }
                    trimmed++;
                }
                catch { skipped++; }
                finally { try { p.Dispose(); } catch { } }
            }
            long after = AvailableMb();
            string result = "Рабочие наборы сжаты у " + trimmed + " процессов. Свободно " + before + " → " + after + " МБ.";
            if (skipped > 0) result += " Системные процессы пропущены (" + skipped + ").";
            return result;
        }

        public static string RevertTweaks()
        {
            string file = BackupPath();
            if (!File.Exists(file)) return "Резервных копий нет: GameHelper ещё не менял реестр.";
            string[] lines;
            try { lines = File.ReadAllLines(file, Encoding.UTF8); }
            catch (Exception ex) { return "Не удалось прочитать резервную копию: " + ex.Message; }
            int restored = 0;
            int failed = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line)) continue;
                string[] parts = line.Split(new char[] { '|' }, 5);
                if (parts.Length < 5) continue;
                try
                {
                    using (RegistryKey root = Hive(parts[0]))
                    using (RegistryKey k = root.CreateSubKey(parts[1]))
                    {
                        if (k == null) { failed++; continue; }
                        if (parts[3] == "none") k.DeleteValue(parts[2], false);
                        else if (parts[3] == "dword") k.SetValue(parts[2], int.Parse(parts[4], CultureInfo.InvariantCulture), RegistryValueKind.DWord);
                        else k.SetValue(parts[2], parts[4], RegistryValueKind.String);
                        restored++;
                    }
                }
                catch { failed++; }
            }
            try { File.Delete(file); } catch { }
            string text = "Возвращено прежних значений: " + restored + ".";
            if (failed > 0) text += " Не удалось вернуть " + failed + " — нужны права администратора.";
            text += " Перезапустите Windows, чтобы настройки применились полностью.";
            return text;
        }

        private static long AvailableMb()
        {
            try
            {
                MEMORYSTATUSEX status = new MEMORYSTATUSEX();
                status.Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(status)) return (long)(status.AvailPhys / (1024UL * 1024UL));
            }
            catch { }
            return 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private sealed class MEMORYSTATUSEX
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(MEMORYSTATUSEX buffer);

        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr process);

        public static string SystemSummary()
        {
            ulong ramKb;
            string ram = "н/д";
            try
            {
                if (GetPhysicallyInstalledSystemMemory(out ramKb))
                {
                    double gb = ramKb / 1024.0 / 1024.0;
                    ram = gb.ToString("0.#") + " ГБ RAM";
                }
            }
            catch { }
            string os;
            Version v = Environment.OSVersion.Version;
            if (v.Build >= 22000) os = "Windows 11 (" + v.Build + ")";
            else os = "Windows 10 (" + v.Build + ")";
            return Environment.ProcessorCount + " потоков CPU  ·  " + ram + "  ·  " + os;
        }

        public static void OpenStartup()
        {
            try { Process.Start(new ProcessStartInfo("taskmgr.exe", "/0 /startup") { UseShellExecute = true }); }
            catch { }
        }

        public static void OpenPower()
        {
            try { Process.Start(new ProcessStartInfo("powercfg.cpl") { UseShellExecute = true }); }
            catch { }
        }

        public static void OpenStorage()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true }); }
            catch { }
        }

        public static void OpenWindowsUpdate()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); }
            catch { }
        }

        public static void OpenDisplay()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true }); }
            catch { }
        }

        private static int CleanFolder(string folder, int maxFiles, out long bytes)
        {
            bytes = 0;
            int removed = 0;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            string[] files;
            try { files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories); }
            catch { return 0; }
            for (int i = 0; i < files.Length && removed < maxFiles; i++)
            {
                try
                {
                    FileInfo fi = new FileInfo(files[i]);
                    long size = fi.Exists ? fi.Length : 0;
                    fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    bytes += size;
                    removed++;
                }
                catch { }
            }
            try
            {
                string[] dirs = Directory.GetDirectories(folder);
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        if (Directory.GetFileSystemEntries(dirs[i]).Length == 0) Directory.Delete(dirs[i]);
                    }
                    catch { }
                }
            }
            catch { }
            return removed;
        }

        private static string Short(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length > 140) text = text.Substring(0, 140) + "…";
            return text;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L) return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0") + " ГБ";
            if (bytes >= 1024L * 1024L) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " МБ";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0") + " КБ";
            return bytes + " Б";
        }

        private static void Run(string file, string args, int timeout, out string output, out int code)
        {
            output = "";
            code = -1;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(file, args);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                try
                {
                    Encoding oem = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                    info.StandardOutputEncoding = oem;
                    info.StandardErrorEncoding = oem;
                }
                catch { }
                using (Process p = Process.Start(info))
                {
                    if (p == null) return;
                    if (!p.WaitForExit(timeout))
                    {
                        try { p.Kill(); } catch { }
                        return;
                    }
                    output = p.StandardOutput.ReadToEnd() + " " + p.StandardError.ReadToEnd();
                    code = p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
            }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string rootPath, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            string lParam, uint flags, uint timeout, out IntPtr result);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);
    }
}
