using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GameHelper
{
    /// <summary>Что сервер знает о последней опубликованной сборке.</summary>
    internal sealed class UpdateInfo
    {
        public string Version = "";
        public long Size;
        public string Notes = "";
        public long Published;
    }

    /// <summary>
    /// Обновления через тот же Worker, что и лицензии: файл лежит в KV,
    /// приложение качает его и перезапускается уже новой версией.
    /// </summary>
    internal static class Updater
    {
        /// <summary>Версия этой сборки — именно она уходит на сервер при публикации.</summary>
        public const string Current = "4.3.0";

        private static readonly HttpClient Http = CreateClient();
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(60);
            return client;
        }

        public static string SizeText(long bytes)
        {
            if (bytes <= 0) return "";
            if (bytes < 1024 * 1024) return Math.Max(1, (int)(bytes / 1024)) + " КБ";
            return ((double)bytes / (1024d * 1024d)).ToString("0.0", CultureInfo.InvariantCulture) + " МБ";
        }

        private static int[] Parts(string version)
        {
            string[] chunks = (version ?? "").Split('.');
            int[] parts = new int[chunks.Length];
            for (int i = 0; i < chunks.Length; i++)
            {
                int value;
                parts[i] = int.TryParse(chunks[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0;
            }
            return parts;
        }

        public static bool IsNewer(string remote, string local)
        {
            if (string.IsNullOrEmpty(remote)) return false;
            int[] left = Parts(remote);
            int[] right = Parts(local);
            int count = Math.Max(left.Length, right.Length);
            for (int i = 0; i < count; i++)
            {
                int a = i < left.Length ? left[i] : 0;
                int b = i < right.Length ? right[i] : 0;
                if (a != b) return a > b;
            }
            return false;
        }

        private static string Str(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static long Long(Dictionary<string, object> map, string key)
        {
            object value;
            if (map == null || !map.TryGetValue(key, out value) || value == null) return 0;
            long parsed;
            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }

        /// <summary>Спрашивает сервер о последней сборке. null — если новее нет или сервер молчит.</summary>
        public static async Task<UpdateInfo> CheckAsync()
        {
            string url = AiConfig.WorkerUrl.TrimEnd('/') + "/version";
            string body;
            using (HttpResponseMessage response = await Http.GetAsync(url).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode) return null;
                body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }

            Dictionary<string, object> map = Serializer.DeserializeObject(body) as Dictionary<string, object>;
            if (map == null) return null;

            UpdateInfo info = new UpdateInfo();
            info.Version = Str(map, "latest");
            info.Size = Long(map, "size");
            info.Notes = Str(map, "notes");
            info.Published = Long(map, "published");
            return IsNewer(info.Version, Current) ? info : null;
        }

        /// <summary>Качает новую сборку во временную папку и возвращает путь к файлу.</summary>
        public static async Task<string> DownloadAsync(Action<int> progress)
        {
            string url = AiConfig.WorkerUrl.TrimEnd('/') + "/download";
            string target = Path.Combine(Path.GetTempPath(),
                "GameHelper-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".exe");

            using (HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException("HTTP " + (int)response.StatusCode);
                long total = response.Content.Headers.ContentLength ?? 0;
                using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[64 * 1024];
                    long done = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                        done += read;
                        if (progress != null && total > 0) progress((int)Math.Min(100L, done * 100L / total));
                    }
                }
            }

            return target;
        }

        /// <summary>
        /// Запускает скрипт, который дожидается закрытия приложения,
        /// подменяет exe и открывает новую версию.
        /// </summary>
        public static bool Install(string downloadedPath)
        {
            try
            {
                string target = Application.ExecutablePath;
                string staged = Path.Combine(Path.GetTempPath(), "GameHelper-new.exe");
                File.Copy(downloadedPath, staged, true);

                string script = Path.Combine(Path.GetTempPath(), "gamehelper-update.cmd");
                string[] lines = new string[]
                {
                    "@echo off",
                    "ping 127.0.0.1 -n 3 >nul",
                    ":wait",
                    "tasklist /fi \"imagename eq GameHelper.exe\" | find /i \"GameHelper.exe\" >nul",
                    "if not errorlevel 1 (",
                    "  ping 127.0.0.1 -n 2 >nul",
                    "  goto wait",
                    ")",
                    "copy /y \"" + staged + "\" \"" + target + "\" >nul",
                    "start \"\" \"" + target + "\"",
                    "del \"" + staged + "\" >nul 2>&1",
                    "del \"%~f0\" >nul 2>&1"
                };
                File.WriteAllText(script, string.Join("\r\n", lines) + "\r\n", Encoding.Default);

                ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"");
                info.CreateNoWindow = true;
                info.UseShellExecute = false;
                info.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(info);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
