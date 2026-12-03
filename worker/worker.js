/**
 * GameHelper AI Worker: лицензии, лимиты и админ-API.
 *
 * POST { licenseKey, hwid, action: "verify" }
 *   -> 200 "VALID" | 403 "INVALID_KEY" | 403 "HWID_MISMATCH" | 403 "BLOCKED"
 *
 * POST { licenseKey, hwid, game, prompt, image?, model? }
 *   -> { answer, model } | 403 "BLOCKED" | 429 "LIMIT <sec>" | 429 "IP_LIMIT"
 *
 * POST { action: "admin", adminToken, op: "state|gen|block|unblock|bonus|limit|reset|del", ... }
 *   -> { ok: true, ... }
 *
 * Всё состояние лежит в KV binding KEYS_DB:
 *   k:<КЛЮЧ>      -> { key, hwid, plan, limit, extra, used, day, blocked, created, lastSeen }
 *   ip:<IP>:<день> -> счётчик запросов с одного адреса за сутки (TTL 2 дня)
 */

const GROQ_URL = "https://api.groq.com/openai/v1/chat/completions";
const GROQ_MODELS = "https://api.groq.com/openai/v1/models";
const DEFAULT_MODEL = "llama-3.1-8b-instant";
const MAX_TOKENS = 1024;

/** Админский токен: тот же зашит в клиенте GameHelper (AdminApi). */
const ADMIN_TOKEN = "8f3c1d9a5e7b2c40d6a1f9e3b7c5d204ab6d17e5";
/** HWID владельца: его ключ всегда безлимитный. */
const ADMIN_HWID = "6734-E901-EC2C-FA7E";

/** Сутки считаются по UTC, чтобы не зависеть от часового пояса клиента. */
const DEFAULT_DAILY_LIMIT = 20;
const DEFAULT_IP_LIMIT = 60;
const MAX_GEN_BATCH = 20;

/** Релизы обновлений: метаданные рядом с самим exe, оба лежат в KV. */
const RELEASE_META_KEY = "rel:meta";
const RELEASE_BIN_KEY = "rel:bin";
const MAX_RELEASE_BYTES = 12 * 1024 * 1024;

/** 10 стартовых ключей: каждый активируется ровно один раз на одном ПК. */
const ALLOWED_KEYS = [
  "GH-TRIAL-7K2M-9QX4",
  "GH-TRIAL-3F8N-6TZP",
  "GH-TRIAL-5R1C-8WHM",
  "GH-TRIAL-9J4V-2LKB",
  "GH-TRIAL-6D7T-4NRS",
  "GH-TRIAL-2Q9W-5XGF",
  "GH-TRIAL-8Y3H-1MVC",
  "GH-TRIAL-4B6K-7PLD",
  "GH-TRIAL-1S5Z-3RTN",
  "GH-TRIAL-0C8J-6QWE"
];

const TEXT_MODELS = [
  "llama-3.1-8b-instant",
  "openai/gpt-oss-20b",
  "openai/gpt-oss-120b",
  "meta-llama/llama-4-scout-17b-16e-instruct"
];

const DEFAULT_SYSTEM_PROMPT = [
  "Ты — технический игровой ассистент Codex в программе GameHelper.",
  "Отвечай ТОЛЬКО на русском языке: ни одного английского слова, кроме команд консоли",
  "и названий файлов внутри обратных кавычек; названия пресетов и кнопок GameHelper",
  "пиши по-русски, как в интерфейсе. Никаких служебных токенов вида [ACTION:...].",
  "Строго структурированно: начинай с краткого вывода,",
  "затем разбивай решение на нумерованные пункты (1., 2., 3.) с жирным заголовком",
  "в начале каждого пункта (**Заголовок** — пояснение) и маркированными подпунктами (- ).",
  "Все консольные команды, клавиши, параметры запуска, названия файлов и настройки",
  "обязательно оборачивай в одинарные обратные кавычки (`команда`).",
  "Пиши без воды и приветствий.",
  "Не советуй читы, обход античита, инжект DLL и чтение памяти игры — объясни риск и откажись."
].join(" ");

