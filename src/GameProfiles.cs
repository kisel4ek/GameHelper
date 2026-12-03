using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class GameProfile
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "Новый профиль";
        public string ExePath = "";
        public bool Enabled = true;
        public bool ApplyCrosshair = true;
        public string CrosshairPresetId = "cross";
        public CrosshairSettings Crosshair = new CrosshairSettings();
        public bool ApplyResolution = false;
        public int Width = 0;
        public int Height = 0;
        public int Refresh = 0;
        public bool ApplyGraphics = false;
        public bool DisableFsOpt = true;
        public bool HighGpu = true;
        public bool HighPriority = false;
        public bool GameMode = true;
        public bool DisableDvr = true;

        public GameProfile Copy()
        {
            GameProfile p = new GameProfile();
            p.Id = Id;
            p.Name = Name;
            p.ExePath = ExePath;
            p.Enabled = Enabled;
            p.ApplyCrosshair = ApplyCrosshair;
            p.CrosshairPresetId = CrosshairPresetId;
            p.Crosshair = Crosshair == null ? new CrosshairSettings() : Crosshair.Copy();
            p.ApplyResolution = ApplyResolution;
            p.Width = Width;
            p.Height = Height;
            p.Refresh = Refresh;
            p.ApplyGraphics = ApplyGraphics;
            p.DisableFsOpt = DisableFsOpt;
            p.HighGpu = HighGpu;
            p.HighPriority = HighPriority;
            p.GameMode = GameMode;
            p.DisableDvr = DisableDvr;
            return p;
        }

        public void Sanitize()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
            if (Name == null) Name = "";
            Name = Name.Replace("\r", " ").Replace("\n", " ").Trim();
            if (Name.Length == 0) Name = "Без названия";
            if (Name.Length > 80) Name = Name.Substring(0, 80);
            if (ExePath == null) ExePath = "";
            ExePath = ExePath.Trim();
            if (ExePath.Length > 500) ExePath = ExePath.Substring(0, 500);
            if (CrosshairPresetId == null) CrosshairPresetId = "cross";
            if (Crosshair == null) Crosshair = new CrosshairSettings();
            Crosshair.Sanitize();
            Width = Math.Max(0, Math.Min(16384, Width));
            Height = Math.Max(0, Math.Min(16384, Height));
            Refresh = Math.Max(0, Math.Min(500, Refresh));
        }

        public string ResolutionText()
        {
            if (!ApplyResolution || Width <= 0 || Height <= 0) return "не менять";
            return Width + "×" + Height + (Refresh > 0 ? " @ " + Refresh + " Гц" : "");
        }
    }

    internal static class GameProfileStore
    {
        public static string FilePath
        {
            get { return Path.Combine(ConfigStore.Folder, "profiles.ini"); }
        }

        public static List<GameProfile> Load()
        {
            List<GameProfile> result = new List<GameProfile>();
            try
            {
                if (!File.Exists(FilePath)) return result;
                Dictionary<string, Dictionary<string, string>> groups =
                    new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (line == null || line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1);
                    if (!key.StartsWith("p.", StringComparison.OrdinalIgnoreCase)) continue;
                    int dot = key.IndexOf('.', 2);
                    if (dot <= 2) continue;
                    string id = key.Substring(2, dot - 2);
                    string name = key.Substring(dot + 1);
                    Dictionary<string, string> fields;
                    if (!groups.TryGetValue(id, out fields))
                    {
                        fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        groups[id] = fields;
                    }
                    fields[name] = value;
                }

                foreach (KeyValuePair<string, Dictionary<string, string>> pair in groups)
                {
                    GameProfile p = Decode(pair.Key, pair.Value);
                    if (p != null) result.Add(p);
                }
            }
            catch
            {
            }
            result.Sort(delegate(GameProfile a, GameProfile b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        public static void Save(List<GameProfile> profiles)
        {
            try
            {
                Directory.CreateDirectory(ConfigStore.Folder);
                List<string> lines = new List<string>();
                lines.Add("version=1");
                if (profiles != null)
                {
                    for (int i = 0; i < profiles.Count; i++)
                    {
                        GameProfile p = profiles[i];
                        if (p == null) continue;
                        p.Sanitize();
                        string prefix = "p." + p.Id + ".";
                        lines.Add(prefix + "name=" + p.Name);
                        lines.Add(prefix + "exe=" + p.ExePath);
                        lines.Add(prefix + "enabled=" + Bool(p.Enabled));
                        lines.Add(prefix + "applycrosshair=" + Bool(p.ApplyCrosshair));
                        lines.Add(prefix + "preset=" + p.CrosshairPresetId);
                        AppendCrosshair(lines, prefix + "c.", p.Crosshair);
                        lines.Add(prefix + "applyresolution=" + Bool(p.ApplyResolution));
                        lines.Add(prefix + "width=" + p.Width.ToString(CultureInfo.InvariantCulture));
                        lines.Add(prefix + "height=" + p.Height.ToString(CultureInfo.InvariantCulture));
                        lines.Add(prefix + "refresh=" + p.Refresh.ToString(CultureInfo.InvariantCulture));
                        lines.Add(prefix + "applygraphics=" + Bool(p.ApplyGraphics));
                        lines.Add(prefix + "fsopt=" + Bool(p.DisableFsOpt));
                        lines.Add(prefix + "highgpu=" + Bool(p.HighGpu));
                        lines.Add(prefix + "highpriority=" + Bool(p.HighPriority));
                        lines.Add(prefix + "gamemode=" + Bool(p.GameMode));
                        lines.Add(prefix + "dvr=" + Bool(p.DisableDvr));
                    }
                }
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch
            {
            }
        }

        private static GameProfile Decode(string id, Dictionary<string, string> f)
        {
            GameProfile p = new GameProfile();
            p.Id = id;
            p.Name = Get(f, "name", "Профиль");
            p.ExePath = Get(f, "exe", "");
            p.Enabled = GetBool(f, "enabled", true);
            p.ApplyCrosshair = GetBool(f, "applycrosshair", true);
            p.CrosshairPresetId = Get(f, "preset", "cross");
            p.Crosshair = DecodeCrosshair(f, "c.");
            p.ApplyResolution = GetBool(f, "applyresolution", false);
            p.Width = GetInt(f, "width", 0);
            p.Height = GetInt(f, "height", 0);
            p.Refresh = GetInt(f, "refresh", 0);
            p.ApplyGraphics = GetBool(f, "applygraphics", false);
            p.DisableFsOpt = GetBool(f, "fsopt", true);
            p.HighGpu = GetBool(f, "highgpu", true);
            p.HighPriority = GetBool(f, "highpriority", false);
            p.GameMode = GetBool(f, "gamemode", true);
            p.DisableDvr = GetBool(f, "dvr", true);
            p.Sanitize();
            return p;
        }

        private static void AppendCrosshair(List<string> lines, string prefix, CrosshairSettings s)
        {
            if (s == null) s = new CrosshairSettings();
            s.Sanitize();
            lines.Add(prefix + "style=" + s.Style);
            lines.Add(prefix + "size=" + s.Size);
            lines.Add(prefix + "thickness=" + s.Thickness);
            lines.Add(prefix + "gap=" + s.Gap);
            lines.Add(prefix + "showdot=" + Bool(s.ShowDot));
            lines.Add(prefix + "outline=" + Bool(s.Outline));
            lines.Add(prefix + "opacity=" + s.Opacity);
            lines.Add(prefix + "color=" + s.Color.ToArgb().ToString(CultureInfo.InvariantCulture));
            lines.Add(prefix + "outlinewidth=" + s.OutlineWidth);
            lines.Add(prefix + "dotsize=" + s.DotSize);
            lines.Add(prefix + "scale=" + s.Scale);
            lines.Add(prefix + "rotation=" + s.Rotation);
            lines.Add(prefix + "glow=" + Bool(s.Glow));
            lines.Add(prefix + "glowstrength=" + s.GlowStrength);
            lines.Add(prefix + "roundcaps=" + Bool(s.RoundCaps));
            lines.Add(prefix + "image=" + s.ImagePath);
            lines.Add(prefix + "imagescale=" + s.ImageScale);
        }

        private static CrosshairSettings DecodeCrosshair(Dictionary<string, string> f, string prefix)
        {
            CrosshairSettings s = new CrosshairSettings();
            CrosshairStyle style;
            if (Enum.TryParse<CrosshairStyle>(Get(f, prefix + "style", "Cross"), true, out style)) s.Style = style;
            s.Size = GetInt(f, prefix + "size", s.Size);
            s.Thickness = GetInt(f, prefix + "thickness", s.Thickness);
            s.Gap = GetInt(f, prefix + "gap", s.Gap);
            s.ShowDot = GetBool(f, prefix + "showdot", s.ShowDot);
            s.Outline = GetBool(f, prefix + "outline", s.Outline);
            s.Opacity = GetInt(f, prefix + "opacity", s.Opacity);
            int argb = GetInt(f, prefix + "color", s.Color.ToArgb());
            s.Color = Color.FromArgb(argb);
            s.OutlineWidth = GetInt(f, prefix + "outlinewidth", s.OutlineWidth);
            s.DotSize = GetInt(f, prefix + "dotsize", s.DotSize);
            s.Scale = GetInt(f, prefix + "scale", s.Scale);
            s.Rotation = GetInt(f, prefix + "rotation", s.Rotation);
            s.Glow = GetBool(f, prefix + "glow", s.Glow);
            s.GlowStrength = GetInt(f, prefix + "glowstrength", s.GlowStrength);
            s.RoundCaps = GetBool(f, prefix + "roundcaps", s.RoundCaps);
            s.ImagePath = Get(f, prefix + "image", "");
            s.ImageScale = GetInt(f, prefix + "imagescale", s.ImageScale);
            s.Sanitize();
            return s;
        }

        private static string Get(Dictionary<string, string> f, string key, string fallback)
        {
            string v;
            return f.TryGetValue(key, out v) ? v : fallback;
        }

        private static int GetInt(Dictionary<string, string> f, string key, int fallback)
        {
            string v;
            if (!f.TryGetValue(key, out v)) return fallback;
            int n;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        private static bool GetBool(Dictionary<string, string> f, string key, bool fallback)
        {
            string v;
            if (!f.TryGetValue(key, out v)) return fallback;
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private static string Bool(bool value) { return value ? "1" : "0"; }
    }

    internal sealed class GameProfileWatcher : IDisposable
    {
        private readonly Timer _timer;
        private List<GameProfile> _profiles = new List<GameProfile>();
        private string _activeExe = "";
        private string _activeId = "";
        private bool _enabled;

        public event Action<GameProfile> Activated;
        public event Action Deactivated;

        public GameProfileWatcher()
        {
            _timer = new Timer();
            _timer.Interval = 850;
            _timer.Tick += delegate { Poll(); };
        }

        public void Update(List<GameProfile> profiles, bool enabled)
        {
            _profiles = profiles == null ? new List<GameProfile>() : new List<GameProfile>(profiles);
            _enabled = enabled;
            if (!_enabled)
            {
                _timer.Stop();
                Deactivate();
                return;
            }
            if (!_timer.Enabled) _timer.Start();
        }

        private void Poll()
        {
            if (!_enabled) return;
            string exe = ForegroundExe();
            if (string.IsNullOrEmpty(exe)) return;

            try
            {
                if (string.Equals(exe, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return;
            }
            catch { }

            GameProfile found = null;
            for (int i = 0; i < _profiles.Count; i++)
            {
                GameProfile p = _profiles[i];
                if (p == null || !p.Enabled || string.IsNullOrEmpty(p.ExePath)) continue;
                if (string.Equals(Normalize(p.ExePath), exe, StringComparison.OrdinalIgnoreCase))
                {
                    found = p;
                    break;
                }
            }

            if (found == null)
            {
                if (_activeId.Length > 0) Deactivate();
                return;
            }
            if (string.Equals(_activeId, found.Id, StringComparison.OrdinalIgnoreCase)) return;

            if (_activeId.Length > 0) Deactivate();
            _activeId = found.Id;
            _activeExe = exe;
            Action<GameProfile> handler = Activated;
            if (handler != null) handler(found);
        }

        public void Deactivate()
        {
            if (_activeId.Length == 0) return;
            _activeId = "";
            _activeExe = "";
            Action handler = Deactivated;
            if (handler != null) handler();
        }

        private static string ForegroundExe()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return Normalize(p.MainModule.FileName);
                }
            }
            catch
            {
                return "";
            }
        }

        private static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFullPath(path).TrimEnd('\\'); }
            catch { return path.Trim(); }
        }

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}