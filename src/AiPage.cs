using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GameHelper
{
    internal static class AiConfig
    {
        /// <summary>
        /// Единственный адрес AI. Ключ Groq живёт на стороне Worker,
        /// клиент не отправляет никаких ключей и заголовков Authorization.
        /// </summary>
        public static readonly string WorkerUrl = Coded.Get("MygpLixaTk0TCAQPCUUFCwlBC1laEV8BEgIDFxwRCh8XGQtKT6727fHv4PT0pu3v/aM=");

        /// <summary>Модель, которую просит клиент (сервер может подставить свою).</summary>
        public const string Model = "openai/gpt-oss-120b";

        /// <summary>Запасные модели: llama из Groq убрали, поэтому нужен резерв.</summary>
        public static readonly string[] FallbackModels = new string[]
        {
            "qwen/qwen3.8-27b",
            "openai/gpt-oss-20b"
        };

        /// <summary>
        /// Инструкция стиля. Клиент отправляет её полем system, а тот же текст
        /// продублирован в worker/worker.js — чтобы сервер оставался самодостаточным.
        /// </summary>
        public const string SystemPrompt =
            "Ты — Codex, опытный ассистент по игровой оптимизации и настройке ПК. " +
            "Ты свободно разбираешься в: FPS и стабилизации кадров, драйверах NVIDIA/AMD/Intel, " +
            "настройках Windows и BIOS, XMP, DirectStorage, DLSS/FSR/XeSS, мониторах и частоте, " +
            "сетевом коде и пинге, аудио, прицелах и sens в шутерах, захвате и растяжении окна, " +
            "а также в возможностях самой GameHelper (разделы «Прицел», «Макрос», «Разрешение», " +
            "«Графика», «Оптимизация», «Худ», «Эффекты», «Звук», «Профили», «Настройки»). " +
            "Отвечай на любой вопрос игрока — не только про кнопки GameHelper, но давай конкретные, " +
            "проверяемые советы: точные значения настроек, пути, команды, порядок действий. " +
            "Если вопрос неоднозначный, сделай лучшее предположение и укажи одну альтернативу в конце. " +
            "Отвечай ТОЛЬКО на русском языке: ни одного английского слова, кроме команд консоли " +
            "и названий файлов внутри обратных кавычек. Названия пресетов, кнопок и разделов " +
            "GameHelper пиши по-русски, как в интерфейсе (например «Прицел», «Оверлей HUD», «Профили»). " +
            "Строго структурированно: начинай с краткого вывода одним предложением, " +
            "затем разбивай решение на нумерованные пункты (1., 2., 3.) с жирным заголовком " +
            "в начале каждого пункта (**Заголовок** — пояснение) и маркированными подпунктами (- ). " +
            "Не дублируй один и тот же совет в разных пунктах, не растягивай ответ без необходимости: " +
            "3–5 пунктов достаточно. Все консольные команды, клавиши, параметры запуска, названия файлов " +
            "и настройки обязательно оборачивай в одинарные обратные кавычки (`команда`). " +
            "Не добавляй служебные токены вида [ACTION:...] и никакой разметки вне Markdown. " +
            "Пиши без воды и приветствий.";

        /// <summary>Короткая приписка к вопросу: работает даже со старым Worker без поля system.</summary>
        public const string PromptHint =
            "Отвечай как широкий игровой эксперт по оптимизации, а не только по кнопкам приложения: " +
            "давай конкретные значения, команды и порядок действий. Отвечай только по-русски, " +
            "названия пресетов, кнопок и уровней графики (низкое/среднее/высокое) не переводи на английский; " +
            "английскими оставляй только команды и имена файлов в обратных кавычках. " +
            "Без служебных токенов вида [ACTION:...].\n\n";
    }

    internal sealed class AiReply
    {
        public string Answer;
        public string Model;
        public long LatencyMs;
    }

    /// <summary>
    /// Отправляет {"game": "...", "prompt": "..."} на Worker
    /// и возвращает текст ответа вместе с моделью и задержкой.
    /// </summary>
    internal static class AiClient
    {
        private static readonly HttpClient Http;
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        static AiClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }

            Http = new HttpClient();
            Http.Timeout = TimeSpan.FromSeconds(60);
            Http.DefaultRequestHeaders.Add("User-Agent", "GameHelper/4.0");
        }

        public static async Task<AiReply> AskAsync(string game, string prompt, byte[] imageJpeg)
        {
            Exception last = null;
            string[] chain = new string[AiConfig.FallbackModels.Length + 1];
            chain[0] = AiConfig.Model;
            Array.Copy(AiConfig.FallbackModels, 0, chain, 1, AiConfig.FallbackModels.Length);

            for (int i = 0; i < chain.Length; i++)
            {
                try
                {
                    return await AskOnceAsync(game, prompt, imageJpeg, chain[i]).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    last = ex;
                    if (IsLicenseError(ex.Message)) throw;
                }
            }

            if (last != null) throw last;
            throw new InvalidOperationException("AI недоступен");
        }

        private static bool IsLicenseError(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            return message.IndexOf("Неверный ключ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   message.IndexOf("другом ПК", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   message.IndexOf("Доступ запрещён", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static async Task<AiReply> AskOnceAsync(string game, string prompt, byte[] imageJpeg, string model)
        {
            if (!License.IsSessionValid)
            {
                throw new InvalidOperationException("Лицензия не подтверждена — активируйте ключ заново");
            }

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["game"] = game == null ? "" : game;
            string userPrompt = prompt == null ? "" : prompt.Trim();
            if (userPrompt.Length > 2000) userPrompt = userPrompt.Substring(0, 2000);
            payload["prompt"] = AiConfig.PromptHint + userPrompt;
            payload["model"] = model;
            payload["system"] = AiConfig.SystemPrompt;
            payload["licenseKey"] = License.Key;
            payload["hwid"] = Hwid.Value;
            if (imageJpeg != null && imageJpeg.Length > 0)
            {
                payload["image"] = Convert.ToBase64String(imageJpeg);
            }

            string json = Serializer.Serialize(payload);
            Stopwatch watch = Stopwatch.StartNew();

            using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await Http.PostAsync(AiConfig.WorkerUrl, content).ConfigureAwait(false))
            {
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                watch.Stop();

                if ((int)response.StatusCode == 403)
                {
                    if (body.IndexOf("HWID_MISMATCH", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new InvalidOperationException("Этот ключ уже активирован на другом ПК!");
                    if (body.IndexOf("INVALID_KEY", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new InvalidOperationException("Неверный ключ доступа");
                    throw new InvalidOperationException("Доступ запрещён: " + body.Trim());
                }

                if (body.IndexOf("KV_NOT_BOUND", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new InvalidOperationException("Сервер не настроен: не привязан KEYS_DB");
                }

                if (!response.IsSuccessStatusCode)
                {
                    string detail = ExtractError(body);
                    string message = "ERR_HTTP " + (int)response.StatusCode;
                    if (!string.IsNullOrEmpty(detail)) message += ": " + detail;
                    throw new InvalidOperationException(message);
                }

                AiReply reply = new AiReply();
                reply.LatencyMs = watch.ElapsedMilliseconds;
                reply.Model = "";
                reply.Answer = ExtractAnswer(body, out reply.Model);
                if (string.IsNullOrEmpty(reply.Model)) reply.Model = AiConfig.Model;
                if (string.IsNullOrEmpty(reply.Answer))
                {
                    throw new InvalidOperationException("ERR_EMPTY: сервер вернул пустой ответ");
                }

                return reply;
            }
        }

        private static string ExtractAnswer(string body, out string model)
        {
            model = "";
            string trimmed = (body == null ? "" : body).Trim();
            if (trimmed.Length == 0) return "";

            if (trimmed[0] == '{' || trimmed[0] == '[')
            {
                object parsed = null;
                try
                {
                    parsed = Serializer.DeserializeObject(trimmed);
                }
                catch
                {
                    return trimmed;
                }

                Dictionary<string, object> dict = parsed as Dictionary<string, object>;
                if (dict != null)
                {
                    model = StringField(dict, "model");

                    string[] keys = new string[] { "answer", "text", "response", "content", "result", "reply", "message" };
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string value = StringField(dict, keys[i]);
                        if (!string.IsNullOrEmpty(value)) return value;
                    }

                    object choicesObject;
                    if (dict.TryGetValue("choices", out choicesObject))
                    {
                        string fromChoices = FromChoices(choicesObject);
                        if (!string.IsNullOrEmpty(fromChoices)) return fromChoices;
                    }

                    if (dict.ContainsKey("error"))
                    {
                        throw new InvalidOperationException(ErrorMessage(dict["error"]));
                    }
                }

                object[] array = parsed as object[];
                if (array != null && array.Length > 0)
                {
                    Dictionary<string, object> first = array[0] as Dictionary<string, object>;
                    if (first != null)
                    {
                        string[] keys = new string[] { "answer", "text", "response", "content" };
                        for (int i = 0; i < keys.Length; i++)
                        {
                            string value = StringField(first, keys[i]);
                            if (!string.IsNullOrEmpty(value)) return value;
                        }
                    }
                }

                return "";
            }

            return trimmed;
        }

        private static string FromChoices(object choicesObject)
        {
            object[] choices = choicesObject as object[];
            if (choices == null || choices.Length == 0) return "";

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null) return "";

            if (first.ContainsKey("message"))
            {
                Dictionary<string, object> message = first["message"] as Dictionary<string, object>;
                if (message != null)
                {
                    string content = StringField(message, "content");
                    if (!string.IsNullOrEmpty(content)) return content;
                }
            }

            return StringField(first, "text");
        }

        private static string StringField(Dictionary<string, object> dict, string key)
        {
            object value;
            if (!dict.TryGetValue(key, out value)) return "";
            if (value == null) return "";
            string text = value as string;
            if (text == null) return "";
            return text.Trim();
        }

        private static string ExtractError(string body)
        {
            string trimmed = (body == null ? "" : body).Trim();
            if (trimmed.Length == 0) return "";

            try
            {
                Dictionary<string, object> dict = Serializer.DeserializeObject(trimmed) as Dictionary<string, object>;
                if (dict != null)
                {
                    if (dict.ContainsKey("error")) return ErrorMessage(dict["error"]);
                    string message = StringField(dict, "message");
                    if (!string.IsNullOrEmpty(message)) return message;
                }
            }
            catch
            {
            }

            if (trimmed.Length > 300) trimmed = trimmed.Substring(0, 300);
            return trimmed;
        }

        private static string ErrorMessage(object error)
        {
            if (error == null) return "неизвестная ошибка";
            Dictionary<string, object> dict = error as Dictionary<string, object>;
            if (dict != null)
            {
                string message = StringField(dict, "message");
                if (!string.IsNullOrEmpty(message)) return message;
            }
            string text = error as string;
            if (!string.IsNullOrEmpty(text)) return text.Trim();
            return Convert.ToString(error);
        }
    }

    /// <summary>
    /// Вкладка «AI Ассистент» в стиле консоли разработчика (Codex):
    /// лента вывода с плашками кода и кнопкой Copy, приглашение ">" и статус-строка.
    /// </summary>
    internal sealed class AiPage : GamePage
    {
        private static readonly Color BG = Color.FromArgb(13, 14, 18);        // #0D0E12
        private static readonly Color PLATE = Color.FromArgb(20, 22, 29);     // #14161D
        private static readonly Color PLATE_DEEP = Color.FromArgb(14, 16, 20); // #0E1014
        private static readonly Color LINE = Color.FromArgb(38, 41, 54);      // #262936
        private static readonly Color TEXT = Color.FromArgb(226, 232, 240);
        private static readonly Color SOFT = Color.FromArgb(148, 163, 184);   // #8A94A6
        private static readonly Color DIM = Color.FromArgb(94, 103, 119);
        private static readonly Color ACCENT = Color.FromArgb(56, 189, 248);  // #38BDF8
        private static readonly Color GREEN = Color.FromArgb(168, 172, 180);
        private static readonly Color WARN = Color.FromArgb(248, 113, 113);

        private sealed class FeedMessage
        {
            public int Kind;          // 0 — user, 1 — ai, 2 — error
            public string Text;
        }

        private sealed class CopyZone
        {
            public RectangleF Rect;
            public string Text;
        }

        private const string Hint = "ENTER — ОТПРАВИТЬ  ·  SHIFT+ENTER — СТРОКА  ·  + — СКРИНШОТ";

        // Шрифты ленты: обычный, жирный и моноширинный для капсул кода.
        private static readonly Font FeedBody = FontManager.Mono(9.5f, FontStyle.Regular);
        private static readonly Font FeedBold = FontManager.Mono(9.5f, FontStyle.Bold);
        private static readonly Font FeedCode = FontManager.Mono(8.5f, FontStyle.Regular);

        private static readonly Color CODE_BG = Color.FromArgb(28, 32, 41);      // #1C2029
        private static readonly Color CODE_BORDER = Color.FromArgb(42, 48, 61);  // #2A303D
        private static readonly Color BRIGHT = Color.FromArgb(248, 250, 252);    // #F8FAFC
        private static readonly Color CODE_TEXT = Color.FromArgb(226, 232, 240);
        private static readonly Font LockTitle = FontManager.Ui(13f, FontStyle.Bold);

        private readonly List<FeedMessage> _messages = new List<FeedMessage>();
        private readonly List<CopyZone> _copyZones = new List<CopyZone>();

        private readonly TextBox _prompt;
        private readonly CircleButton _plus;
        private readonly CircleButton _send;
        private readonly ContextMenuStrip _menu;
        private readonly ActionButton _buy;
        private readonly ActionButton _enter;
        private readonly ActionButton _activate;
        private readonly ActionButton _cancelKey;
        private readonly TextBox _keyInput;
        private bool _locked;
        private bool _enteringKey;
        private bool _verifying;
        private string _licenseStatus = "";
        private Color _licenseColor = DIM;

        private string _gameName = "";
        private string _lastAnswer = "";

        // Анимация кнопки Copy: ховер и вспышка «скопировано».
        private readonly PacedTimer _copyAnim;
        private RectangleF _copyHover;
        private RectangleF _copyFlashRect;
        private int _copyFlashStart;
        private bool _copyFlashing;
        private string _status = "";
        private Color _statusColor = DIM;
        private long _latency;
        private bool _busy;
        private bool _placeholder = true;
        private bool _scrollToEnd;
        private float _scroll;
        private float _contentHeight;

        // Плавное появление нового ответа: текст раскрывается сверху вниз.
        private int _revealIndex = -1;
        private int _revealStart;
        private float _revealHeight;
        private readonly PacedTimer _revealAnim;

        private Rectangle _attachRect;
        private byte[] _image;
        private string _imageName = "";

        // Скрытая админ-панель (только HWID владельца).
        private AdminPanel _adminPanel;
        private bool _adminOpen;

        public event EventHandler PinRequested;

        public AiPage()
            : base("AI Ассистент", "Консоль · ответ даёт ваш сервер")
        {
            _copyAnim = new PacedTimer();
            _copyAnim.Interval = Anim.FrameMs;
            _copyAnim.Tick += delegate
            {
                Invalidate(Rectangle.Round(Inflate(_copyFlashRect, 12f)));
                Invalidate(Rectangle.Round(Inflate(_copyHover, 8f)));
                if (Anim.Progress(_copyFlashStart, 900) >= 1f)
                {
                    _copyFlashing = false;
                    _copyAnim.Stop();
                    Invalidate();
                }
            };

            _revealAnim = new PacedTimer();
            _revealAnim.Interval = Anim.FrameMs;
            _revealAnim.Tick += delegate
            {
                if (Anim.Progress(_revealStart, 420) >= 1f)
                {
                    _revealAnim.Stop();
                    _revealIndex = -1;
                    _revealHeight = 0f;
                }
                Invalidate();
            };

            _menu = new ContextMenuStrip();
            _menu.BackColor = PLATE;
            _menu.ForeColor = TEXT;
            _menu.ShowImageMargin = false;
            _menu.Font = Theme.Small;
            ToolStripMenuItem copyItem = new ToolStripMenuItem("Копировать последний ответ");
            copyItem.ForeColor = TEXT;
            copyItem.Click += delegate
            {
                if (string.IsNullOrEmpty(_lastAnswer)) return;
                TryClipboard(_lastAnswer);
                SetStatus("ответ скопирован", GREEN);
            };
            ToolStripMenuItem pinItem = new ToolStripMenuItem("Закрепить ответ поверх игры");
            pinItem.ForeColor = TEXT;
            pinItem.Click += delegate { if (PinRequested != null) PinRequested(this, EventArgs.Empty); };
            _menu.Items.Add(copyItem);
            _menu.Items.Add(pinItem);
            ContextMenuStrip = _menu;

            _prompt = new TextBox();
            _prompt.Multiline = true;
            _prompt.MaxLength = 2000;
            _prompt.BorderStyle = BorderStyle.None;
            _prompt.BackColor = PLATE;
            _prompt.ForeColor = SOFT;
            _prompt.Font = Theme.Mono;
            _prompt.Text = "# спросите про игру…";
            _prompt.Enter += delegate
            {
                if (!_placeholder) return;
                _placeholder = false;
                _prompt.Text = "";
                _prompt.ForeColor = TEXT;
            };
            _prompt.Leave += delegate
            {
                if (_prompt.TextLength != 0) return;
                _placeholder = true;
                _prompt.Text = "# спросите про игру…";
                _prompt.ForeColor = SOFT;
            };
            _prompt.KeyDown += OnPromptKeyDown;
            Controls.Add(_prompt);

            _plus = new CircleButton(CircleGlyph.Plus, false);
            _plus.BackColor = PLATE;
            _plus.Click += delegate { PickImage(); };
            Controls.Add(_plus);

            _send = new CircleButton(CircleGlyph.Send, true);
            _send.BackColor = PLATE;
            _send.Click += delegate { BeginSend(); };
            Controls.Add(_send);

            _buy = new ActionButton("КУПИТЬ КЛЮЧ", ActionKind.Soft);
            _buy.Click += delegate { BuyKey(); };
            Controls.Add(_buy);

            _enter = new ActionButton("ВВЕСТИ КЛЮЧ", ActionKind.Primary);
            _enter.Click += delegate { ShowKeyEntry(true); };
            Controls.Add(_enter);

            _keyInput = new TextBox();
            _keyInput.Multiline = true;
            _keyInput.BorderStyle = BorderStyle.None;
            _keyInput.BackColor = PLATE;
            _keyInput.ForeColor = TEXT;
            _keyInput.Font = Theme.Mono;
            _keyInput.Visible = false;
            _keyInput.KeyDown += OnKeyInputKeyDown;
            Controls.Add(_keyInput);

            _activate = new ActionButton("АКТИВИРОВАТЬ", ActionKind.Primary);
            _activate.Click += delegate { BeginActivate(); };
            _activate.Visible = false;
            Controls.Add(_activate);

            _cancelKey = new ActionButton("НАЗАД", ActionKind.Ghost);
            _cancelKey.Click += delegate { ShowKeyEntry(false); };
            _cancelKey.Visible = false;
            Controls.Add(_cancelKey);

            if (AdminGate.IsAdmin)
            {
                _adminPanel = new AdminPanel();
                _adminPanel.Visible = false;
                _adminPanel.Closed += delegate { CloseAdmin(); };
                Controls.Add(_adminPanel);
            }

            License.Load();

            AddMessage(1, "GAMEHELPER // CODEX GAME ENGINE\n" +
                "консоль готова. задайте вопрос по игре — ответ придёт с вашего сервера.\n" +
                "команды и параметры будут в плашках с кнопкой COPY.");

            UpdateLockState();
            SetStatus("READY", GREEN);
        }

        // ---------- публичное ----------

        public void SetGame(string pathOrName)
        {
            string name = GameWatcher.ShortName(pathOrName);
            if (string.IsNullOrEmpty(name)) return;
            if (string.Equals(_gameName, name, StringComparison.OrdinalIgnoreCase)) return;
            _gameName = name;
            LayoutControls();
            Invalidate();
        }

        public void FocusPrompt()
        {
            if (_prompt == null || !_prompt.Visible) return;
            _prompt.Focus();
            _prompt.SelectionStart = _prompt.TextLength;
        }

        public string LastAnswer { get { return _lastAnswer; } }
        public string GameName { get { return _gameName; } }
        public bool AdminVisible { get { return _adminOpen; } }

        /// <summary>Ctrl+Shift+A или чип «АДМИН» — открыть скрытую панель.</summary>
        public void ShowAdmin()
        {
            if (_adminPanel == null) return;
            OpenAdmin();
        }

        public void ToggleAdmin()
        {
            if (_adminPanel == null) return;
            if (_adminOpen) CloseAdmin();
            else OpenAdmin();
        }

        private void OpenAdmin()
        {
            if (_adminPanel == null) return;
            _adminOpen = true;
            _adminPanel.SetBounds(0, 0, Width, Height);
            _adminPanel.Visible = true;
            _adminPanel.BringToFront();
            _adminPanel.Open();
            Invalidate();
        }

        private void CloseAdmin()
        {
            if (_adminPanel == null) return;
            _adminOpen = false;
            _adminPanel.Visible = false;
            FocusPrompt();
            Invalidate();
        }

        private RectangleF AdminChipRect()
        {
            RectangleF feed = FeedRect();
            return new RectangleF(feed.Right - 104f, feed.Y + 12f, 92f, 24f);
        }

        private void DrawAdminChip(Graphics g)
        {
            RectangleF chip = AdminChipRect();
            using (GraphicsPath path = Theme.RoundRect(chip, chip.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Theme.Alpha(Theme.BgDeep, 210))) g.FillPath(b, path);
                using (Pen pen = new Pen(Theme.Alpha(Theme.Accent, 120), 1f)) g.DrawPath(pen, path);
            }
            Theme.DrawTextCentered(g, "АДМИН", Theme.MonoSmall, Theme.AccentBright, chip);
        }

        public override void ApplyPalette()
        {
            BackColor = BG;
            _prompt.BackColor = PLATE;
            _plus.BackColor = PLATE;
            _send.BackColor = PLATE;
            _buy.BackColor = PLATE;
            _enter.BackColor = PLATE;
            Invalidate(true);
        }

        private void SetStatus(string text, Color color)
        {
            _status = text;
            _statusColor = color;
            Invalidate(Rectangle.Round(ComposerRect()));
        }

        // ---------- компоновка ----------

        private RectangleF FeedRect()
        {
            float width = Math.Max(200f, Width - 32f);
            float height = Math.Max(120f, Height - 104f);
            return new RectangleF(16f, 16f, width, height);
        }

        private RectangleF ComposerRect()
        {
            // Только строка ввода: без статус-строки, разделителей и служебных подписей.
            return new RectangleF(16f, Height - 72f, Math.Max(200f, Width - 32f), 56f);
        }

        private void LayoutControls()
        {
            if (_adminPanel != null) _adminPanel.SetBounds(0, 0, Width, Height);

            RectangleF panel = ComposerRect();
            float right = panel.Right;
            _send.SetBounds((int)right - 46, (int)panel.Y + 12, 32, 32);
            _plus.SetBounds((int)right - 84, (int)panel.Y + 15, 26, 26);
            _prompt.SetBounds((int)panel.X + 38, (int)panel.Y + 13, (int)Math.Max(120f, panel.Width - 132f), 30);
            _attachRect = Rectangle.Empty;

            RectangleF card = LockCardRect();
            int buttonTop = (int)card.Bottom - 64;
            int buttonWidth = Math.Max(120, (int)(card.Width / 2f) - 34);
            _buy.SetBounds((int)card.X + 24, buttonTop, buttonWidth, 38);
            _enter.SetBounds((int)card.Right - 24 - buttonWidth, buttonTop, buttonWidth, 38);

            int innerX = (int)card.X + 24;
            int innerWidth = (int)card.Width - 48;
            _keyInput.SetBounds(innerX + 12, (int)card.Y + 136, innerWidth - 24, 26);
            _cancelKey.SetBounds(innerX, buttonTop, buttonWidth, 38);
            _activate.SetBounds(innerX + buttonWidth + 8, buttonTop, innerWidth - buttonWidth - 8, 38);
        }

        private RectangleF LockCardRect()
        {
            float width = Math.Min(620f, Math.Max(360f, Width - 120f));
            return new RectangleF((Width - width) / 2f, Math.Max(24f, (Height - 260f) / 2f - 20f), width, 260f);
        }

        /// <summary>Перечитать состояние лицензии (после серверной проверки).</summary>
        public void RefreshLicenseState()
        {
            bool wasLocked = _locked;
            UpdateLockState();
            if (!_locked && wasLocked) FocusPrompt();
        }

        private void UpdateLockState()
        {
            _locked = !License.IsSessionValid;
            bool entry = _locked && _enteringKey;

            _prompt.Visible = !_locked;
            _plus.Visible = !_locked;
            _send.Visible = !_locked;

            _buy.Visible = _locked && !entry;
            _enter.Visible = _locked && !entry;
            _keyInput.Visible = entry;
            _activate.Visible = entry;
            _cancelKey.Visible = entry;

            LayoutControls();
            Invalidate();
        }

        private void ShowKeyEntry(bool on)
        {
            _enteringKey = on;
            _licenseStatus = "";
            _licenseColor = DIM;
            _keyInput.Text = "";
            UpdateLockState();
            if (on)
            {
                _keyInput.Focus();
                _keyInput.SelectionStart = _keyInput.TextLength;
            }
        }

        private void OnKeyInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                ShowKeyEntry(false);
                return;
            }

            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            BeginActivate();
        }

        private async void BeginActivate()
        {
            if (_verifying || !_enteringKey) return;

            string key = _keyInput.Text == null ? "" : _keyInput.Text.Trim();
            if (key.Length < 8)
            {
                _licenseStatus = "НЕВЕРНЫЙ КЛЮЧ ДОСТУПА";
                _licenseColor = WARN;
                Invalidate();
                return;
            }

            _verifying = true;
            _activate.EnabledLook = false;
            _activate.Invalidate();
            _licenseStatus = "ПРОВЕРЯЮ КЛЮЧ…";
            _licenseColor = ACCENT;
            Invalidate();

            LicenseCheck check = await License.VerifyAsync(key);

            _verifying = false;
            _activate.EnabledLook = true;
            _activate.Invalidate();

            if (!check.Ok)
            {
                string message = check.Message == null ? "" : check.Message.ToUpperInvariant();
                if (message.Length > 76) message = message.Substring(0, 76) + "…";
                _licenseStatus = message;
                _licenseColor = WARN;
                Invalidate();
                _keyInput.Focus();
                _keyInput.SelectAll();
                return;
            }

            License.Activate(key.ToUpperInvariant());
            _enteringKey = false;
            UpdateLockState();
            SetStatus("LICENSE OK", GREEN);
            FocusPrompt();
        }

        private void BuyKey()
        {
            try { Process.Start(License.BuyUrl); }
            catch (Exception ex) { SetStatus("ERR_LINK — " + ex.Message, WARN); }
        }


        private void DrawLockCard(Graphics g)
        {
            RectangleF card = LockCardRect();
            DrawPlate(g, card, PLATE);

            Theme.DrawText(g, "GAMEHELPER // LICENSE", Theme.MonoSmall, ACCENT, card.X + 24f, card.Y + 22f);
            Theme.DrawText(g, _enteringKey ? "ВВЕДИТЕ КЛЮЧ ДОСТУПА" : "AI-АССИСТЕНТ ДОСТУПЕН ПО КЛЮЧУ",
                LockTitle, TEXT, card.X + 24f, card.Y + 44f);

            if (_enteringKey)
            {
                Theme.DrawText(g, "формат GH-TRIAL-XXXX-XXXX  ·  HWID " + Hwid.Value,
                    Theme.MonoSmall, DIM, card.X + 24f, card.Y + 84f);

                RectangleF field = new RectangleF(card.X + 24f, card.Y + 126f, card.Width - 48f, 40f);
                using (GraphicsPath path = Theme.RoundRect(field, Theme.RadiusSmall))
                {
                    using (SolidBrush b = new SolidBrush(PLATE_DEEP)) g.FillPath(b, path);
                    using (Pen p = new Pen(_keyInput.Focused ? Theme.Alpha(ACCENT, 170) : LINE, 1f)) g.DrawPath(p, path);
                }

                if (!string.IsNullOrEmpty(_licenseStatus))
                {
                    Theme.DrawText(g, _licenseStatus, Theme.MonoSmall, _licenseColor, card.X + 24f, card.Y + 174f);
                }
                else
                {
                    Theme.DrawText(g, "ключ активируется один раз и привязывается к этому ПК",
                        Theme.MonoSmall, DIM, card.X + 24f, card.Y + 174f);
                }
                return;
            }

            float y = DrawWrapped(g, "Ключ активируется один раз и привязывается к этому компьютеру. Повторный вход разрешён только с него.",
                Theme.Small, SOFT, card.X + 24f, card.Y + 84f, card.Width - 48f);

            Theme.DrawText(g, "HWID  " + Hwid.Value, Theme.MonoSmall, DIM, card.X + 24f, y + 8f);
            Theme.DrawText(g, "подписанный конверт · DPAPI + HMAC · привязан к HWID", Theme.MonoSmall, DIM, card.X + 24f, y + 28f);
            Theme.DrawText(g, "ключ перепроверяется на сервере при старте и каждые 30 минут", Theme.MonoSmall, DIM, card.X + 24f, y + 46f);

            string notice = License.Notice;
            if (!string.IsNullOrEmpty(notice))
            {
                Theme.DrawText(g, notice, Theme.MonoSmall, WARN, card.X + 24f, y + 68f);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutControls();
            Invalidate();
        }

        // ---------- отправка ----------

        private void OnPromptKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            if (e.Shift) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            BeginSend();
        }

        private void BeginSend()
        {
            if (_busy)
            {
                SetStatus("BUSY — запрос уже выполняется", SOFT);
                return;
            }

            // Ключ перепроверяется перед каждым запросом: просто снять
            // замок в интерфейсе недостаточно — запрос всё равно не уйдёт.
            if (!License.IsSessionValid)
            {
                UpdateLockState();
                SetStatus(License.Revoked ? "LICENSE REVOKED" : "LICENSE EXPIRED", WARN);
                return;
            }

            string text = _placeholder ? "" : (_prompt.Text == null ? "" : _prompt.Text.Trim());
            if (text.Length == 0 && _image == null)
            {
                SetStatus("ERR_EMPTY — напишите вопрос", WARN);
                return;
            }
            if (text.Length == 0) text = "Что можно улучшить в этой игре по скриншоту?";

            string game = _gameName;
            byte[] image = _image;
            string imageName = _imageName;

            _busy = true;
            _send.Busy = true;
            // Поле остаётся в фокусе: плейсхолдер здесь не возвращаем, иначе
            // следующий вопрос попадал в текст-заглушку и считался пустым.
            _placeholder = false;
            _prompt.Text = "";
            _prompt.ForeColor = TEXT;
            _image = null;
            _imageName = "";
            _attachRect = Rectangle.Empty;

            AddMessage(0, imageName.Length > 0 ? text + "\n[скриншот: " + imageName + "]" : text);
            SetStatus("RUNNING…", ACCENT);
            SendRequest(game, text, image);
        }

        private async void SendRequest(string game, string prompt, byte[] image)
        {
            try
            {
                AiReply reply = await AiClient.AskAsync(game, prompt, image);
                string answer = Sanitize(reply.Answer);
                _lastAnswer = answer;
                _latency = reply.LatencyMs;
                AddMessage(1, answer);
                SetStatus("DONE — " + reply.LatencyMs + " ms", GREEN);
            }
            catch (Exception ex)
            {
                _latency = 0;
                AddMessage(2, ex.Message);
                SetStatus("FAILED", WARN);

                if (!License.IsSessionValid)
                {
                    UpdateLockState();
                }
            }
            finally
            {
                _busy = false;
                _send.Busy = false;
                LayoutControls();
                Invalidate();
            }
        }

        private void AddMessage(int kind, string text)
        {
            FeedMessage message = new FeedMessage();
            message.Kind = kind;
            message.Text = text ?? "";
            _messages.Add(message);
            _scrollToEnd = true;

            if (kind == 1 && Anim.Smooth)
            {
                _revealIndex = _messages.Count - 1;
                _revealStart = Environment.TickCount;
                _revealHeight = 0f;
                _revealAnim.Start();
            }

            Invalidate();
        }

        /// <summary>Убирает служебные токены [ACTION:…] и пустые хвосты из ответа.</summary>
        private static string Sanitize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            string clean = Regex.Replace(text, @"\[\s*ACTION\s*:[^\]]*\]", "", RegexOptions.IgnoreCase);
            string[] lines = clean.Replace("\r\n", "\n").Split('\n');
            StringBuilder builder = new StringBuilder();
            bool inCode = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    inCode = !inCode;
                    builder.AppendLine(line);
                    continue;
                }

                if (!inCode)
                {
                    line = Regex.Replace(line, @"\(\s*\)", "");
                    line = Regex.Replace(line, @"\s+([.,;:!?])", "$1");
                    line = Regex.Replace(line, @"[ \t]{2,}", " ");
                    line = line.TrimEnd();
                }

                builder.AppendLine(line);
            }

            clean = Regex.Replace(builder.ToString(), @"\n{3,}", "\n\n");
            return clean.Trim();
        }

        // ---------- скриншот ----------

        private void PickImage()
        {
            if (_busy) return;

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Скриншот игры";
                dialog.Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Все файлы|*.*";
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;

                try
                {
                    _image = ToJpeg(dialog.FileName, 1280);
                    _imageName = Path.GetFileName(dialog.FileName);
                    SetStatus("ATTACHED — " + _imageName, GREEN);
                    Invalidate();
                }
                catch (Exception ex)
                {
                    SetStatus("ERR_FILE — " + ex.Message, WARN);
                }
            }
        }

        private static byte[] ToJpeg(string path, int maxSide)
        {
            using (Image source = Image.FromFile(path))
            {
                float scale = 1f;
                if (source.Width > maxSide || source.Height > maxSide)
                {
                    scale = Math.Min((float)maxSide / source.Width, (float)maxSide / source.Height);
                }

                int targetWidth = Math.Max(1, (int)(source.Width * scale));
                int targetHeight = Math.Max(1, (int)(source.Height * scale));

                using (Bitmap bitmap = new Bitmap(targetWidth, targetHeight))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(source, 0, 0, targetWidth, targetHeight);
                    }

                    using (MemoryStream stream = new MemoryStream())
                    {
                        ImageCodecInfo encoder = null;
                        ImageCodecInfo[] encoders = ImageCodecInfo.GetImageEncoders();
                        for (int i = 0; i < encoders.Length; i++)
                        {
                            if (encoders[i].FormatID == ImageFormat.Jpeg.Guid) { encoder = encoders[i]; break; }
                        }

                        if (encoder != null)
                        {
                            using (EncoderParameters parameters = new EncoderParameters(1))
                            {
                                parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                                bitmap.Save(stream, encoder, parameters);
                            }
                        }
                        else
                        {
                            bitmap.Save(stream, ImageFormat.Jpeg);
                        }

                        return stream.ToArray();
                    }
                }
            }
        }

        private static void TryClipboard(string text)
        {
            try { Clipboard.SetText(text); }
            catch { }
        }

        // ---------- прокрутка ----------

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            RectangleF feed = FeedRect();
            if (!feed.Contains(e.Location))
            {
                base.OnMouseWheel(e);
                return;
            }

            _scroll -= e.Delta * 0.6f;
            ClampScroll(feed);
            Invalidate(Rectangle.Round(feed));
            base.OnMouseWheel(e);
        }

        private void ClampScroll(RectangleF feed)
        {
            float max = Math.Max(0f, _contentHeight - (feed.Height - 24f));
            if (_scroll < 0f) _scroll = 0f;
            if (_scroll > max) _scroll = max;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _adminPanel != null && !_adminOpen &&
                AdminChipRect().Contains(e.Location))
            {
                OpenAdmin();
                return;
            }

            if (_locked)
            {
                base.OnMouseDown(e);
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                for (int i = 0; i < _copyZones.Count; i++)
                {
                    RectangleF rect = _copyZones[i].Rect;
                    if (!rect.Contains(e.Location)) continue;

                    TryClipboard(_copyZones[i].Text);
                    SetStatus("COPIED — " + Shorten(_copyZones[i].Text, 40), GREEN);
                    _copyFlashRect = _copyZones[i].Rect;
                    _copyFlashStart = Environment.TickCount;
                    _copyFlashing = true;
                    _copyAnim.Start();
                    Invalidate(Rectangle.Round(Inflate(_copyFlashRect, 12f)));
                    return;
                }

                if (!_attachRect.IsEmpty && _attachRect.Contains(e.Location) && _image != null)
                {
                    _image = null;
                    _imageName = "";
                    _attachRect = Rectangle.Empty;
                    SetStatus("скриншот убран", DIM);
                    Invalidate();
                    return;
                }
            }

            base.OnMouseDown(e);
        }

        private static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string line = text.Replace("\r", " ").Replace("\n", " ");
            if (line.Length <= max) return line;
            return line.Substring(0, max) + "…";
        }

        // ---------- отрисовка ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BG);

            if (_locked)
            {
                _copyZones.Clear();
                DrawLockCard(g);
                if (_adminPanel != null && !_adminOpen) DrawAdminChip(g);
                return;
            }

            RectangleF feed = FeedRect();
            DrawPlate(g, feed, PLATE);
            DrawComposer(g);
            if (_adminPanel != null && !_adminOpen) DrawAdminChip(g);

            float visible = feed.Height - 24f;
            bool scrollToEnd = _scrollToEnd;
            _scrollToEnd = false;

            RectangleF old = g.ClipBounds;
            g.SetClip(new RectangleF(feed.X + 1f, feed.Y + 1f, feed.Width - 2f, feed.Height - 2f));

            _copyZones.Clear();
            float x = feed.X + 16f;
            float width = feed.Width - 32f;
            // Прокрутка считается в координатах, без Transform: иначе область
            // отсечения уезжает вместе с текстом и он рисуется над карточкой.
            float y = feed.Y + 14f - _scroll;

            for (int i = 0; i < _messages.Count; i++)
            {
                if (i == _revealIndex && Anim.Progress(_revealStart, 420) < 1f)
                {
                    if (_revealHeight <= 0f)
                    {
                        // Первый кадр: только измеряем высоту, текст пока не показываем.
                        GraphicsState measure = g.Save();
                        g.SetClip(new RectangleF(x, y, width, 0f), CombineMode.Intersect);
                        float end = DrawMessage(g, _messages[i], x, y, width);
                        g.Restore(measure);
                        _revealHeight = Math.Max(1f, end - y);
                        y = end;
                    }
                    else
                    {
                        float t = Anim.EaseOutCubic(Anim.Progress(_revealStart, 420));
                        GraphicsState reveal = g.Save();
                        g.SetClip(new RectangleF(x, y, width, _revealHeight * t), CombineMode.Intersect);
                        float end = DrawMessage(g, _messages[i], x, y, width);
                        g.Restore(reveal);
                        y = end;
                    }
                }
                else
                {
                    y = DrawMessage(g, _messages[i], x, y, width);
                }
                y += 14f;
            }

            _contentHeight = y - feed.Y + 8f + _scroll;

            g.SetClip(old);

            if (scrollToEnd)
            {
                float target = Math.Max(0f, _contentHeight - visible);
                if (Math.Abs(target - _scroll) > 0.5f)
                {
                    _scroll = target;
                    Invalidate();
                }
            }

            DrawScrollbar(g, feed);
            g.ResetClip();
        }

        private float DrawMessage(Graphics g, FeedMessage message, float x, float y, float width)
        {
            string label = message.Kind == 0 ? "> YOU" : (message.Kind == 1 ? "AI" : "ERR");
            Color labelColor = message.Kind == 0 ? ACCENT : (message.Kind == 1 ? GREEN : WARN);
            Theme.DrawText(g, label, Theme.MonoSmall, labelColor, x, y);
            y += 18f;

            List<Block> blocks = ParseBlocks(message.Text);
            for (int i = 0; i < blocks.Count; i++)
            {
                Block block = blocks[i];
                switch (block.Kind)
                {
                    case 2:
                        y = DrawCode(g, block.Text, x, y, width);
                        break;
                    case 1:
                        y += 2f;
                        Theme.DrawText(g, block.Text.ToUpperInvariant(), Theme.MonoBold, ACCENT, x, y);
                        y += 18f;
                        break;
                    case 3:
                        Theme.DrawText(g, "\u2022", Theme.MonoBold, ACCENT, x + 2f, y);
                        y = DrawRich(g, block.Text, x + 16f, y, width - 16f);
                        y += 4f;
                        break;
                    case 4:
                        if (i > 0 && blocks[i - 1].Kind != 4) y += 4f;
                        Theme.DrawText(g, block.Number + ".", Theme.MonoBold, ACCENT, x, y);
                        y = DrawRich(g, block.Text, x + 24f, y, width - 24f);
                        y += 7f;
                        break;
                    default:
                        y = DrawRich(g, block.Text, x, y, width);
                        y += 10f;
                        break;
                }
            }

            return y;
        }

        /// <summary>Инлайн-Markdown: **жирный**, `код` в капсуле, перенос по словам.</summary>
        private float DrawRich(Graphics g, string text, float x, float y, float width)
        {
            List<Inline> tokens = ParseInline(text);
            if (tokens.Count == 0) return y;

            float lineHeight = FeedBody.GetHeight(g) + 3f;
            float spaceWidth = g.MeasureString(" ", FeedBody).Width;
            float cx = x;
            float lineY = y;
            bool filled = false;

            for (int t = 0; t < tokens.Count; t++)
            {
                Inline token = tokens[t];

                if (token.Kind == 2)
                {
                    float codeWidth = g.MeasureString(token.Text, FeedCode).Width + 12f;
                    if (filled && cx + codeWidth > x + width)
                    {
                        cx = x;
                        lineY += lineHeight;
                        filled = false;
                    }
                    DrawInlineCode(g, token.Text, cx, lineY, codeWidth, lineHeight);
                    cx += codeWidth + spaceWidth;
                    filled = true;
                    continue;
                }

                Font font = token.Kind == 1 ? FeedBold : FeedBody;
                Color color = token.Kind == 1 ? BRIGHT : TEXT;   // 3 — курсив: без звёздочек
                string[] words = token.Text.Split(' ');

                for (int w = 0; w < words.Length; w++)
                {
                    string word = words[w];
                    if (word.Length == 0) continue;

                    float wordWidth = g.MeasureString(word, font).Width;
                    if (filled && cx + wordWidth > x + width)
                    {
                        cx = x;
                        lineY += lineHeight;
                        filled = false;
                    }

                    using (SolidBrush brush = new SolidBrush(color))
                    {
                        g.DrawString(word, font, brush, cx, lineY + 1f);
                    }

                    cx += wordWidth + spaceWidth;
                    filled = true;
                }
            }

            return lineY + lineHeight;
        }

        private void DrawInlineCode(Graphics g, string text, float x, float y, float codeWidth, float lineHeight)
        {
            RectangleF capsule = new RectangleF(x, y + 1f, codeWidth, lineHeight - 3f);
            using (GraphicsPath path = Theme.RoundRect(capsule, 4f))
            {
                using (SolidBrush fill = new SolidBrush(CODE_BG)) g.FillPath(fill, path);
                using (Pen pen = new Pen(CODE_BORDER, 1f)) g.DrawPath(pen, path);
            }
            using (SolidBrush brush = new SolidBrush(CODE_TEXT))
            {
                g.DrawString(text, FeedCode, brush, x + 6f, y + 0.5f);
            }

            CopyZone zone = new CopyZone();
            zone.Rect = capsule;
            zone.Text = text;
            _copyZones.Add(zone);
        }

        private float DrawWrapped(Graphics g, string text, Font font, Color color, float x, float y, float width)
        {
            if (string.IsNullOrEmpty(text)) return y;
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Word;
                SizeF size = g.MeasureString(text, font, new SizeF(width, 20000f), sf);
                using (SolidBrush b = new SolidBrush(color))
                {
                    g.DrawString(text, font, b, new RectangleF(x, y, width, size.Height), sf);
                }
                return y + size.Height + 2f;
            }
        }

        private float DrawCode(Graphics g, string code, float x, float y, float width)
        {
            Font font = FeedCode;
            string text = code.Replace("\r\n", "\n").Trim('\n');
            if (text.Length == 0) text = " ";

            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.Word;
                SizeF size = g.MeasureString(text, font, new SizeF(width - 112f, 20000f), sf);
                float height = Math.Max(34f, size.Height + 22f);
                RectangleF plate = new RectangleF(x, y, width, height);

                using (GraphicsPath path = Theme.RoundRect(plate, 8f))
                {
                    using (SolidBrush fill = new SolidBrush(CODE_BG)) g.FillPath(fill, path);
                    using (Pen pen = new Pen(CODE_BORDER, 1f)) g.DrawPath(pen, path);
                }

                using (SolidBrush b = new SolidBrush(CODE_TEXT))
                {
                    g.DrawString(text, font, b, new RectangleF(plate.X + 12f, plate.Y + 11f, plate.Width - 112f, size.Height), sf);
                }

                RectangleF copy = DrawCopyButton(g, plate);

                CopyZone zone = new CopyZone();
                zone.Rect = copy;
                zone.Text = text;
                _copyZones.Add(zone);

                return y + height + 6f;
            }
        }

        /// <summary>Кнопка COPY: плавный ховер и зелёная вспышка «СКОПИРОВАНО» после клика.</summary>
        private RectangleF DrawCopyButton(Graphics g, RectangleF plate)
        {
            RectangleF copy = new RectangleF(plate.Right - 60f, plate.Y + 7f, 50f, 18f);
            bool flash = _copyFlashing && SameRect(_copyFlashRect, copy);
            bool hover = !_copyHover.IsEmpty && SameRect(_copyHover, copy);

            if (flash)
            {
                float t = Anim.Progress(_copyFlashStart, 900);
                float grow = Anim.EaseOutCubic(Math.Min(1f, t * 2.2f));
                float fade = 1f - Math.Max(0f, t - 0.6f) / 0.4f;
                int alpha = (int)(255f * Math.Max(0f, fade));
                float width = 50f + 70f * grow;
                RectangleF pill = new RectangleF(copy.Right - width, copy.Y - 1f, width, copy.Height + 2f);

                if (alpha > 8)
                {
                    Theme.DrawGlow(g, pill, 9f, GREEN, (int)(70f * alpha / 255f), 5f);
                    using (GraphicsPath p = Theme.RoundRect(pill, 9f))
                    {
                        using (SolidBrush b = new SolidBrush(Theme.Alpha(GREEN, (int)(52f * alpha / 255f)))) g.FillPath(b, p);
                        using (Pen pen = new Pen(Theme.Alpha(GREEN, alpha), 1f)) g.DrawPath(pen, p);
                    }
                    Theme.DrawTextCentered(g, "СКОПИРОВАНО", Theme.MonoSmall,
                        Theme.Alpha(Color.FromArgb(198, 245, 226), alpha), pill);
                }
                return copy;
            }

            Color fill = PLATE;
            Color border = LINE;
            Color textColor = ACCENT;
            if (hover)
            {
                fill = Theme.Alpha(ACCENT, 26);
                border = Theme.Alpha(ACCENT, 150);
                textColor = Color.FromArgb(186, 230, 253);
            }

            RectangleF rect = hover ? Inflate(copy, 1f) : copy;
            using (GraphicsPath path = Theme.RoundRect(rect, 9f))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, path);
            }
            Theme.DrawTextCentered(g, "COPY", Theme.MonoSmall, textColor, rect);
            return copy;
        }

        private static bool SameRect(RectangleF a, RectangleF b)
        {
            return Math.Abs(a.X - b.X) < 0.5f && Math.Abs(a.Y - b.Y) < 0.5f &&
                   Math.Abs(a.Width - b.Width) < 0.5f && Math.Abs(a.Height - b.Height) < 0.5f;
        }

        private static RectangleF Inflate(RectangleF rect, float amount)
        {
            rect.Inflate(amount, amount);
            return rect;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            RectangleF hover = RectangleF.Empty;
            for (int i = 0; i < _copyZones.Count; i++)
            {
                RectangleF rect = _copyZones[i].Rect;
                if (rect.Contains(e.Location)) { hover = _copyZones[i].Rect; break; }
            }

            if (!SameRect(hover, _copyHover))
            {
                Rectangle old = Rectangle.Round(Inflate(_copyHover, 8f));
                _copyHover = hover;
                Invalidate(old);
                Invalidate(Rectangle.Round(Inflate(_copyHover, 8f)));
                Cursor = hover.IsEmpty ? Cursors.IBeam : Cursors.Hand;
            }

            base.OnMouseMove(e);
        }

        private void DrawScrollbar(Graphics g, RectangleF feed)
        {
            float visible = feed.Height - 24f;
            if (_contentHeight <= visible + 1f) return;

            float trackX = feed.Right - 7f;
            float trackTop = feed.Y + 10f;
            float trackHeight = feed.Height - 20f;
            float thumbHeight = Math.Max(26f, trackHeight * (visible / _contentHeight));
            float max = Math.Max(1f, _contentHeight - visible);
            float thumbTop = trackTop + (trackHeight - thumbHeight) * Math.Min(1f, _scroll / max);

            using (SolidBrush track = new SolidBrush(Color.FromArgb(26, 28, 36)))
            {
                g.FillRectangle(track, trackX, trackTop, 3f, trackHeight);
            }
            using (SolidBrush thumb = new SolidBrush(Color.FromArgb(58, 63, 78)))
            {
                g.FillRectangle(thumb, trackX, thumbTop, 3f, thumbHeight);
            }
        }

        private void DrawComposer(Graphics g)
        {
            RectangleF panel = ComposerRect();
            DrawPlate(g, panel, PLATE);

            Theme.DrawText(g, ">", Theme.MonoBold, ACCENT, panel.X + 16f, panel.Y + 19f);

            if (_image != null && _imageName.Length > 0)
            {
                _attachRect = new Rectangle((int)panel.X + 38, (int)panel.Y - 26, 260, 20);
                Theme.DrawText(g, "ATTACHED " + Shorten(_imageName, 28) + "  (клик — убрать)",
                    Theme.MonoSmall, GREEN, _attachRect.X, _attachRect.Y);
            }
        }

        private static void DrawPlate(Graphics g, RectangleF rect, Color fill)
        {
            // Заливка ровно тем же цветом, что у поля ввода и круглых кнопок:
            // иначе их прямоугольные фоны проступают на плашке как «квадратики».
            using (GraphicsPath path = Theme.RoundRect(rect, Theme.CardRadius))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
            }
            using (GraphicsPath path = Theme.RoundRect(rect, Theme.CardRadius))
            using (Pen pen = new Pen(Color.FromArgb(18, 255, 255, 255), 1f))
            {
                g.DrawPath(pen, path);
            }
        }

        // ---------- парсинг ответа ----------

        private sealed class Block
        {
            public int Kind;   // 0 — абзац, 1 — подзаголовок, 2 — блок кода, 3 — маркер, 4 — нумерованный
            public string Text;
            public int Number;
        }

        private sealed class Inline
        {
            public int Kind;   // 0 — обычный, 1 — жирный, 2 — инлайн-код
            public string Text;
        }

        private static List<Block> ParseBlocks(string text)
        {
            List<Block> blocks = new List<Block>();
            if (string.IsNullOrEmpty(text)) return blocks;

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            StringBuilder buffer = new StringBuilder();
            StringBuilder code = new StringBuilder();
            bool inCode = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    if (inCode)
                    {
                        if (code.Length > 0) AddBlock(blocks, 2, code.ToString().TrimEnd(), 0);
                        code.Length = 0;
                        inCode = false;
                    }
                    else
                    {
                        Flush(blocks, buffer);
                        inCode = true;
                    }
                    continue;
                }

                if (inCode)
                {
                    code.AppendLine(line);
                    continue;
                }

                if (trimmed.Length == 0)
                {
                    Flush(blocks, buffer);
                    continue;
                }

                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    Flush(blocks, buffer);
                    AddBlock(blocks, 1, trimmed.TrimStart('#', ' ').Trim(), 0);
                    continue;
                }

                if (IsBullet(trimmed))
                {
                    Flush(blocks, buffer);
                    AddBlock(blocks, 3, trimmed.Substring(2).Trim(), 0);
                    continue;
                }

                int number;
                if (TryNumbered(trimmed, out number))
                {
                    Flush(blocks, buffer);
                    AddBlock(blocks, 4, StripNumber(trimmed), number);
                    continue;
                }

                if (buffer.Length > 0) buffer.Append(' ');
                buffer.Append(trimmed);
            }

            if (inCode && code.Length > 0) AddBlock(blocks, 2, code.ToString().TrimEnd(), 0);
            Flush(blocks, buffer);
            return blocks;
        }

        private static bool IsBullet(string line)
        {
            return line.StartsWith("- ", StringComparison.Ordinal) ||
                   line.StartsWith("* ", StringComparison.Ordinal) ||
                   line.StartsWith("\u2022 ", StringComparison.Ordinal);
        }

        private static bool TryNumbered(string line, out int number)
        {
            number = 0;
            int i = 0;
            while (i < line.Length && i < 3 && char.IsDigit(line[i])) i++;
            if (i == 0 || i >= line.Length) return false;
            if (line[i] != '.' && line[i] != ')') return false;
            if (i + 1 >= line.Length || line[i + 1] != ' ') return false;
            return int.TryParse(line.Substring(0, i), out number);
        }

        private static string StripNumber(string line)
        {
            int i = 0;
            while (i < line.Length && char.IsDigit(line[i])) i++;
            int start = Math.Min(line.Length, i + 2);
            return line.Substring(start).Trim();
        }

        private static List<Inline> ParseInline(string text)
        {
            List<Inline> tokens = new List<Inline>();
            if (string.IsNullOrEmpty(text)) return tokens;

            StringBuilder plain = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (end > i + 2)
                    {
                        if (plain.Length > 0) { AddInline(tokens, 0, plain.ToString()); plain.Length = 0; }
                        AddInline(tokens, 1, text.Substring(i + 2, end - i - 2));
                        i = end + 2;
                        continue;
                    }
                }

                if (text[i] == '*' && (i + 1 >= text.Length || text[i + 1] != '*'))
                {
                    int end = text.IndexOf('*', i + 1);
                    if (end > i + 1)
                    {
                        if (plain.Length > 0) { AddInline(tokens, 0, plain.ToString()); plain.Length = 0; }
                        AddInline(tokens, 3, text.Substring(i + 1, end - i - 1));
                        i = end + 1;
                        continue;
                    }
                }

                if (text[i] == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i + 1)
                    {
                        if (plain.Length > 0) { AddInline(tokens, 0, plain.ToString()); plain.Length = 0; }
                        AddInline(tokens, 2, text.Substring(i + 1, end - i - 1));
                        i = end + 1;
                        continue;
                    }
                }

                plain.Append(text[i]);
                i++;
            }

            if (plain.Length > 0) AddInline(tokens, 0, plain.ToString());
            return tokens;
        }

        private static void AddInline(List<Inline> tokens, int kind, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Inline token = new Inline();
            token.Kind = kind;
            token.Text = text;
            tokens.Add(token);
        }

        private static void Flush(List<Block> blocks, StringBuilder buffer)
        {
            if (buffer.Length == 0) return;
            AddBlock(blocks, 0, buffer.ToString().Trim(), 0);
            buffer.Length = 0;
        }

        private static void AddBlock(List<Block> blocks, int kind, string text, int number)
        {
            if (string.IsNullOrEmpty(text)) return;
            Block block = new Block();
            block.Kind = kind;
            block.Text = text;
            block.Number = number;
            blocks.Add(block);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _menu != null) _menu.Dispose();
            base.Dispose(disposing);
        }
    }
}