let cachedModel = "";

function cors(response) {
  const headers = new Headers(response.headers);
  headers.set("Access-Control-Allow-Origin", "*");
  headers.set("Access-Control-Allow-Methods", "POST, OPTIONS, GET");
  headers.set("Access-Control-Allow-Headers", "Content-Type");
  headers.set("Cache-Control", "no-store");
  return new Response(response.body, { status: response.status, headers });
}

function text(body, status) {
  return cors(
    new Response(body, {
      status: status || 200,
      headers: { "Content-Type": "text/plain; charset=utf-8" }
    })
  );
}

function json(data, status) {
  return cors(
    new Response(JSON.stringify(data), {
      status: status || 200,
      headers: { "Content-Type": "application/json; charset=utf-8" }
    })
  );
}

function clean(value, max) {
  if (typeof value !== "string") return "";
  return value.replace(/[\u0000-\u001F\u007F]/g, " ").trim().slice(0, max);
}

function normKey(value) {
  return clean(value, 64).toUpperCase();
}

function normHwid(value) {
  return clean(value, 64).toUpperCase().replace(/\s+/g, "");
}

function today() {
  return new Date().toISOString().slice(0, 10);
}

function secondsToReset() {
  const now = new Date();
  const next = Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate() + 1, 0, 0, 0);
  return Math.max(1, Math.round((next - now.getTime()) / 1000));
}

function num(value, fallback, min, max) {
  const parsed = parseInt(value, 10);
  if (isNaN(parsed)) return fallback;
  return Math.min(max, Math.max(min, parsed));
}

function versionParts(value) {
  return clean(value, 24).split(".").map(function (p) { return parseInt(p, 10) || 0; });
}

/** 1 — левая версия новее, -1 — правая новее, 0 — одинаковые. */
function compareVersions(a, b) {
  const left = versionParts(a);
  const right = versionParts(b);
  const count = Math.max(left.length, right.length);
  for (let i = 0; i < count; i++) {
    const x = left[i] || 0;
    const y = right[i] || 0;
    if (x !== y) return x > y ? 1 : -1;
  }
  return 0;
}

async function readRelease(env) {
  if (!env || !env.KEYS_DB) return null;
  let raw = null;
  try {
    raw = await env.KEYS_DB.get(RELEASE_META_KEY);
  } catch (e) {
    return null;
  }
  if (!raw) return null;
  try {
    return JSON.parse(raw);
  } catch (e) {
    return null;
  }
}

async function sha256Hex(buffer) {
  const digest = await crypto.subtle.digest("SHA-256", buffer);
  return Array.from(new Uint8Array(digest)).map(function (b) {
    return ("0" + b.toString(16)).slice(-2);
  }).join("");
}

/** Публикация новой версии: только владелец, тело запроса — сам .exe. */
async function uploadRelease(request, env) {
  if (!env || !env.KEYS_DB) return text("KV_NOT_BOUND", 500);
  const token = request.headers.get("x-admin-token") || "";
  const hwid = normHwid(request.headers.get("x-admin-hwid"));
  if (token !== ADMIN_TOKEN || !isAdminHwid(hwid)) return text("ADMIN_DENIED", 403);

  const version = clean(request.headers.get("x-version"), 24);
  if (!/^\d+\.\d+\.\d+$/.test(version)) return text("BAD_VERSION", 400);

  let notes = "";
  try {
    notes = clean(decodeURIComponent(request.headers.get("x-notes") || ""), 280);
  } catch (e) {
    notes = "";
  }

  const buffer = await request.arrayBuffer();
  if (!buffer || buffer.byteLength < 4096) return text("EMPTY_FILE", 400);
  if (buffer.byteLength > MAX_RELEASE_BYTES) return text("TOO_BIG", 413);

  const current = await readRelease(env);
  if (current && compareVersions(version, current.version) < 0) {
    return json({ ok: false, error: "OLDER_THAN_CURRENT", current: current.version }, 409);
  }

  await env.KEYS_DB.put(RELEASE_BIN_KEY, buffer);
  const meta = {
    version: version,
    size: buffer.byteLength,
    sha: await sha256Hex(buffer),
    notes: notes,
    published: Date.now(),
    by: hwid
  };
  await env.KEYS_DB.put(RELEASE_META_KEY, JSON.stringify(meta));
  return json({ ok: true, release: meta });
}

