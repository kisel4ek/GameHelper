using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace GameHelper
{
    /// <summary>
    /// Идентификатор компьютера: SHA-256 от MachineGuid из реестра.
    /// Формат: XXXX-XXXX-XXXX-XXXX (16 символов хеша).
    /// </summary>
    internal static class Hwid
    {
        private static string _value;

        public static string Value
        {
            get
            {
                if (string.IsNullOrEmpty(_value)) _value = Compute();
                return _value;
            }
        }

        private static string Compute()
        {
            string raw = MachineGuid();
            if (string.IsNullOrEmpty(raw))
            {
                raw = Environment.MachineName + "|" + Environment.ProcessorCount + "|" + Environment.OSVersion.VersionString;
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("gamehelper.hwid.v1|" + raw));
                StringBuilder hex = new StringBuilder(16);
                for (int i = 0; i < 8; i++) hex.Append(hash[i].ToString("X2"));
                string value = hex.ToString();
                return value.Substring(0, 4) + "-" + value.Substring(4, 4) + "-" +
                       value.Substring(8, 4) + "-" + value.Substring(12, 4);
            }
        }

        private static string MachineGuid()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", false))
                {
                    if (key == null) return "";
                    object value = key.GetValue("MachineGuid");
                    return value == null ? "" : Convert.ToString(value).Trim();
                }
            }
            catch
            {
                return "";
            }
        }
    }

    internal sealed class LicenseCheck
    {
        public bool Ok;
        public string Code;
        public string Message;
    }

    /// <summary>
    /// Ключ доступа к AI.
    ///
    /// Защита в три слоя:
    /// 1) на диске лежит не ключ, а подписанный конверт (DPAPI + HMAC);
    /// 2) подпись привязана к HWID, поэтому файл нельзя перенести на другой ПК
    ///    и нельзя отредактировать — любая правка ломает HMAC;
    /// 3) раз в 12 часов и при старте ключ перепроверяется на сервере;
    ///    отозванный ключ обнуляется локально, а без успешной проверки
    ///    дольше 30 дней AI блокируется.
    /// </summary>
    internal static class License
    {
        /// <summary>Ссылка на покупку ключа — замените на свою.</summary>
        public static readonly string BuyUrl = Coded.Get("MygpLixaTk0XSggDSA8IBw4ECAIfFQMtEh0=");

        private const string EnvelopeTag = "GH-LIC-2";
        private const int GraceDays = 30;
        private const int RecheckHours = 12;
        private static readonly string Seal = Coded.Get("HBQrbCNZB1EAVQRRAl0LWA9UXVpZE0AXShJCF0QaTB5JSklGT/zt6+A=");

        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static string _key = "";
        private static long _issued;
        private static long _checked;
        private static bool _loaded;
        private static bool _revoked;
        private static string _notice = "";

        /// <summary>Сервер окончательно отказал в ключе (отозван или чужой HWID).</summary>
        public static bool Revoked
        {
            get { Load(); return _revoked; }
        }

        /// <summary>Пояснение для интерфейса: почему ключ не принят.</summary>
        public static string Notice
        {
            get { Load(); return _notice; }
        }

        public static string Key
        {
            get { Load(); return _key; }
        }

        public static bool Activated
        {
            get { Load(); return !string.IsNullOrEmpty(_key); }
        }

        /// <summary>
        /// Ключ есть, подпись целая и срок давности проверки не истёк.
        /// Именно это состояние, а не просто наличие ключа, открывает AI.
        /// </summary>
        public static bool IsSessionValid
        {
            get
            {
                Load();
                if (_revoked || string.IsNullOrEmpty(_key)) return false;
                if (_checked <= 0) return false;
                DateTime checkedUtc;
                try { checkedUtc = new DateTime(_checked, DateTimeKind.Utc); }
                catch { return false; }
                return DateTime.UtcNow - checkedUtc <= TimeSpan.FromDays(GraceDays);
            }
        }

        /// <summary>Сколько дней осталось до обязательной перепроверки.</summary>
        public static int DaysLeft
        {
            get
            {
                Load();
                if (_checked <= 0) return 0;
                DateTime checkedUtc;
                try { checkedUtc = new DateTime(_checked, DateTimeKind.Utc); }
                catch { return 0; }
                int days = (int)Math.Ceiling((TimeSpan.FromDays(GraceDays) - (DateTime.UtcNow - checkedUtc)).TotalDays);
                return days < 0 ? 0 : days;
            }
        }

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            _key = "";
            _issued = 0;
            _checked = 0;

            string text = ReadFile();
            if (string.IsNullOrEmpty(text))
            {
                MigrateLegacy();
                return;
            }

            string[] parts = text.Split('\n');
            if (parts.Length < 5 || parts[0] != EnvelopeTag)
            {
                _notice = "Файл лицензии повреждён";
                return;
            }

            string key = parts[1].Trim();
            string hwid = parts[2].Trim();
            long issued;
            long checkedAt;
            if (!long.TryParse(parts[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out issued) ||
                !long.TryParse(parts[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out checkedAt))
            {
                _notice = "Файл лицензии повреждён";
                return;
            }

            string signature = parts.Length > 5 ? parts[5].Trim() : "";
            string body = EnvelopeTag + "\n" + key + "\n" + hwid + "\n" +
                          issued.ToString(CultureInfo.InvariantCulture) + "\n" +
                          checkedAt.ToString(CultureInfo.InvariantCulture);

            if (!string.Equals(signature, Sign(body), StringComparison.OrdinalIgnoreCase))
            {
                _notice = "Подпись лицензии не совпадает";
                return;
            }

            if (!string.Equals(hwid, Hwid.Value, StringComparison.OrdinalIgnoreCase))
            {
                _notice = "Лицензия выдана для другого ПК";
                return;
            }

            _key = key;
            _issued = issued;
            _checked = checkedAt;
        }

        /// <summary>
        /// Старый формат (просто DPAPI-строка с ключом) переводим в конверт
        /// с подписью — иначе уже активированные пользователи потеряют доступ.
        /// </summary>
        private static void MigrateLegacy()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;
                byte[] data = File.ReadAllBytes(path);
                byte[] entropy = Encoding.UTF8.GetBytes("GameHelper.License.v1");
                byte[] plain = ProtectedData.Unprotect(data, entropy, DataProtectionScope.CurrentUser);
                string key = Encoding.UTF8.GetString(plain).Trim().ToUpperInvariant();
                if (key.Length < 8) return;

                _key = key;
                _revoked = false;
                _notice = "";
                long now = DateTime.UtcNow.Ticks;
                _issued = now;
                _checked = now;
                WriteFile();
            }
            catch
            {
            }
        }

        public static void Activate(string key)
        {
            Load();
            _key = (key == null ? "" : key.Trim().ToUpperInvariant());
            _revoked = false;
            _notice = "";
            long now = DateTime.UtcNow.Ticks;
            _issued = now;
            _checked = now;
            WriteFile();
        }

        /// <summary>Сервер подтвердил ключ — продлеваем локальный срок доверия.</summary>
        public static void MarkChecked()
        {
            Load();
            if (string.IsNullOrEmpty(_key)) return;
            _revoked = false;
            _notice = "";
            _checked = DateTime.UtcNow.Ticks;
            WriteFile();
        }

        public static void Reset()
        {
            Load();
            _key = "";
            _issued = 0;
            _checked = 0;
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch
            {
            }
        }

        /// <summary>Сервер отказал окончательно: ключ стирается, AI закрывается.</summary>
        public static void Reject(string notice)
        {
            Load();
            _revoked = true;
            _notice = string.IsNullOrEmpty(notice) ? "Ключ отклонён сервером" : notice;
            _key = "";
            _issued = 0;
            _checked = 0;
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch
            {
            }
        }

        /// <summary>Проверка на сервере, если с прошлой прошло больше 12 часов.</summary>
        public static async Task EnsureFreshAsync()
        {
            Load();
            if (_revoked || string.IsNullOrEmpty(_key)) return;
            if (_checked > 0 &&
                DateTime.UtcNow - new DateTime(_checked, DateTimeKind.Utc) < TimeSpan.FromHours(RecheckHours))
            {
                return;
            }
            await RevalidateAsync().ConfigureAwait(false);
        }

        /// <summary>Принудительная перепроверка ключа на сервере.</summary>
        public static async Task<bool> RevalidateAsync()
        {
            Load();
            if (_revoked || string.IsNullOrEmpty(_key)) return false;

            LicenseCheck check = await VerifyAsync(_key).ConfigureAwait(false);
            if (check.Ok)
            {
                MarkChecked();
                return true;
            }

            if (string.Equals(check.Code, "INVALID_KEY", StringComparison.Ordinal) ||
                string.Equals(check.Code, "HWID_MISMATCH", StringComparison.Ordinal))
            {
                Reject(check.Message);
                return false;
            }

            // Сервер недоступен — работаем по grace-периоду.
            return IsSessionValid;
        }

        private static string FilePath
        {
            get { return Path.Combine(ConfigStore.Folder, "license.bin"); }
        }

        private static byte[] Entropy()
        {
            return Encoding.UTF8.GetBytes("GameHelper.License.v2|" + Hwid.Value);
        }

        private static string Sign(string body)
        {
            byte[] material = Encoding.UTF8.GetBytes(Seal + "|" + Hwid.Value + "|license");
            using (SHA256 sha = SHA256.Create())
            using (HMACSHA256 hmac = new HMACSHA256(sha.ComputeHash(material)))
            {
                byte[] mac = hmac.ComputeHash(Encoding.UTF8.GetBytes(body));
                StringBuilder hex = new StringBuilder(mac.Length * 2);
                for (int i = 0; i < mac.Length; i++) hex.Append(mac[i].ToString("x2"));
                return hex.ToString();
            }
        }

        private static string ReadFile()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return "";
                byte[] data = File.ReadAllBytes(path);
                byte[] plain = ProtectedData.Unprotect(data, Entropy(), DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain).Trim();
            }
            catch
            {
                return "";
            }
        }

        private static void WriteFile()
        {
            if (string.IsNullOrEmpty(_key)) return;
            try
            {
                string body = EnvelopeTag + "\n" + _key + "\n" + Hwid.Value + "\n" +
                              _issued.ToString(CultureInfo.InvariantCulture) + "\n" +
                              _checked.ToString(CultureInfo.InvariantCulture);
                string text = body + "\n" + Sign(body);
                Directory.CreateDirectory(ConfigStore.Folder);
                byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(text), Entropy(), DataProtectionScope.CurrentUser);
                File.WriteAllBytes(FilePath, data);
            }
            catch
            {
            }
        }

        /// <summary>POST { licenseKey, hwid, action: "verify" } на Worker.</summary>
        public static async Task<LicenseCheck> VerifyAsync(string key)
        {
            LicenseCheck result = new LicenseCheck();
            string normalized = (key == null ? "" : key.Trim().ToUpperInvariant());

            if (normalized.Length < 8)
            {
                result.Code = "INVALID_KEY";
                result.Message = "Неверный ключ доступа";
                return result;
            }

            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["licenseKey"] = normalized;
                payload["hwid"] = Hwid.Value;
                payload["action"] = "verify";
                string json = Serializer.Serialize(payload);

                using (HttpClient http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(25);
                    using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage response = await http.PostAsync(AiConfig.WorkerUrl, content).ConfigureAwait(false))
                    {
                        string body = (await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim();
                        int status = (int)response.StatusCode;

                        if (status == 200 && (body.Length == 0 ||
                            body.IndexOf("VALID", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            result.Ok = true;
                            result.Code = "VALID";
                            result.Message = "Ключ активирован";
                            return result;
                        }

                        if (status == 200)
                        {
                            result.Code = "ERROR";
                            result.Message = "Сервер вернул неожиданный ответ: " + Shorten(body);
                            return result;
                        }

                        if (body.IndexOf("HWID_MISMATCH", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            result.Code = "HWID_MISMATCH";
                            result.Message = "Этот ключ уже активирован на другом ПК!";
                            return result;
                        }

                        if (body.IndexOf("INVALID_KEY", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            result.Code = "INVALID_KEY";
                            result.Message = "Неверный ключ доступа";
                            return result;
                        }

                        if (body.IndexOf("KV_NOT_BOUND", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            result.Code = "KV_NOT_BOUND";
                            result.Message = "Сервер не настроен: не привязан KEYS_DB";
                            return result;
                        }

                        result.Code = "ERROR";
                        result.Message = "Сервер ответил " + status + (body.Length > 0 ? ": " + Shorten(body) : "");
                        return result;
                    }
                }
            }
            catch (Exception ex)
            {
                result.Code = "NETWORK";
                result.Message = "Нет связи с сервером: " + ex.Message;
                return result;
            }
        }

        private static string Shorten(string text)
        {
            string one = text.Replace("\r", " ").Replace("\n", " ");
            return one.Length <= 120 ? one : one.Substring(0, 120) + "…";
        }
    }
}
