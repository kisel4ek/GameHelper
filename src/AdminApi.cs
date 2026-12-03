using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GameHelper
{
    /// <summary>Кто видит админ-панель: только HWID владельца.</summary>
    internal static class AdminGate
    {
        private const string OwnerHwid = "6734-E901-EC2C-FA7E";

        public static bool IsAdmin
        {
            get { return string.Equals(Hwid.Value, OwnerHwid, StringComparison.OrdinalIgnoreCase); }
        }
    }

    /// <summary>Тело запроса с прогрессом: сообщает, сколько байт уже ушло на сервер.</summary>
    internal sealed class ProgressContent : HttpContent
    {
        private const int Chunk = 16384;
        private readonly byte[] _data;
        private readonly Action<long, long> _report;

        public ProgressContent(byte[] data, Action<long, long> report)
        {
            _data = data;
            _report = report;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext context)
        {
            long total = _data.Length;
            long sent = 0;
            if (_report != null) _report(0, total);
            while (sent < total)
            {
                int n = (int)Math.Min(Chunk, total - sent);
                await stream.WriteAsync(_data, (int)sent, n).ConfigureAwait(false);
                sent += n;
                if (_report != null) _report(sent, total);
            }
            await stream.FlushAsync().ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _data.Length;
            return true;
        }
    }

    internal sealed class AdminUser
    {
        public string Key = "";
        public string Hwid = "";
        public string Plan = "user";
        public int Limit;
        public int Extra;
        public int Cap;
        public int Used;
        public bool Blocked;
        public long Created;
        public long LastSeen;

        public bool IsAdmin { get { return string.Equals(Plan, "admin", StringComparison.OrdinalIgnoreCase); } }

        public string UsedText
        {
            get { return IsAdmin ? Used + " / ∞" : Used + " / " + Cap; }
        }

        public float Load
        {
            get
            {
                if (IsAdmin || Cap <= 0) return 0f;
                float value = (float)Used / Cap;
                return value > 1f ? 1f : value;
            }
        }
    }

    internal sealed class AdminState
    {
        public bool Ok;
        public string Error = "";
        public string Today = "";
        public int DefaultLimit = 20;
        public int IpLimit = 60;
        public int UsersCount;
        public int BlockedCount;
        public int RequestsToday;
        public AdminUser Me;
        public readonly List<AdminUser> Users = new List<AdminUser>();
    }

    /// <summary>
    /// Клиент админ-API Worker'а. Токен зашит в закодированном виде,
    /// сервер дополнительно сверяет его с собственным значением.
    /// </summary>
    internal static class AdminApi
    {
        private static readonly string Token = Coded.Get("YzpuPW4EWANWAVIEVQtdWg9aDF8JSRRBEUMWQxNKSU4aHksaTrfktw==");
        private static readonly HttpClient Http = CreateClient();
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            return client;
        }

        private static Dictionary<string, object> Envelope(string op)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["action"] = "admin";
            payload["adminToken"] = Token;
            payload["op"] = op;
            payload["hwid"] = Hwid.Value;
            payload["licenseKey"] = License.Key;
            return payload;
        }

        private static async Task<Dictionary<string, object>> CallAsync(Dictionary<string, object> payload)
        {
            string json = Serializer.Serialize(payload);
            using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await Http.PostAsync(AiConfig.WorkerUrl, content).ConfigureAwait(false))
            {
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if ((int)response.StatusCode == 403 && body.IndexOf("ADMIN_DENIED", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new InvalidOperationException("ADMIN_DENIED");
                }
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException("HTTP " + (int)response.StatusCode + ": " + Trim(body));
                }

                object parsed = Serializer.DeserializeObject(body);
                Dictionary<string, object> map = parsed as Dictionary<string, object>;
                if (map == null) throw new InvalidOperationException("ответ сервера не разобран");
                return map;
            }
        }

        private static string Trim(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string one = text.Replace("\r", " ").Replace("\n", " ");
            return one.Length <= 120 ? one : one.Substring(0, 120) + "…";
        }

        private static int Int(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static long Long(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static string Str(object value)
        {
            return value == null ? "" : Convert.ToString(value);
        }

        private static bool Bool(object value)
        {
            if (value is bool) return (bool)value;
            return value != null && string.Equals(Convert.ToString(value), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static AdminUser ParseUser(Dictionary<string, object> map)
        {
            if (map == null) return null;
            AdminUser user = new AdminUser();
            user.Key = Str(map.ContainsKey("key") ? map["key"] : null);
            user.Hwid = Str(map.ContainsKey("hwid") ? map["hwid"] : null);
            user.Plan = Str(map.ContainsKey("plan") ? map["plan"] : null);
            user.Limit = Int(map.ContainsKey("limit") ? map["limit"] : null);
            user.Extra = Int(map.ContainsKey("extra") ? map["extra"] : null);
            user.Cap = Int(map.ContainsKey("cap") ? map["cap"] : null);
            user.Used = Int(map.ContainsKey("used") ? map["used"] : null);
            user.Blocked = Bool(map.ContainsKey("blocked") ? map["blocked"] : null);
            user.Created = Long(map.ContainsKey("created") ? map["created"] : null);
            user.LastSeen = Long(map.ContainsKey("lastSeen") ? map["lastSeen"] : null);
            return user;
        }

        public static async Task<AdminState> StateAsync()
        {
            AdminState state = new AdminState();
            try
            {
                Dictionary<string, object> map = await CallAsync(Envelope("state")).ConfigureAwait(false);
                state.Ok = Bool(map.ContainsKey("ok") ? map["ok"] : null);
                state.Today = Str(map.ContainsKey("today") ? map["today"] : null);

                Dictionary<string, object> server = null;
                if (map.ContainsKey("server")) server = map["server"] as Dictionary<string, object>;
                if (server != null)
                {
                    state.DefaultLimit = Int(server.ContainsKey("defaultLimit") ? server["defaultLimit"] : null);
                    state.IpLimit = Int(server.ContainsKey("ipLimit") ? server["ipLimit"] : null);
                }

                Dictionary<string, object> stats = null;
                if (map.ContainsKey("stats")) stats = map["stats"] as Dictionary<string, object>;
                if (stats != null)
                {
                    state.UsersCount = Int(stats.ContainsKey("users") ? stats["users"] : null);
                    state.BlockedCount = Int(stats.ContainsKey("blocked") ? stats["blocked"] : null);
                    state.RequestsToday = Int(stats.ContainsKey("requestsToday") ? stats["requestsToday"] : null);
                }

                if (map.ContainsKey("me")) state.Me = ParseUser(map["me"] as Dictionary<string, object>);

                object[] users = map.ContainsKey("users") ? map["users"] as object[] : null;
                if (users != null)
                {
                    for (int i = 0; i < users.Length; i++)
                    {
                        AdminUser user = ParseUser(users[i] as Dictionary<string, object>);
                        if (user != null) state.Users.Add(user);
                    }
                }
            }
            catch (Exception ex)
            {
                state.Ok = false;
                state.Error = ex.Message;
            }
            return state;
        }

        public static async Task<List<string>> GenerateAsync(int count)
        {
            List<string> keys = new List<string>();
            Dictionary<string, object> payload = Envelope("gen");
            payload["count"] = count;
            Dictionary<string, object> map = await CallAsync(payload).ConfigureAwait(false);
            object[] created = map.ContainsKey("keys") ? map["keys"] as object[] : null;
            if (created != null)
            {
                for (int i = 0; i < created.Length; i++) keys.Add(Str(created[i]));
            }
            return keys;
        }

        /// <summary>
        /// Публикует текущий exe как новую версию для всех: тело запроса — сам файл,
        /// версия и заметки уходят заголовками.
        /// </summary>
        public static async Task<UpdateInfo> PublishAsync(string version, string notes, Action<long, long> progress)
        {
            byte[] bytes = File.ReadAllBytes(System.Windows.Forms.Application.ExecutablePath);
            using (ProgressContent content = new ProgressContent(bytes, progress))
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, AiConfig.WorkerUrl))
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                request.Content = content;
                request.Headers.Add("X-Admin-Token", Token);
                request.Headers.Add("X-Admin-Hwid", Hwid.Value);
                request.Headers.Add("X-Version", version);
                request.Headers.Add("X-Notes", Uri.EscapeDataString(notes ?? ""));

                using (HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(string.IsNullOrEmpty(body) ? ("HTTP " + (int)response.StatusCode) : body);
                    }

                    UpdateInfo info = new UpdateInfo();
                    info.Version = version;
                    info.Notes = notes ?? "";
                    Dictionary<string, object> map = Serializer.DeserializeObject(body) as Dictionary<string, object>;
                    object release;
                    if (map != null && map.TryGetValue("release", out release))
                    {
                        Dictionary<string, object> rel = release as Dictionary<string, object>;
                        object size;
                        if (rel != null && rel.TryGetValue("size", out size) && size != null)
                        {
                            info.Size = Convert.ToInt64(size, CultureInfo.InvariantCulture);
                        }
                    }
                    if (info.Size <= 0) info.Size = bytes.Length;
                    return info;
                }
            }
        }

        public static async Task<AdminUser> OpAsync(string op, string key, int amount)
        {
            Dictionary<string, object> payload = Envelope(op);
            payload["key"] = key;
            if (amount != 0) payload["amount"] = amount;
            Dictionary<string, object> map = await CallAsync(payload).ConfigureAwait(false);
            if (!map.ContainsKey("user")) return null;
            return ParseUser(map["user"] as Dictionary<string, object>);
        }
    }
}