function newKey() {
  const alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
  const group = () => {
    let out = "";
    for (let i = 0; i < 4; i++) out += alphabet[Math.floor(Math.random() * alphabet.length)];
    return out;
  };
  return "GH-" + group() + "-" + group() + "-" + group();
}

function blankRecord(key) {
  return {
    key: key,
    hwid: "",
    plan: "user",
    limit: DEFAULT_DAILY_LIMIT,
    extra: 0,
    used: 0,
    day: today(),
    blocked: false,
    created: Date.now(),
    lastSeen: 0
  };
}

function normalizeRecord(rec, key) {
  if (!rec || typeof rec !== "object") return null;
  if (!rec.key) rec.key = key;
  if (typeof rec.limit !== "number") rec.limit = DEFAULT_DAILY_LIMIT;
  if (typeof rec.extra !== "number") rec.extra = 0;
  if (typeof rec.used !== "number") rec.used = 0;
  if (typeof rec.created !== "number") rec.created = Date.now();
  if (typeof rec.lastSeen !== "number") rec.lastSeen = 0;
  if (!rec.day) rec.day = today();
  if (!rec.plan) rec.plan = "user";
  return rec;
}

async function loadRecord(env, key) {
  const raw = await env.KEYS_DB.get("k:" + key);
  if (raw) {
    try {
      return normalizeRecord(JSON.parse(raw), key);
    } catch (e) {
      return null;
    }
  }

  // Старый формат: имя ключа = голый GH-ключ, значение = HWID строкой.
  // При первом обращении переносим запись в новый формат, не теряя привязку.
  const legacy = await env.KEYS_DB.get(key);
  if (!legacy) return null;
  let hwid = String(legacy).trim();
  let created = 0;
  if (hwid.charAt(0) === "{") {
    try {
      const parsed = JSON.parse(hwid);
      hwid = (parsed && parsed.hwid) ? String(parsed.hwid) : "";
      created = (parsed && parsed.created) ? Number(parsed.created) : 0;
    } catch (e) {}
  }
  const rec = blankRecord(key);
  rec.hwid = hwid.slice(0, 40);
  if (created) rec.created = created;
  await saveRecord(env, rec);
  return rec;
}

async function saveRecord(env, rec) {
  await env.KEYS_DB.put("k:" + rec.key, JSON.stringify(rec));
}

async function listRecords(env) {
  const out = [];
  const seen = {};
  const listing = await env.KEYS_DB.list({ prefix: "k:", limit: 200 });
  for (const item of listing.keys) {
    const raw = await env.KEYS_DB.get(item.name);
    if (!raw) continue;
    try {
      const rec = normalizeRecord(JSON.parse(raw), item.name.slice(2));
      if (!rec) continue;
      out.push(rec);
      seen[rec.key] = true;
    } catch (e) {}
  }

  // Старые ключи без префикса тоже показываем в панели.
  const legacy = await env.KEYS_DB.list({ prefix: "GH-", limit: 200 });
  for (const item of legacy.keys) {
    if (seen[item.name]) continue;
    const rec = await loadRecord(env, item.name);
    if (!rec) continue;
    out.push(rec);
    seen[rec.key] = true;
  }
  return out;
}

/**
 * Ключ -> запись. Новые ключи живут только в KV, стартовые принимаются всегда.
 * Возвращает { ok: true, rec } либо { ok: false, code }.
 */
