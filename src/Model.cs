using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GameHelper
{
    internal enum CrosshairStyle
    {
        Dot,
        Cross,
        TShape,
        XShape,
        Circle,
        Diamond,
        Chevron,
        Brackets,
        FourDots,
        Square,
        CrossCircle,
        Triangle,
        Hexagon,
        Star,
        Aperture,
        Ticks,
        DoubleArc,
        SideBrackets
    }

    internal enum OverlayMode
    {
        Compact,
        Fullscreen,
        Auto
    }

    internal enum HotkeyPreset
    {
        CtrlAltX,
        F8,
        Insert,
        CtrlAltC
    }

    internal enum HudHotkeyPreset
    {
        CtrlAltH,
        F10,
        CtrlAltU
    }

    /// <summary>
    /// Клавиша, которую нужно держать, чтобы спрятать прицел.
    /// </summary>
    internal enum HoldHidePreset
    {
        Off,
        F9,
        F7,
        RightAlt,
        Mouse4,
        Mouse5,
        Custom
    }

    internal enum MacroAction
    {
        Key,
        LeftClick,
        RightClick,
        MiddleClick,
        WheelUp,
        WheelDown
    }

    internal sealed class MacroStep
    {
        public MacroAction Action = MacroAction.LeftClick;
        public string Key = "E";
        public int DelayMs = 50;

        public MacroStep() { }

        public MacroStep(MacroAction action, string key, int delay)
        {
            Action = action;
            Key = key;
            DelayMs = delay;
        }

        public MacroStep Copy()
        {
            return new MacroStep(Action, Key, DelayMs);
        }

        public void Sanitize()
        {
            if (!Enum.IsDefined(typeof(MacroAction), Action)) Action = MacroAction.LeftClick;
            DelayMs = Math.Max(10, Math.Min(1000, DelayMs));
            if (string.IsNullOrEmpty(Key)) Key = "E";
            Key = Key.Trim();
            if (Key.Length > 16) Key = Key.Substring(0, 16);
        }

        public string ActionLabel()
        {
            switch (Action)
            {
                case MacroAction.LeftClick: return "ЛКМ";
                case MacroAction.RightClick: return "ПКМ";
                case MacroAction.MiddleClick: return "СКМ";
                case MacroAction.WheelUp: return "Колесо ↑";
                case MacroAction.WheelDown: return "Колесо ↓";
                default: return "Клавиша " + Key;
            }
        }

        public string Encode()
        {
            string a;
            switch (Action)
            {
                case MacroAction.LeftClick: a = "L"; break;
                case MacroAction.RightClick: a = "R"; break;
                case MacroAction.MiddleClick: a = "M"; break;
                case MacroAction.WheelUp: a = "WU"; break;
                case MacroAction.WheelDown: a = "WD"; break;
                default: a = "K"; break;
            }
            return a + ":" + Key + ":" + DelayMs.ToString(CultureInfo.InvariantCulture);
        }

        public static MacroStep Decode(string raw)
        {
            MacroStep step = new MacroStep();
            if (string.IsNullOrEmpty(raw)) return step;
            string[] parts = raw.Split(':');
            if (parts.Length < 2) return step;
            string a = parts[0].Trim().ToUpperInvariant();
            if (a == "L") step.Action = MacroAction.LeftClick;
            else if (a == "R") step.Action = MacroAction.RightClick;
            else if (a == "M") step.Action = MacroAction.MiddleClick;
            else if (a == "WU") step.Action = MacroAction.WheelUp;
            else if (a == "WD") step.Action = MacroAction.WheelDown;
            else step.Action = MacroAction.Key;

            if (parts.Length >= 3)
            {
                step.Key = parts[1];
                int d;
                if (int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out d)) step.DelayMs = d;
            }
            else
            {
                step.Key = parts[1];
            }
            step.Sanitize();
            return step;
        }
    }

    internal sealed class MacroConfig
    {
        public string Id = "";
        public string Name = "";
        public bool Enabled = false;
        public string Trigger = "F6";
        public int Repeat = 1;
        public int RandomDelayMs = 0;
        public List<MacroStep> Steps = new List<MacroStep>();

        public MacroConfig()
        {
            Steps.Add(new MacroStep(MacroAction.LeftClick, "E", 50));
        }

        public MacroConfig Copy()
        {
            MacroConfig c = new MacroConfig();
            c.Steps.Clear();
            c.Id = Id;
            c.Name = Name;
            c.Enabled = Enabled;
            c.Trigger = Trigger;
            c.Repeat = Repeat;
            c.RandomDelayMs = RandomDelayMs;
            for (int i = 0; i < Steps.Count; i++) c.Steps.Add(Steps[i].Copy());
            return c;
        }

        public string EnsureId()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            return Id;
        }

        public void Sanitize()
        {
            EnsureId();
            Name = string.IsNullOrEmpty(Name) ? "Макрос" : Name.Trim();
            if (Name.Length > 24) Name = Name.Substring(0, 24);
            if (string.IsNullOrEmpty(Trigger)) Trigger = "F6";
            Trigger = Trigger.Trim();
            Repeat = Math.Max(1, Math.Min(20, Repeat));
            RandomDelayMs = Math.Max(0, Math.Min(500, RandomDelayMs));
            if (Steps == null) Steps = new List<MacroStep>();
            if (Steps.Count == 0) Steps.Add(new MacroStep(MacroAction.LeftClick, "E", 50));
            while (Steps.Count > 8) Steps.RemoveAt(Steps.Count - 1);
            for (int i = 0; i < Steps.Count; i++) Steps[i].Sanitize();
        }

        public string EncodeSteps()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Steps.Count; i++)
            {
                if (i > 0) sb.Append('|');
                sb.Append(Steps[i].Encode());
            }
            return sb.ToString();
        }

        public void DecodeSteps(string data)
        {
            Steps = new List<MacroStep>();
            if (!string.IsNullOrEmpty(data))
            {
                string[] parts = data.Split('|');
                for (int i = 0; i < parts.Length && i < 8; i++)
                {
                    if (parts[i].Trim().Length == 0) continue;
                    Steps.Add(MacroStep.Decode(parts[i]));
                }
            }
            if (Steps.Count == 0) Steps.Add(new MacroStep(MacroAction.LeftClick, "E", 50));
        }
    }

    internal sealed class AppPreferences
    {
        public const int MaxMacros = 5;

        public OverlayMode Mode = OverlayMode.Compact;
        public int MonitorIndex = 0;
        public int OffsetX = 0;
        public int OffsetY = 0;
        public bool KeepOnTop = true;
        public HotkeyPreset Hotkey = HotkeyPreset.CtrlAltX;
        public HoldHidePreset HoldHide = HoldHidePreset.Off;
        public int HoldHideCustomVk;
        public HoldHidePreset HideToggle = HoldHidePreset.Off;
        public int HideToggleCustomVk;
        public bool StartWithWindows = false;
        public bool HintsShown = false; // подсказку про хоткеи показали один раз
        public bool ShowOverlayOnStart = false;
        public bool SmoothAnimations = true;

        public string Theme = "liquid";

        /// <summary>Список макросов: у каждого свой триггер, повторы и последовательность.</summary>
        public List<MacroConfig> Macros = new List<MacroConfig>();
        public int MacroIndex = 0;

        /// <summary>Активный макрос, который сейчас редактируется на странице «Макрос».</summary>
        public MacroConfig Macro
        {
            get
            {
                EnsureMacros();
                return Macros[MacroIndex];
            }
        }

        public void EnsureMacros()
        {
            if (Macros == null) Macros = new List<MacroConfig>();
            if (Macros.Count == 0) Macros.Add(new MacroConfig());
            if (MacroIndex < 0) MacroIndex = 0;
            if (MacroIndex >= Macros.Count) MacroIndex = Macros.Count - 1;
        }

        public string ResolutionGamePath = "";
        public string ResolutionArgs = "";
        public int ResolutionWidth = 0;
        public int ResolutionHeight = 0;
        public int ResolutionRefresh = 0;

        public string GraphicsGamePath = "";
        public bool GraphicsDisableFullscreenOpt = true;
        public bool GraphicsHighGpu = true;
        public bool GraphicsHighPriority = true;
        public bool GraphicsGameMode = true;
        public bool GraphicsDisableDvr = true;

        public bool ScreenFilterEnabled = false;
        public string ScreenFilterAppPath = "";
        public string ScreenFilterWindowTitle = "";
        public int ScreenFilterColor = 0;
        public int ScreenFilterStrength = 24;

        // Цветокоррекция экрана (аппаратная кривая гаммы).
        public bool GradeEnabled = false;
        public int GradePreset = 0;
        public int GradeBrightness = 0;
        public int GradeContrast = 0;
        public int GradeGamma = 100;
        public int GradeShadows = 0;
        public int GradeHighlights = 0;
        public int GradeTemperature = 0;
        public int GradeTint = 0;
        public bool GradeGameOnly = false;

        public bool AudioEnhancerEnabled = false;
        public int AudioPreset = 0;
        public int AudioSharpness = 7;
        public int AudioBass = -2;
        public int AudioVolume = -3;
        public string AudioSource = "";
        public string AudioTarget = "";

        public bool HudEnabled = false;
        public string HudPosition = "top-left";
        public int HudScale = 100;
        public int HudOpacity = 94;
        public bool HudShowFps = true;
        public bool HudShowPing = true;
        public string HudPingHost = "1.1.1.1";
        public bool HudPingAuto = true;
        public bool HudShowCpu = false;
        public bool HudShowRam = false;
        public bool HudShowGraph = false;

        public bool AutoSwitchProfiles = true;
        public bool ProfileRestoreCrosshair = true;
        public bool AnchorToGameWindow = false;
        public HudHotkeyPreset HudHotkey = HudHotkeyPreset.CtrlAltH;

        public AppPreferences Copy()
        {
            AppPreferences p = new AppPreferences();
            p.CopyFrom(this);
            return p;
        }

        public void CopyFrom(AppPreferences other)
        {
            if (other == null) return;
            Mode = other.Mode;
            MonitorIndex = other.MonitorIndex;
            OffsetX = other.OffsetX;
            OffsetY = other.OffsetY;
            KeepOnTop = other.KeepOnTop;
            Hotkey = other.Hotkey;
            HoldHide = other.HoldHide;
            HideToggle = other.HideToggle;
            HoldHideCustomVk = other.HoldHideCustomVk;
            HideToggleCustomVk = other.HideToggleCustomVk;
            StartWithWindows = other.StartWithWindows;
            HintsShown = other.HintsShown;
            ShowOverlayOnStart = other.ShowOverlayOnStart;
            SmoothAnimations = other.SmoothAnimations;
            Theme = other.Theme;
            other.EnsureMacros();
            Macros = new List<MacroConfig>();
            for (int i = 0; i < other.Macros.Count; i++)
            {
                if (other.Macros[i] != null) Macros.Add(other.Macros[i].Copy());
            }
            MacroIndex = other.MacroIndex;
            EnsureMacros();
            ResolutionGamePath = other.ResolutionGamePath;
            ResolutionArgs = other.ResolutionArgs;
            ResolutionWidth = other.ResolutionWidth;
            ResolutionHeight = other.ResolutionHeight;
            ResolutionRefresh = other.ResolutionRefresh;
            GraphicsGamePath = other.GraphicsGamePath;
            GraphicsDisableFullscreenOpt = other.GraphicsDisableFullscreenOpt;
            GraphicsHighGpu = other.GraphicsHighGpu;
            GraphicsHighPriority = other.GraphicsHighPriority;
            GraphicsGameMode = other.GraphicsGameMode;
            GraphicsDisableDvr = other.GraphicsDisableDvr;
            ScreenFilterEnabled = other.ScreenFilterEnabled;
            ScreenFilterAppPath = other.ScreenFilterAppPath;
            ScreenFilterWindowTitle = other.ScreenFilterWindowTitle;
            ScreenFilterColor = other.ScreenFilterColor;
            ScreenFilterStrength = other.ScreenFilterStrength;
            GradeEnabled = other.GradeEnabled;
            GradePreset = other.GradePreset;
            GradeBrightness = other.GradeBrightness;
            GradeContrast = other.GradeContrast;
            GradeGamma = other.GradeGamma;
            GradeShadows = other.GradeShadows;
            GradeHighlights = other.GradeHighlights;
            GradeTemperature = other.GradeTemperature;
            GradeTint = other.GradeTint;
            GradeGameOnly = other.GradeGameOnly;
            AudioEnhancerEnabled = other.AudioEnhancerEnabled;
            AudioPreset = other.AudioPreset;
            AudioSharpness = other.AudioSharpness;
            AudioBass = other.AudioBass;
            AudioVolume = other.AudioVolume;
            AudioSource = other.AudioSource;
            AudioTarget = other.AudioTarget;
            HudEnabled = other.HudEnabled;
            HudPosition = other.HudPosition;
            HudScale = other.HudScale;
            HudOpacity = other.HudOpacity;
            HudShowFps = other.HudShowFps;
            HudShowPing = other.HudShowPing;
            HudPingHost = other.HudPingHost;
            HudPingAuto = other.HudPingAuto;
            HudShowCpu = other.HudShowCpu;
            HudShowRam = other.HudShowRam;
            HudShowGraph = other.HudShowGraph;
            AutoSwitchProfiles = other.AutoSwitchProfiles;
            ProfileRestoreCrosshair = other.ProfileRestoreCrosshair;
            AnchorToGameWindow = other.AnchorToGameWindow;
            HudHotkey = other.HudHotkey;
        }

        public void Sanitize()
        {
            if (!Enum.IsDefined(typeof(OverlayMode), Mode)) Mode = OverlayMode.Compact;
            if (!Enum.IsDefined(typeof(HotkeyPreset), Hotkey)) Hotkey = HotkeyPreset.CtrlAltX;
            if (!Enum.IsDefined(typeof(HoldHidePreset), HoldHide)) HoldHide = HoldHidePreset.Off;
            if (!Enum.IsDefined(typeof(HoldHidePreset), HideToggle)) HideToggle = HoldHidePreset.Off;
            if (HoldHide == HoldHidePreset.Custom && HoldHideCustomVk <= 0) HoldHide = HoldHidePreset.Off;
            if (HideToggle == HoldHidePreset.Custom && HideToggleCustomVk <= 0) HideToggle = HoldHidePreset.Off;
            MonitorIndex = Math.Max(0, MonitorIndex);
            OffsetX = Math.Max(-400, Math.Min(400, OffsetX));
            OffsetY = Math.Max(-400, Math.Min(400, OffsetY));

            string t = string.IsNullOrEmpty(Theme) ? "liquid" : Theme.Trim().ToLowerInvariant();
            if (t != "liquid" && t != "liquid-dark" && t != "liquid-rose" && t != "liquid-sage" &&
                t != "graphite" && t != "ocean" && t != "violet" && t != "ember" && t != "matrix") t = "liquid";
            Theme = t;

            EnsureMacros();
            while (Macros.Count > MaxMacros) Macros.RemoveAt(Macros.Count - 1);
            for (int i = 0; i < Macros.Count; i++)
            {
                if (Macros[i] == null) Macros[i] = new MacroConfig();
                Macros[i].Sanitize();
                if (string.IsNullOrEmpty(Macros[i].Name) || Macros[i].Name == "Макрос") Macros[i].Name = "Макрос " + (i + 1);
            }
            EnsureMacros();

            ResolutionGamePath = CleanPath(ResolutionGamePath);
            ResolutionArgs = CleanText(ResolutionArgs, 300);
            ResolutionWidth = Math.Max(0, Math.Min(10000, ResolutionWidth));
            ResolutionHeight = Math.Max(0, Math.Min(10000, ResolutionHeight));
            ResolutionRefresh = Math.Max(0, Math.Min(360, ResolutionRefresh));

            GraphicsGamePath = CleanPath(GraphicsGamePath);
            ScreenFilterAppPath = CleanPath(ScreenFilterAppPath);
            ScreenFilterWindowTitle = CleanText(ScreenFilterWindowTitle, 300);
            ScreenFilterColor = Math.Max(0, Math.Min(4, ScreenFilterColor));
            ScreenFilterStrength = Math.Max(0, Math.Min(60, ScreenFilterStrength));
            GradePreset = Math.Max(0, Math.Min(6, GradePreset));
            GradeBrightness = Math.Max(-50, Math.Min(50, GradeBrightness));
            GradeContrast = Math.Max(-50, Math.Min(50, GradeContrast));
            GradeGamma = Math.Max(50, Math.Min(200, GradeGamma));
            GradeShadows = Math.Max(0, Math.Min(100, GradeShadows));
            GradeHighlights = Math.Max(0, Math.Min(100, GradeHighlights));
            GradeTemperature = Math.Max(-100, Math.Min(100, GradeTemperature));
            GradeTint = Math.Max(-100, Math.Min(100, GradeTint));
            AudioPreset = Math.Max(0, Math.Min(3, AudioPreset));
            AudioSharpness = Math.Max(0, Math.Min(10, AudioSharpness));
            AudioBass = Math.Max(-6, Math.Min(6, AudioBass));
            AudioVolume = Math.Max(-12, Math.Min(0, AudioVolume));

            string pos = string.IsNullOrEmpty(HudPosition) ? "top-left" : HudPosition.Trim().ToLowerInvariant();
            if (pos != "top-left" && pos != "top-right" && pos != "bottom-left" && pos != "bottom-right") pos = "top-left";
            HudPosition = pos;
            HudScale = Math.Max(70, Math.Min(150, HudScale));
            HudOpacity = Math.Max(30, Math.Min(100, HudOpacity));
            string host = CleanText(HudPingHost, 80);
            for (int i = 0; i < host.Length; i++)
            {
                char c = host[i];
                bool ok = char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == ':';
                if (!ok) host = "1.1.1.1";
            }
            if (host.Length == 0) host = "1.1.1.1";
            HudPingHost = host;
            if (!Enum.IsDefined(typeof(HudHotkeyPreset), HudHotkey)) HudHotkey = HudHotkeyPreset.CtrlAltH;
        }

        private static string CleanPath(string value)
        {
            if (value == null) return "";
            value = value.Trim();
            if (value.Length > 500) value = value.Substring(0, 500);
            return value;
        }

        private static string CleanText(string value, int max)
        {
            if (value == null) return "";
            value = value.Trim().Replace("\r", " ").Replace("\n", " ");
            if (value.Length > max) value = value.Substring(0, max);
            return value;
        }
    }

    internal sealed class CrosshairSettings
    {
        public CrosshairStyle Style = CrosshairStyle.Cross;
        public int Size = 16;
        public int Thickness = 2;
        public int Gap = 4;
        public bool ShowDot = false;
        public bool Outline = true;
        public int Opacity = 100;
        public Color Color = Theme.SwatchMint;
        public int OutlineWidth = 1;
        public int DotSize = 2;
        public int Scale = 100;
        public int Rotation = 0;
        public bool Glow = false;
        public int GlowStrength = 45;
        public bool RoundCaps = false;
        public string ImagePath = "";
        public int ImageScale = 100;

        public CrosshairSettings Copy()
        {
            CrosshairSettings s = new CrosshairSettings();
            s.Style = Style;
            s.Size = Size;
            s.Thickness = Thickness;
            s.Gap = Gap;
            s.ShowDot = ShowDot;
            s.Outline = Outline;
            s.Opacity = Opacity;
            s.Color = Color;
            s.OutlineWidth = OutlineWidth;
            s.DotSize = DotSize;
            s.Scale = Scale;
            s.Rotation = Rotation;
            s.Glow = Glow;
            s.GlowStrength = GlowStrength;
            s.RoundCaps = RoundCaps;
            s.ImagePath = ImagePath;
            s.ImageScale = ImageScale;
            return s;
        }

        public void CopyFrom(CrosshairSettings other)
        {
            Style = other.Style;
            Size = other.Size;
            Thickness = other.Thickness;
            Gap = other.Gap;
            ShowDot = other.ShowDot;
            Outline = other.Outline;
            Opacity = other.Opacity;
            Color = other.Color;
            OutlineWidth = other.OutlineWidth;
            DotSize = other.DotSize;
            Scale = other.Scale;
            Rotation = other.Rotation;
            Glow = other.Glow;
            GlowStrength = other.GlowStrength;
            RoundCaps = other.RoundCaps;
            ImagePath = other.ImagePath;
            ImageScale = other.ImageScale;
        }

        public void Sanitize()
        {
            if (!Enum.IsDefined(typeof(CrosshairStyle), Style)) Style = CrosshairStyle.Cross;
            Size = Math.Max(4, Math.Min(40, Size));
            Thickness = Math.Max(1, Math.Min(5, Thickness));
            Gap = Math.Max(0, Math.Min(12, Gap));
            Opacity = Math.Max(30, Math.Min(100, Opacity));
            OutlineWidth = Math.Max(1, Math.Min(5, OutlineWidth));
            DotSize = Math.Max(1, Math.Min(8, DotSize));
            Scale = Math.Max(50, Math.Min(200, Scale));
            Rotation = ((Rotation % 360) + 360) % 360;
            GlowStrength = Math.Max(0, Math.Min(100, GlowStrength));
            ImageScale = Math.Max(25, Math.Min(300, ImageScale));
            if (ImagePath == null) ImagePath = "";
            ImagePath = ImagePath.Trim();
            if (ImagePath.Length > 500) ImagePath = ImagePath.Substring(0, 500);
            if (Color.A != 255) Color = Color.FromArgb(255, Color.R, Color.G, Color.B);
        }
    }

    internal sealed class CrosshairPreset
    {
        public string Id;
        public string Name;
        public CrosshairStyle Style;
        public int Size;
        public int Thickness;
        public int Gap;
        public bool ShowDot;

        public CrosshairPreset(string id, string name, CrosshairStyle style, int size, int thickness, int gap, bool showDot)
        {
            Id = id;
            Name = name;
            Style = style;
            Size = size;
            Thickness = thickness;
            Gap = gap;
            ShowDot = showDot;
        }

        public CrosshairSettings ToSettings(Color color, bool outline, int opacity)
        {
            CrosshairSettings s = new CrosshairSettings();
            s.Style = Style;
            s.Size = Size;
            s.Thickness = Thickness;
            s.Gap = Gap;
            s.ShowDot = ShowDot;
            s.Color = color;
            s.Outline = outline;
            s.Opacity = opacity;
            return s;
        }
    }

    internal static class Presets
    {
        public static readonly CrosshairPreset[] All = new CrosshairPreset[]
        {
            new CrosshairPreset("dot", "Точка", CrosshairStyle.Dot, 5, 2, 0, false),
            new CrosshairPreset("cross", "Крест", CrosshairStyle.Cross, 16, 2, 4, false),
            new CrosshairPreset("crossdot", "Крест + точка", CrosshairStyle.Cross, 16, 2, 4, true),
            new CrosshairPreset("tshape", "T-прицел", CrosshairStyle.TShape, 16, 2, 4, false),
            new CrosshairPreset("xshape", "X-крест", CrosshairStyle.XShape, 15, 2, 3, false),
            new CrosshairPreset("circle", "Кольцо", CrosshairStyle.Circle, 16, 2, 0, false),
            new CrosshairPreset("circledot", "Кольцо + точка", CrosshairStyle.Circle, 18, 2, 0, true),
            new CrosshairPreset("diamond", "Ромб", CrosshairStyle.Diamond, 18, 2, 0, false),
            new CrosshairPreset("chevron", "Шеврон", CrosshairStyle.Chevron, 15, 2, 0, false),
            new CrosshairPreset("brackets", "Скобки", CrosshairStyle.Brackets, 21, 2, 0, false),
            new CrosshairPreset("fourdots", "4 точки", CrosshairStyle.FourDots, 14, 3, 0, false),
            new CrosshairPreset("square", "Квадрат", CrosshairStyle.Square, 18, 2, 0, false),
            new CrosshairPreset("crosscircle", "Крест + кольцо", CrosshairStyle.CrossCircle, 19, 2, 4, false),
            new CrosshairPreset("triangle", "Треугольник", CrosshairStyle.Triangle, 18, 2, 0, false),
            new CrosshairPreset("hexagon", "Шестиугольник", CrosshairStyle.Hexagon, 19, 2, 0, false),
            new CrosshairPreset("star", "Звезда", CrosshairStyle.Star, 17, 1, 0, false),
            new CrosshairPreset("aperture", "Диафрагма", CrosshairStyle.Aperture, 21, 2, 0, false),
            new CrosshairPreset("ticks", "Тики", CrosshairStyle.Ticks, 22, 2, 0, false),
            new CrosshairPreset("doublearc", "Две дуги", CrosshairStyle.DoubleArc, 20, 2, 0, false),
            new CrosshairPreset("sidebrackets", "Боковые скобки", CrosshairStyle.SideBrackets, 20, 2, 0, true)
        };

        public static CrosshairPreset Find(CrosshairStyle style, bool showDot)
        {
            for (int i = 0; i < All.Length; i++)
            {
                CrosshairPreset p = All[i];
                if (p.Style == style && p.ShowDot == showDot) return p;
            }
            if (style == CrosshairStyle.Dot) return All[0];
            return null;
        }

        public static CrosshairPreset FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase)) return All[i];
            }
            return null;
        }
    }

    /// <summary>
    /// Снимок настроек для settings.json. Пишется при сохранении и при выходе,
    /// чтобы конфигурацию можно было прочитать глазами и сохранить как резерв.
    /// </summary>
    internal sealed class SettingsSnapshot
    {
        public int version = 1;
        public string savedAt = "";
        public string appVersion = "";
        public string theme = "";
        public bool smoothAnimations = true;
        public string selectedCrosshair = "";
        public string overlayMode = "";
        public int monitor = 0;
        public string crosshairHotkey = "";
        public string holdHideKey = "";
        public string hudHotkey = "";
        public bool startWithWindows = false;
        public bool showOverlayOnStart = false;
        public bool hudEnabled = false;
        public string hudPosition = "";
        public int hudOpacity = 94;
        public bool autoSwitchProfiles = true;
        public bool macroEnabled = false;
        public string macroTrigger = "";
        public string macroSteps = "";
        public string resolutionGame = "";
        public string graphicsGame = "";
        public bool screenFilterEnabled = false;
        public int screenFilterStrength = 0;
    }

    internal static class ConfigStore
    {
        public static string Folder
        {
            get
            {
                string custom = Environment.GetEnvironmentVariable("GAMEHELPER_DATA_DIR");
                if (!string.IsNullOrEmpty(custom)) return custom.Trim();
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameHelper");
            }
        }

        public static string LegacyFolder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CrosshairMini");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(Folder, "settings.ini"); }
        }

        public static string LegacyFilePath
        {
            get { return Path.Combine(LegacyFolder, "settings.ini"); }
        }

        public static void EnsureMigrated()
        {
            try
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GAMEHELPER_DATA_DIR"))) return;
                if (File.Exists(FilePath)) return;
                if (!File.Exists(LegacyFilePath)) return;
                Directory.CreateDirectory(Folder);
                File.Copy(LegacyFilePath, FilePath, false);
            }
            catch
            {
            }
        }

        public static Dictionary<string, CrosshairSettings> LoadPresets(out string selectedId)
        {
            Dictionary<string, CrosshairSettings> presets = new Dictionary<string, CrosshairSettings>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, CrosshairSettings> raw = new Dictionary<string, CrosshairSettings>(StringComparer.OrdinalIgnoreCase);
            CrosshairSettings legacy = new CrosshairSettings();
            string selectedRaw = null;
            int version = 0;
            selectedId = "cross";
            EnsureMigrated();

            try
            {
                if (File.Exists(FilePath))
                {
                    string[] lines = File.ReadAllLines(FilePath);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq < 1) continue;
                        string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string value = line.Substring(eq + 1).Trim();

                        if (key == "version")
                        {
                            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out version);
                        }
                        else if (key == "selected")
                        {
                            selectedRaw = value;
                        }
                        else if (key.StartsWith("preset.", StringComparison.Ordinal))
                        {
                            string rest = key.Substring(7);
                            int dot = rest.IndexOf('.');
                            if (dot <= 0) continue;
                            string presetKey = rest.Substring(0, dot);
                            string field = rest.Substring(dot + 1);

                            CrosshairSettings preset;
                            if (!raw.TryGetValue(presetKey, out preset))
                            {
                                preset = new CrosshairSettings();
                                raw[presetKey] = preset;
                            }
                            ApplyField(preset, field, value);
                        }
                        else
                        {
                            ApplyField(legacy, key, value);
                        }
                    }
                }
            }
            catch
            {
            }

            bool hasPresets = false;
            foreach (KeyValuePair<string, CrosshairSettings> pair in raw)
            {
                CrosshairSettings s = pair.Value;
                CrosshairPreset preset = ResolvePreset(pair.Key, s);
                if (preset == null) continue;

                s.Style = preset.Style;
                if (preset.Id == "crossdot" || preset.Id == "circledot")
                {
                    s.ShowDot = true;
                }
                if (version < 4 && preset.Id == "dot" && !s.Outline && s.Size <= 4)
                {
                    // В версии 3 крошечная точка без обводки на светлой сцене
                    // почти исчезала. Один раз чиним такие сохранённые профили.
                    s.Outline = true;
                    s.Size = 6;
                    if (s.Thickness < 2) s.Thickness = 2;
                }
                s.Sanitize();
                presets[preset.Id] = s;
                hasPresets = true;
            }

            if (!hasPresets)
            {
                // Старый единый профиль: включаем обводку и слегка
                // увеличиваем слишком мелкий прицел, иначе он теряется.
                legacy.Sanitize();
                if (!legacy.Outline)
                {
                    legacy.Outline = true;
                    if (legacy.Size < 6) legacy.Size = 6;
                    if (legacy.Thickness < 2) legacy.Thickness = 2;
                }

                CrosshairPreset preset = ResolvePresetFromLegacy(legacy);
                if (preset == null) preset = Presets.All[0];
                legacy.Style = preset.Style;
                legacy.Sanitize();
                selectedId = preset.Id;
                presets[selectedId] = legacy;
            }
            else
            {
                CrosshairPreset selected = ResolveSelected(selectedRaw, presets, legacy);
                if (selected == null) selected = ResolvePresetFromLegacy(legacy);
                if (selected == null) selected = Presets.All[0];
                selectedId = selected.Id;

                CrosshairSettings current;
                if (!presets.TryGetValue(selectedId, out current))
                {
                    current = CreatePresetDefaults(selected);
                    presets[selectedId] = current;
                }

                List<string> keys = new List<string>(presets.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    CrosshairSettings s = presets[keys[i]];
                    CrosshairPreset p = Presets.FindById(keys[i]);
                    if (p != null)
                    {
                        s.Style = p.Style;
                        if (p.Id == "crossdot" || p.Id == "circledot") s.ShowDot = true;
                    }
                    s.Sanitize();
                }
            }

            CrosshairSettings ensure;
            if (!presets.TryGetValue(selectedId, out ensure))
            {
                CrosshairPreset preset = Presets.FindById(selectedId);
                if (preset == null) preset = Presets.All[0];
                ensure = CreatePresetDefaults(preset);
                presets[preset.Id] = ensure;
                selectedId = preset.Id;
            }

            return presets;
        }

        /// <summary>Строка вида macro.2.steps=… — настройка отдельного макроса из списка.</summary>
        private static bool ApplyMacroLine(AppPreferences prefs, string key, string value)
        {
            int dot = key.IndexOf('.', 6);
            if (dot < 7) return false;
            int index;
            if (!int.TryParse(key.Substring(6, dot - 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return false;
            if (index < 0 || index > 7) return false;
            while (prefs.Macros.Count <= index) prefs.Macros.Add(new MacroConfig());
            MacroConfig macro = prefs.Macros[index];
            string field = key.Substring(dot + 1);
            int n;
            switch (field)
            {
                case "name":
                    macro.Name = value;
                    break;
                case "enabled":
                    macro.Enabled = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "trigger":
                    macro.Trigger = value;
                    break;
                case "repeat":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) macro.Repeat = n;
                    break;
                case "randomdelay":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) macro.RandomDelayMs = n;
                    break;
                case "steps":
                    macro.DecodeSteps(value);
                    break;
                default:
                    return false;
            }
            return true;
        }

        public static AppPreferences LoadPreferences()
        {
            AppPreferences prefs = new AppPreferences();
            EnsureMigrated();
            try
            {
                if (!File.Exists(FilePath)) return prefs;
                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string value = line.Substring(eq + 1).Trim();
                    int n;
                    if (key.StartsWith("macro.", StringComparison.Ordinal) && ApplyMacroLine(prefs, key, value)) continue;
                    switch (key)
                    {
                        case "app.mode":
                            prefs.Mode = ParseOverlayMode(value);
                            break;
                        case "app.monitor":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.MonitorIndex = n;
                            break;
                        case "app.offsetx":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.OffsetX = n;
                            break;
                        case "app.offsety":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.OffsetY = n;
                            break;
                        case "app.keepontop":
                            prefs.KeepOnTop = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "app.hotkey":
                            prefs.Hotkey = ParseHotkey(value);
                            break;
                        case "app.holdhide":
                            prefs.HoldHide = ParseHoldHide(value);
                            break;
                        case "app.hidetoggle":
                            prefs.HideToggle = ParseHoldHide(value);
                            break;
                        case "app.holdhidevk":
                            prefs.HoldHideCustomVk = ParseInt(value);
                            break;
                        case "app.hidetogglevk":
                            prefs.HideToggleCustomVk = ParseInt(value);
                            break;
                        case "app.startwithwindows":
                            prefs.StartWithWindows = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "app.hintsshown":
                            prefs.HintsShown = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "app.showoverlayonstart":
                            prefs.ShowOverlayOnStart = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "app.theme":
                            prefs.Theme = value;
                            break;
                        case "app.smoothanims":
                            prefs.SmoothAnimations = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "macro.enabled":
                            prefs.Macro.Enabled = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "macro.trigger":
                            prefs.Macro.Trigger = value;
                            break;
                        case "macro.steps":
                            prefs.Macro.DecodeSteps(value);
                            break;
                        case "macro.repeat":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.Macro.Repeat = n;
                            break;
                        case "macro.randomdelay":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.Macro.RandomDelayMs = n;
                            break;
                        case "macro.index":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.MacroIndex = n;
                            break;
                        case "res.game":
                            prefs.ResolutionGamePath = value;
                            break;
                        case "res.args":
                            prefs.ResolutionArgs = value;
                            break;
                        case "res.width":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.ResolutionWidth = n;
                            break;
                        case "res.height":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.ResolutionHeight = n;
                            break;
                        case "res.refresh":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.ResolutionRefresh = n;
                            break;
                        case "graphics.game":
                            prefs.GraphicsGamePath = value;
                            break;
                        case "graphics.disablefsopt":
                            prefs.GraphicsDisableFullscreenOpt = value == "1";
                            break;
                        case "graphics.highgpu":
                            prefs.GraphicsHighGpu = value == "1";
                            break;
                        case "graphics.highpriority":
                            prefs.GraphicsHighPriority = value == "1";
                            break;
                        case "graphics.gamemode":
                            prefs.GraphicsGameMode = value == "1";
                            break;
                        case "graphics.disabledvr":
                            prefs.GraphicsDisableDvr = value == "1";
                            break;
                        case "filter.enabled":
                            prefs.ScreenFilterEnabled = value == "1";
                            break;
                        case "filter.app":
                            prefs.ScreenFilterAppPath = value;
                            break;
                        case "filter.window":
                            prefs.ScreenFilterWindowTitle = value;
                            break;
                        case "filter.color":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.ScreenFilterColor = n;
                            break;
                        case "filter.strength":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.ScreenFilterStrength = n;
                            break;
                        case "grade.enabled":
                            prefs.GradeEnabled = value == "1";
                            break;
                        case "grade.preset":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradePreset = n;
                            break;
                        case "grade.brightness":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeBrightness = n;
                            break;
                        case "grade.contrast":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeContrast = n;
                            break;
                        case "grade.gamma":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeGamma = n;
                            break;
                        case "grade.shadows":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeShadows = n;
                            break;
                        case "grade.highlights":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeHighlights = n;
                            break;
                        case "grade.temperature":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeTemperature = n;
                            break;
                        case "grade.tint":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.GradeTint = n;
                            break;
                        case "grade.gameonly":
                            prefs.GradeGameOnly = value == "1";
                            break;
                        case "audio.enabled":
                            prefs.AudioEnhancerEnabled = value == "1";
                            break;
                        case "audio.preset":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.AudioPreset = n;
                            break;
                        case "audio.sharpness":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.AudioSharpness = n;
                            break;
                        case "audio.bass":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.AudioBass = n;
                            break;
                        case "audio.volume":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.AudioVolume = n;
                            break;
                        case "audio.source":
                            prefs.AudioSource = value;
                            break;
                        case "audio.target":
                            prefs.AudioTarget = value;
                            break;
                        case "hud.enabled":
                            prefs.HudEnabled = value == "1";
                            break;
                        case "hud.position":
                            prefs.HudPosition = value;
                            break;
                        case "hud.scale":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.HudScale = n;
                            break;
                        case "hud.opacity":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) prefs.HudOpacity = n;
                            break;
                        case "hud.showfps":
                            prefs.HudShowFps = value == "1";
                            break;
                        case "hud.showping":
                            prefs.HudShowPing = value == "1";
                            break;
                        case "hud.pinghost":
                            prefs.HudPingHost = value;
                            break;
                        case "hud.pingauto":
                            prefs.HudPingAuto = value == "1";
                            break;
                        case "hud.showcpu":
                            prefs.HudShowCpu = value == "1";
                            break;
                        case "hud.showram":
                            prefs.HudShowRam = value == "1";
                            break;
                        case "hud.showgraph":
                            prefs.HudShowGraph = value == "1";
                            break;
                        case "app.autoswitchprofiles":
                            prefs.AutoSwitchProfiles = value == "1";
                            break;
                        case "app.profilerestorecrosshair":
                            prefs.ProfileRestoreCrosshair = value == "1";
                            break;
                        case "app.anchortogame":
                            prefs.AnchorToGameWindow = value == "1";
                            break;
                        case "app.hudhotkey":
                            prefs.HudHotkey = ParseHudHotkey(value);
                            break;
                    }
                }
            }
            catch
            {
            }
            prefs.Sanitize();
            return prefs;
        }

        public static void SavePresets(Dictionary<string, CrosshairSettings> presets, string selectedId)
        {
            SavePresets(presets, selectedId, new AppPreferences());
        }

        public static void SavePresets(Dictionary<string, CrosshairSettings> presets, string selectedId, AppPreferences preferences)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                List<string> lines = new List<string>();
                lines.Add("# GameHelper settings");
                lines.Add("version=8");

                CrosshairPreset selected = Presets.FindById(selectedId);
                if (selected == null) selected = Presets.All[0];
                selectedId = selected.Id;
                lines.Add("selected=" + selectedId);

                AppPreferences prefs = preferences != null ? preferences : new AppPreferences();
                prefs.Sanitize();
                lines.Add("app.mode=" + prefs.Mode.ToString().ToLowerInvariant());
                lines.Add("app.monitor=" + prefs.MonitorIndex.ToString(CultureInfo.InvariantCulture));
                lines.Add("app.offsetx=" + prefs.OffsetX.ToString(CultureInfo.InvariantCulture));
                lines.Add("app.offsety=" + prefs.OffsetY.ToString(CultureInfo.InvariantCulture));
                lines.Add("app.keepontop=" + (prefs.KeepOnTop ? "1" : "0"));
                lines.Add("app.hotkey=" + prefs.Hotkey.ToString().ToLowerInvariant());
                lines.Add("app.holdhide=" + prefs.HoldHide.ToString().ToLowerInvariant());
                lines.Add("app.hidetoggle=" + prefs.HideToggle.ToString().ToLowerInvariant());
                lines.Add("app.holdhidevk=" + prefs.HoldHideCustomVk.ToString(CultureInfo.InvariantCulture));
                lines.Add("app.hidetogglevk=" + prefs.HideToggleCustomVk.ToString(CultureInfo.InvariantCulture));
                lines.Add("app.startwithwindows=" + (prefs.StartWithWindows ? "1" : "0"));
                lines.Add("app.hintsshown=" + (prefs.HintsShown ? "1" : "0"));
                lines.Add("app.showoverlayonstart=" + (prefs.ShowOverlayOnStart ? "1" : "0"));
                lines.Add("app.theme=" + prefs.Theme);
                lines.Add("app.smoothanims=" + (prefs.SmoothAnimations ? "1" : "0"));
                lines.Add("macro.enabled=" + (prefs.Macro.Enabled ? "1" : "0"));
                lines.Add("macro.trigger=" + prefs.Macro.Trigger);
                lines.Add("macro.repeat=" + prefs.Macro.Repeat);
                lines.Add("macro.randomdelay=" + prefs.Macro.RandomDelayMs);
                lines.Add("macro.steps=" + prefs.Macro.EncodeSteps());
                lines.Add("macro.index=" + prefs.MacroIndex.ToString(CultureInfo.InvariantCulture));
                lines.Add("macro.count=" + prefs.Macros.Count.ToString(CultureInfo.InvariantCulture));
                for (int mi = 0; mi < prefs.Macros.Count; mi++)
                {
                    MacroConfig one = prefs.Macros[mi];
                    if (one == null) continue;
                    string mp = "macro." + mi.ToString(CultureInfo.InvariantCulture) + ".";
                    lines.Add(mp + "name=" + one.Name);
                    lines.Add(mp + "enabled=" + (one.Enabled ? "1" : "0"));
                    lines.Add(mp + "trigger=" + one.Trigger);
                    lines.Add(mp + "repeat=" + one.Repeat.ToString(CultureInfo.InvariantCulture));
                    lines.Add(mp + "randomdelay=" + one.RandomDelayMs.ToString(CultureInfo.InvariantCulture));
                    lines.Add(mp + "steps=" + one.EncodeSteps());
                }
                lines.Add("res.game=" + prefs.ResolutionGamePath);
                lines.Add("res.args=" + prefs.ResolutionArgs);
                lines.Add("res.width=" + prefs.ResolutionWidth.ToString(CultureInfo.InvariantCulture));
                lines.Add("res.height=" + prefs.ResolutionHeight.ToString(CultureInfo.InvariantCulture));
                lines.Add("res.refresh=" + prefs.ResolutionRefresh.ToString(CultureInfo.InvariantCulture));
                lines.Add("graphics.game=" + prefs.GraphicsGamePath);
                lines.Add("graphics.disablefsopt=" + (prefs.GraphicsDisableFullscreenOpt ? "1" : "0"));
                lines.Add("graphics.highgpu=" + (prefs.GraphicsHighGpu ? "1" : "0"));
                lines.Add("graphics.highpriority=" + (prefs.GraphicsHighPriority ? "1" : "0"));
                lines.Add("graphics.gamemode=" + (prefs.GraphicsGameMode ? "1" : "0"));
                lines.Add("graphics.disabledvr=" + (prefs.GraphicsDisableDvr ? "1" : "0"));
                lines.Add("filter.enabled=" + (prefs.ScreenFilterEnabled ? "1" : "0"));
                lines.Add("filter.app=" + prefs.ScreenFilterAppPath);
                lines.Add("filter.window=" + prefs.ScreenFilterWindowTitle);
                lines.Add("filter.color=" + prefs.ScreenFilterColor.ToString(CultureInfo.InvariantCulture));
                lines.Add("filter.strength=" + prefs.ScreenFilterStrength.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.enabled=" + (prefs.GradeEnabled ? "1" : "0"));
                lines.Add("grade.preset=" + prefs.GradePreset.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.brightness=" + prefs.GradeBrightness.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.contrast=" + prefs.GradeContrast.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.gamma=" + prefs.GradeGamma.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.shadows=" + prefs.GradeShadows.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.highlights=" + prefs.GradeHighlights.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.temperature=" + prefs.GradeTemperature.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.tint=" + prefs.GradeTint.ToString(CultureInfo.InvariantCulture));
                lines.Add("grade.gameonly=" + (prefs.GradeGameOnly ? "1" : "0"));
                lines.Add("audio.enabled=" + (prefs.AudioEnhancerEnabled ? "1" : "0"));
                lines.Add("audio.preset=" + prefs.AudioPreset.ToString(CultureInfo.InvariantCulture));
                lines.Add("audio.sharpness=" + prefs.AudioSharpness.ToString(CultureInfo.InvariantCulture));
                lines.Add("audio.bass=" + prefs.AudioBass.ToString(CultureInfo.InvariantCulture));
                lines.Add("audio.volume=" + prefs.AudioVolume.ToString(CultureInfo.InvariantCulture));
                lines.Add("audio.source=" + (prefs.AudioSource == null ? "" : prefs.AudioSource));
                lines.Add("audio.target=" + (prefs.AudioTarget == null ? "" : prefs.AudioTarget));
                lines.Add("hud.enabled=" + (prefs.HudEnabled ? "1" : "0"));
                lines.Add("hud.position=" + prefs.HudPosition);
                lines.Add("hud.scale=" + prefs.HudScale.ToString(CultureInfo.InvariantCulture));
                lines.Add("hud.opacity=" + prefs.HudOpacity.ToString(CultureInfo.InvariantCulture));
                lines.Add("hud.showfps=" + (prefs.HudShowFps ? "1" : "0"));
                lines.Add("hud.showping=" + (prefs.HudShowPing ? "1" : "0"));
                lines.Add("hud.pinghost=" + prefs.HudPingHost);
                lines.Add("hud.pingauto=" + (prefs.HudPingAuto ? "1" : "0"));
                lines.Add("hud.showcpu=" + (prefs.HudShowCpu ? "1" : "0"));
                lines.Add("hud.showram=" + (prefs.HudShowRam ? "1" : "0"));
                lines.Add("hud.showgraph=" + (prefs.HudShowGraph ? "1" : "0"));
                lines.Add("app.autoswitchprofiles=" + (prefs.AutoSwitchProfiles ? "1" : "0"));
                lines.Add("app.profilerestorecrosshair=" + (prefs.ProfileRestoreCrosshair ? "1" : "0"));
                lines.Add("app.anchortogame=" + (prefs.AnchorToGameWindow ? "1" : "0"));
                lines.Add("app.hudhotkey=" + prefs.HudHotkey.ToString().ToLowerInvariant());

                CrosshairSettings current;
                if (!presets.TryGetValue(selectedId, out current))
                {
                    current = CreatePresetDefaults(selected);
                    presets[selectedId] = current;
                }

                for (int i = 0; i < Presets.All.Length; i++)
                {
                    CrosshairPreset preset = Presets.All[i];
                    CrosshairSettings s;
                    if (!presets.TryGetValue(preset.Id, out s)) continue;

                    s.Style = preset.Style;
                    if (preset.Id == "crossdot" || preset.Id == "circledot") s.ShowDot = true;
                    s.Sanitize();

                    string prefix = "preset." + preset.Id + ".";
                    lines.Add(prefix + "size=" + s.Size.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "thickness=" + s.Thickness.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "gap=" + s.Gap.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "showdot=" + (s.ShowDot ? "1" : "0"));
                    lines.Add(prefix + "outline=" + (s.Outline ? "1" : "0"));
                    lines.Add(prefix + "opacity=" + s.Opacity.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "color=" + s.Color.ToArgb().ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "outlinewidth=" + s.OutlineWidth.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "dotsize=" + s.DotSize.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "scale=" + s.Scale.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "rotation=" + s.Rotation.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "glow=" + (s.Glow ? "1" : "0"));
                    lines.Add(prefix + "glowstrength=" + s.GlowStrength.ToString(CultureInfo.InvariantCulture));
                    lines.Add(prefix + "roundcaps=" + (s.RoundCaps ? "1" : "0"));
                    lines.Add(prefix + "image=" + s.ImagePath);
                    lines.Add(prefix + "imagescale=" + s.ImageScale.ToString(CultureInfo.InvariantCulture));
                }

                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch
            {
            }
        }

        public static string JsonPath
        {
            get { return Path.Combine(Folder, "settings.json"); }
        }

        /// <summary>
        /// Снимок всех основных настроек в settings.json.
        /// Вызывается при каждом сохранении и при закрытии программы.
        /// INI остаётся рабочим форматом, JSON — читаемый резерв.
        /// </summary>
        public static void SaveSnapshotJson(AppPreferences prefs, string selectedId)
        {
            try
            {
                if (prefs == null) return;
                prefs.Sanitize();

                SettingsSnapshot snapshot = new SettingsSnapshot();
                snapshot.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                snapshot.appVersion = Application.ProductVersion;
                snapshot.theme = prefs.Theme;
                snapshot.smoothAnimations = prefs.SmoothAnimations;
                snapshot.selectedCrosshair = selectedId == null ? "" : selectedId;
                snapshot.overlayMode = prefs.Mode.ToString().ToLowerInvariant();
                snapshot.monitor = prefs.MonitorIndex;
                snapshot.crosshairHotkey = prefs.Hotkey.ToString().ToLowerInvariant();
                snapshot.holdHideKey = prefs.HoldHide.ToString().ToLowerInvariant();
                snapshot.hudHotkey = prefs.HudHotkey.ToString().ToLowerInvariant();
                snapshot.startWithWindows = prefs.StartWithWindows;
                snapshot.showOverlayOnStart = prefs.ShowOverlayOnStart;
                snapshot.hudEnabled = prefs.HudEnabled;
                snapshot.hudPosition = prefs.HudPosition;
                snapshot.hudOpacity = prefs.HudOpacity;
                snapshot.autoSwitchProfiles = prefs.AutoSwitchProfiles;
                snapshot.macroEnabled = prefs.Macro.Enabled;
                snapshot.macroTrigger = prefs.Macro.Trigger;
                snapshot.macroSteps = prefs.Macro.EncodeSteps();
                snapshot.resolutionGame = prefs.ResolutionGamePath;
                snapshot.graphicsGame = prefs.GraphicsGamePath;
                snapshot.screenFilterEnabled = prefs.ScreenFilterEnabled;
                snapshot.screenFilterStrength = prefs.ScreenFilterStrength;

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(snapshot);
                Directory.CreateDirectory(Folder);
                File.WriteAllText(JsonPath, json, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static CrosshairPreset ResolvePreset(string rawKey, CrosshairSettings s)
        {
            CrosshairPreset card = Presets.FindById(rawKey);
            if (card != null)
            {
                if (s.ShowDot != card.ShowDot)
                {
                    CrosshairPreset variant = Presets.Find(card.Style, s.ShowDot);
                    if (variant != null) card = variant;
                }
                return card;
            }

            CrosshairStyle style;
            if (!TryParseStyle(rawKey, out style)) return null;
            CrosshairPreset byDot = Presets.Find(style, s.ShowDot);
            if (byDot != null) return byDot;
            return Presets.Find(style, false);
        }

        private static CrosshairPreset ResolvePresetFromLegacy(CrosshairSettings s)
        {
            CrosshairPreset card = Presets.Find(s.Style, s.ShowDot);
            if (card == null) card = Presets.Find(s.Style, false);
            if (card == null && s.Style == CrosshairStyle.Dot) card = Presets.All[0];
            return card;
        }

        private static CrosshairPreset ResolveSelected(string selectedRaw, Dictionary<string, CrosshairSettings> presets, CrosshairSettings legacy)
        {
            if (!string.IsNullOrEmpty(selectedRaw))
            {
                CrosshairPreset card = Presets.FindById(selectedRaw);
                if (card == null)
                {
                    CrosshairStyle style;
                    if (TryParseStyle(selectedRaw, out style))
                    {
                        card = Presets.Find(style, legacy.ShowDot);
                        if (card == null) card = Presets.Find(style, false);
                    }
                }

                if (card != null)
                {
                    CrosshairSettings slot;
                    if (presets.TryGetValue(card.Id, out slot)) return card;

                    // Версия 2 хранила ключи по стилю. Если выбран Cross,
                    // а реальный профиль был Cross + точка, берём его.
                    if (presets.ContainsKey("crossdot") && card.Style == CrosshairStyle.Cross)
                    {
                        return Presets.FindById("crossdot");
                    }
                    if (presets.ContainsKey("circledot") && card.Style == CrosshairStyle.Circle)
                    {
                        return Presets.FindById("circledot");
                    }

                    foreach (KeyValuePair<string, CrosshairSettings> pair in presets)
                    {
                        CrosshairPreset p = Presets.FindById(pair.Key);
                        if (p != null && p.Style == card.Style) return p;
                    }
                    return card;
                }
            }

            CrosshairPreset legacyCard = ResolvePresetFromLegacy(legacy);
            if (legacyCard != null)
            {
                CrosshairSettings slot;
                if (presets.TryGetValue(legacyCard.Id, out slot)) return legacyCard;
                foreach (KeyValuePair<string, CrosshairSettings> pair in presets)
                {
                    CrosshairPreset p = Presets.FindById(pair.Key);
                    if (p != null && p.Style == legacyCard.Style) return p;
                }
                return legacyCard;
            }
            return null;
        }

        private static CrosshairSettings CreatePresetDefaults(CrosshairPreset preset)
        {
            CrosshairSettings s = preset.ToSettings(Theme.SwatchMint, true, 100);
            s.Style = preset.Style;
            s.ShowDot = preset.ShowDot;
            s.Sanitize();
            return s;
        }

        private static void ApplyField(CrosshairSettings s, string key, string value)
        {
            int n;
            CrosshairStyle style;
            switch (key)
            {
                case "style":
                    if (TryParseStyle(value, out style)) s.Style = style;
                    break;
                case "size":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Size = n;
                    break;
                case "thickness":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Thickness = n;
                    break;
                case "gap":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Gap = n;
                    break;
                case "showdot":
                    s.ShowDot = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "outline":
                    s.Outline = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "opacity":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Opacity = n;
                    break;
                case "color":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Color = Color.FromArgb(n);
                    break;
                case "outlinewidth":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.OutlineWidth = n;
                    break;
                case "dotsize":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.DotSize = n;
                    break;
                case "scale":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Scale = n;
                    break;
                case "rotation":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.Rotation = n;
                    break;
                case "glow":
                    s.Glow = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "glowstrength":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.GlowStrength = n;
                    break;
                case "roundcaps":
                    s.RoundCaps = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "image":
                    s.ImagePath = value ?? "";
                    break;
                case "imagescale":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) s.ImageScale = n;
                    break;
            }
        }

        private static OverlayMode ParseOverlayMode(string value)
        {
            try
            {
                object parsed = Enum.Parse(typeof(OverlayMode), value, true);
                if (Enum.IsDefined(typeof(OverlayMode), parsed)) return (OverlayMode)parsed;
            }
            catch
            {
            }
            return OverlayMode.Compact;
        }

        private static HudHotkeyPreset ParseHudHotkey(string value)
        {
            try
            {
                object parsed = Enum.Parse(typeof(HudHotkeyPreset), value, true);
                if (Enum.IsDefined(typeof(HudHotkeyPreset), parsed)) return (HudHotkeyPreset)parsed;
            }
            catch
            {
            }
            return HudHotkeyPreset.CtrlAltH;
        }

        private static int ParseInt(string value)
        {
            int n;
            return int.TryParse(value, System.Globalization.NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        private static HoldHidePreset ParseHoldHide(string value)
        {
            try
            {
                object parsed = Enum.Parse(typeof(HoldHidePreset), value, true);
                if (Enum.IsDefined(typeof(HoldHidePreset), parsed)) return (HoldHidePreset)parsed;
            }
            catch
            {
            }
            return HoldHidePreset.Off;
        }

        private static HotkeyPreset ParseHotkey(string value)
        {
            try
            {
                object parsed = Enum.Parse(typeof(HotkeyPreset), value, true);
                if (Enum.IsDefined(typeof(HotkeyPreset), parsed)) return (HotkeyPreset)parsed;
            }
            catch
            {
            }
            return HotkeyPreset.CtrlAltX;
        }

        private static bool TryParseStyle(string value, out CrosshairStyle style)
        {
            style = CrosshairStyle.Cross;
            try
            {
                object parsed = Enum.Parse(typeof(CrosshairStyle), value, true);
                if (!Enum.IsDefined(typeof(CrosshairStyle), parsed)) return false;
                style = (CrosshairStyle)parsed;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}