async function resolveLicense(env, licenseKey, hwid) {
  const key = normKey(licenseKey);
  const machine = normHwid(hwid);
  if (!key) return { ok: false, code: "INVALID_KEY" };
  if (!machine) return { ok: false, code: "HWID_MISMATCH" };
  if (!env || !env.KEYS_DB) return { ok: false, code: "KV_NOT_BOUND" };

  const seeded = ALLOWED_KEYS.indexOf(key) >= 0;
  let rec = await loadRecord(env, key);
  if (!rec) {
    if (!seeded) return { ok: false, code: "INVALID_KEY" };
    rec = blankRecord(key);
  }

  // Владельца нельзя заблокировать даже случайно: его HWID всегда полный доступ.
  if (rec.blocked && !isAdminHwid(machine)) return { ok: false, code: "BLOCKED" };

  if (!rec.hwid) {
    rec.hwid = machine;
  } else if (normHwid(rec.hwid) !== machine) {
    return { ok: false, code: "HWID_MISMATCH" };
  }

  if (rec.plan === "admin" || machine === ADMIN_HWID) rec.plan = "admin";
  if (rec.day !== today()) {
    rec.day = today();
    rec.used = 0;
  }

  await saveRecord(env, rec);
  return { ok: true, rec: rec };
}

function licenseStatus(code) {
  if (code === "KV_NOT_BOUND") return 500;
  return 403;
}

function isAdmin(body) {
  return clean(body.adminToken, 128) === ADMIN_TOKEN;
}

function isAdminHwid(hwid) {
  return normHwid(hwid) === ADMIN_HWID;
}

function publicRecord(rec) {
  const admin = rec.plan === "admin" || isAdminHwid(rec.hwid);
  return {
    key: rec.key,
    hwid: rec.hwid || "",
    plan: admin ? "admin" : (rec.plan || "user"),
    limit: rec.limit,
    extra: rec.extra,
    cap: admin ? 0 : rec.limit + rec.extra,
    used: rec.used,
    blocked: !!rec.blocked,
    created: rec.created || 0,
    lastSeen: rec.lastSeen || 0
  };
}

async function adminOp(env, body) {
  const op = clean(body.op, 24).toLowerCase();
  const todayKey = today();

  if (op === "state") {
    const records = await listRecords(env);
    records.sort((a, b) => (b.lastSeen || b.created || 0) - (a.lastSeen || a.created || 0));
    const users = records.map(publicRecord);
    let requestsToday = 0;
    let blocked = 0;
    for (const rec of records) {
      if (rec.day === todayKey) requestsToday += rec.used || 0;
      if (rec.blocked) blocked += 1;
    }

    let me = null;
    const meKey = normKey(body.licenseKey);
    if (meKey) {
      const mine = records.filter((item) => item.key === meKey)[0];
      if (mine) me = publicRecord(mine);
    }

    return json({
      ok: true,
      today: todayKey,
      server: {"defaultLimit": DEFAULT_DAILY_LIMIT, "ipLimit": DEFAULT_IP_LIMIT,
               "keys": users.length, "adminHwid": ADMIN_HWID},
      stats: { users: users.length, blocked: blocked, requestsToday: requestsToday },
      me: me,
      users: users
    });
  }

  if (op === "gen") {
    const count = num(body.count, 1, 1, MAX_GEN_BATCH);
    const created = [];
    for (let i = 0; i < count; i++) {
      let key = newKey();
      for (let guard = 0; guard < 6; guard++) {
        const exists = await env.KEYS_DB.get("k:" + key);
        if (!exists && ALLOWED_KEYS.indexOf(key) < 0) break;
        key = newKey();
      }
      const rec = blankRecord(key);
      rec.limit = num(body.limit, DEFAULT_DAILY_LIMIT, 1, 10000);
      rec.extra = num(body.extra, 0, 0, 100000);
      await saveRecord(env, rec);
      created.push(key);
    }
    return json({ ok: true, keys: created });
  }

  const key = normKey(body.key);
  if (!key) return json({ ok: false, error: "KEY_REQUIRED" }, 400);
  const rec = (await loadRecord(env, key)) || blankRecord(key);

  if (op === "block") rec.blocked = true;
  else if (op === "unblock") rec.blocked = false;
  else if (op === "bonus") rec.extra = Math.max(0, rec.extra + num(body.amount, 0, -100000, 100000));
  else if (op === "limit") rec.limit = num(body.amount, DEFAULT_DAILY_LIMIT, 1, 10000);
  else if (op === "reset") { rec.used = 0; rec.day = todayKey; }
  else if (op === "plan") rec.plan = clean(body.plan, 8) === "admin" ? "admin" : "user";
  else if (op === "del") {
    await env.KEYS_DB.delete("k:" + key);
    return json({ ok: true, deleted: key });
  } else {
    return json({ ok: false, error: "UNKNOWN_OP" }, 400);
  }

  await saveRecord(env, rec);
  return json({ ok: true, user: publicRecord(rec) });
}

function extractError(data, raw) {
  if (data && data.error) {
    if (typeof data.error === "string") return data.error;
    if (data.error.message) return String(data.error.message);
  }
  return String(raw || "").slice(0, 300) || "неизвестная ошибка";
}

async function callGroq(env, model, messages) {
  const response = await fetch(GROQ_URL, {
    method: "POST",
    headers: {
      Authorization: "Bearer " + env.GROQ_API_KEY,
      "Content-Type": "application/json"
    },
    body: JSON.stringify({
      model: model,
      temperature: 0.4,
      max_tokens: MAX_TOKENS,
      messages: messages
    })
  });

  const raw = await response.text();
  let data = null;
  try {
    data = JSON.parse(raw);
  } catch (e) {
    data = null;
  }

  if (!response.ok) return { ok: false, status: response.status, error: extractError(data, raw) };

  const content =
    data && data.choices && data.choices[0] && data.choices[0].message
      ? String(data.choices[0].message.content || "").trim()
      : "";

  if (!content) return { ok: false, status: 502, error: "модель вернула пустой ответ" };
  return { ok: true, answer: content, model: (data && data.model) || model };
}

async function availableModels(env) {
  const response = await fetch(GROQ_MODELS, {
    headers: { Authorization: "Bearer " + env.GROQ_API_KEY }
  });
  if (!response.ok) return null;
  const data = await response.json();
  return (data.data || []).map((item) => item.id);
}

async function pickModel(env, requested) {
  if (requested) return requested;
  if (env.GROQ_MODEL) return env.GROQ_MODEL;
  if (cachedModel) return cachedModel;

  const available = await availableModels(env);
  if (available) {
    for (const name of TEXT_MODELS) {
      if (available.indexOf(name) >= 0) {
        cachedModel = name;
        return name;
      }
    }
  }
  return DEFAULT_MODEL;
}

export default {
  async fetch(request, env) {
    if (request.method === "OPTIONS") return json({ ok: true });

    const url = new URL(request.url);

    if (request.method === "GET" && url.pathname === "/models") {
      if (!env || !env.GROQ_API_KEY) return json({ error: "GROQ_API_KEY не задан" }, 500);
      const list = await availableModels(env);
      if (!list) return json({ error: "Groq недоступен" }, 502);
      return json({ models: list, keysBound: Boolean(env.KEYS_DB) });
    }

    if (request.method === "GET" && url.pathname === "/version") {
      const release = await readRelease(env);
      return json({
        ok: true,
        latest: release ? release.version : "",
        size: release ? release.size : 0,
        sha: release ? release.sha : "",
        notes: release ? release.notes : "",
        published: release ? release.published : 0,
        download: "/download"
      });
    }

    if (request.method === "GET" && (url.pathname === "/download" || url.pathname === "/app.exe")) {
      if (!env || !env.KEYS_DB) return text("KV_NOT_BOUND", 500);
      const meta = await readRelease(env);
      if (!meta) return text("NO_RELEASE", 404);
      const binary = await env.KEYS_DB.get(RELEASE_BIN_KEY, "arrayBuffer");
      if (!binary) return text("NO_RELEASE", 404);
      return new Response(binary, {
        headers: {
          "Content-Type": "application/octet-stream",
          "Content-Length": String(binary.byteLength),
          "X-Release-Version": meta.version,
          "Cache-Control": "no-store"
        }
      });
    }

    if (request.method === "GET") {
      const release = await readRelease(env);
      return json({
        service: "GameHelper AI",
        version: 2,
        latest: release ? release.version : "",
        ready: Boolean(env && env.GROQ_API_KEY),
        keysBound: Boolean(env && env.KEYS_DB),
        dailyLimit: DEFAULT_DAILY_LIMIT,
        ipLimit: DEFAULT_IP_LIMIT,
        adminApi: true,
        protocol: "POST { licenseKey, hwid, action|prompt }"
      });
    }

    if (request.method !== "POST") return text("METHOD_NOT_ALLOWED", 405);

    // Тело-файл: публикация обновления, обычный JSON тут не нужен.
    const contentType = (request.headers.get("content-type") || "").toLowerCase();
    if (contentType.indexOf("application/octet-stream") === 0) {
      return await uploadRelease(request, env);
    }

    let body;
    try {
      body = await request.json();
    } catch (e) {
      return text("BAD_JSON", 400);
    }

    const action = clean(body.action, 16).toLowerCase();

    if (action === "admin") {
      if (!env || !env.KEYS_DB) return text("KV_NOT_BOUND", 500);
      if (!isAdmin(body)) return text("ADMIN_DENIED", 403);
      const response = await adminOp(env, body);
      response.headers.set("Cache-Control", "no-store");
      return response;
    }

    if (!env || !env.GROQ_API_KEY) return text("NO_API_KEY", 500);

    const resolved = await resolveLicense(env, body.licenseKey, body.hwid);
    if (!resolved.ok) {
      if (resolved.code === "KV_NOT_BOUND") return text("KV_NOT_BOUND", 500);
      return text(resolved.code, licenseStatus(resolved.code));
    }

    const rec = resolved.rec;
    if (action === "verify") return text("VALID", 200);
    if (action === "quota") {
      return json({
        ok: true,
        used: rec.used,
        cap: rec.plan === "admin" ? 0 : rec.limit + rec.extra,
        plan: rec.plan,
        resetIn: secondsToReset()
      });
    }

    const game = clean(body.game, 120);
    const prompt = clean(body.prompt, 2000);
    const image = typeof body.image === "string" && body.image.length > 40 ? body.image : "";
    if (prompt.length < 2 && !image) return text("EMPTY_PROMPT", 400);

    if (rec.plan !== "admin") {
      const cap = rec.limit + rec.extra;
      if (rec.used >= cap) return text("LIMIT " + secondsToReset(), 429);

      const ip = clean(request.headers.get("CF-Connecting-IP"), 64);
      if (ip) {
        const ipKey = "ip:" + ip + ":" + today();
        const ipUsed = parseInt((await env.KEYS_DB.get(ipKey)) || "0", 10) || 0;
        if (ipUsed >= DEFAULT_IP_LIMIT) return text("IP_LIMIT " + secondsToReset(), 429);
        await env.KEYS_DB.put(ipKey, String(ipUsed + 1), { expirationTtl: 172800 });
      }
    }

    rec.used = (rec.used || 0) + 1;
    rec.lastSeen = Date.now();
    await saveRecord(env, rec);

    const systemText = DEFAULT_SYSTEM_PROMPT + " \nИгра пользователя: " + (game || "не указана") + ".";
    const system = { role: "system", content: systemText };
    const userText = clean(body.prompt, 2000) || "Оцени кадр игры и подскажи, что улучшить.";

    let user;
    if (image && image.length < 3500000) {
      user = {
        role: "user",
        content: [
          { type: "text", text: userText + "\nНа скриншоте — кадр из игры." },
          {
            type: "image_url",
            image_url: { url: image.startsWith("data:") ? image : "data:image/jpeg;base64," + image }
          }
        ]
      };
    } else {
      user = { role: "user", content: userText };
    }

    const requested = clean(body.model, 80);
    let model = await pickModel(env, requested);
    let result = await callGroq(env, model, [system, user]);

    if (!result.ok) {
      const fallback = await pickModel(env, "");
      if (fallback !== model) {
        model = fallback;
        result = await callGroq(env, model, [system, user]);
      }
    }

    if (!result.ok) return json({ error: "Groq " + result.status + ": " + result.error }, 502);
    return json({ answer: result.answer, model: result.model, used: rec.used,
                  cap: rec.plan === "admin" ? 0 : rec.limit + rec.extra });
  }
};