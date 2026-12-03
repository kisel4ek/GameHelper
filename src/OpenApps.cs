using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class OpenAppInfo
    {
        public string Title = "";
        public string ProcessName = "";
        public string ExePath = "";
        public int ProcessId = 0;
        public IntPtr Handle = IntPtr.Zero;

        public string ShortTitle
        {
            get { return Shorten(Title, 48); }
        }

        public string Display
        {
            get
            {
                string name = string.IsNullOrEmpty(ProcessName) ? Path.GetFileName(ExePath) : ProcessName;
                return ShortTitle + "  ·  " + name;
            }
        }

        private static string Shorten(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return "Без названия";
            value = value.Trim();
            return value.Length > max ? value.Substring(0, max - 1) + "…" : value;
        }
    }

    internal static class OpenAppService
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out NativeRect rect, int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const uint GA_ROOT = 2;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        public static List<OpenAppInfo> List()
        {
            List<OpenAppInfo> result = new List<OpenAppInfo>();
            int ownPid = Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd)) return true;
                int length = GetWindowTextLength(hWnd);
                if (length <= 0) return true;
                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

                uint pidValue;
                GetWindowThreadProcessId(hWnd, out pidValue);
                int pid = unchecked((int)pidValue);
                if (pid == ownPid || pid <= 0) return true;

                string title = ReadTitle(hWnd);
                if (title.Length == 0) return true;

                string path = TryGetPath(pid);
                if (path.Length == 0) return true;
                string file = Path.GetFileName(path);
                if (file.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ||
                    file.Equals("GameHelper.exe", StringComparison.OrdinalIgnoreCase) ||
                    file.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return true;

                OpenAppInfo info = new OpenAppInfo();
                info.Title = title;
                info.ExePath = path;
                info.ProcessName = Path.GetFileNameWithoutExtension(path);
                info.ProcessId = pid;
                info.Handle = hWnd;
                result.Add(info);
                return true;
            }, IntPtr.Zero);

            result.Sort(delegate(OpenAppInfo a, OpenAppInfo b)
            {
                int byName = string.Compare(a.ProcessName, b.ProcessName, StringComparison.CurrentCultureIgnoreCase);
                if (byName != 0) return byName;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        public static OpenAppInfo FindByPath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return null;
            string wanted;
            try { wanted = Path.GetFullPath(exePath.Trim()); }
            catch { return null; }

            List<OpenAppInfo> apps = List();
            for (int i = 0; i < apps.Count; i++)
            {
                string current;
                try { current = Path.GetFullPath(apps[i].ExePath); }
                catch { continue; }
                if (string.Equals(current, wanted, StringComparison.OrdinalIgnoreCase)) return apps[i];
            }
            return null;
        }

        public static IntPtr FindWindowForPath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return IntPtr.Zero;

            // Prefer the active window: games with a launcher often have
            // several windows in the same process.
            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero)
            {
                IntPtr root = GetAncestor(foreground, GA_ROOT);
                if (root != IntPtr.Zero)
                {
                    uint pidValue;
                    GetWindowThreadProcessId(root, out pidValue);
                    string activePath = TryGetPath(unchecked((int)pidValue));
                    if (SamePath(activePath, exePath)) return root;
                }
            }

            OpenAppInfo info = FindByPath(exePath);
            return info == null ? IntPtr.Zero : info.Handle;
        }

        public static IntPtr FindWindowForPath(string exePath, string windowTitle)
        {
            if (string.IsNullOrEmpty(windowTitle)) return FindWindowForPath(exePath);
            List<OpenAppInfo> windows = ListWindowsForPath(exePath);
            for (int i = 0; i < windows.Count; i++)
            {
                if (string.Equals(windows[i].Title, windowTitle, StringComparison.Ordinal))
                    return windows[i].Handle;
            }
            return IntPtr.Zero;
        }

        public static List<OpenAppInfo> ListWindowsForPath(string exePath)
        {
            List<OpenAppInfo> result = new List<OpenAppInfo>();
            if (string.IsNullOrEmpty(exePath)) return result;

            List<OpenAppInfo> all = List();
            for (int i = 0; i < all.Count; i++)
            {
                if (SamePath(all[i].ExePath, exePath)) result.Add(all[i]);
            }

            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero)
            {
                IntPtr root = GetAncestor(foreground, GA_ROOT);
                for (int i = 1; i < result.Count; i++)
                {
                    if (result[i].Handle == root)
                    {
                        OpenAppInfo active = result[i];
                        result.RemoveAt(i);
                        result.Insert(0, active);
                        break;
                    }
                }
            }
            return result;
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Путь .exe процесса, чьё окно сейчас активно (для привязки эффектов к игре).</summary>
        public static string ForegroundProcessPath()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return "";
            IntPtr root = GetAncestor(foreground, GA_ROOT);
            if (root == IntPtr.Zero) root = foreground;
            uint pid;
            GetWindowThreadProcessId(root, out pid);
            return TryGetPath(unchecked((int)pid));
        }

        public static bool IsAlive(IntPtr target)
        {
            return target != IntPtr.Zero && IsWindow(target);
        }

        public static bool IsForeground(IntPtr target)
        {
            if (target == IntPtr.Zero || !IsWindow(target)) return false;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            IntPtr root = GetAncestor(foreground, GA_ROOT);
            return root == target || foreground == target;
        }

        public static bool IsUsableWindow(IntPtr target)
        {
            return target != IntPtr.Zero && IsWindow(target) && IsWindowVisible(target) && !IsIconic(target);
        }

        public static Rectangle GetWindowBounds(IntPtr hWnd)
        {
            NativeRect rect;
            int size = Marshal.SizeOf(typeof(NativeRect));
            if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, size) != 0)
            {
                if (!GetWindowRect(hWnd, out rect)) return Rectangle.Empty;
            }
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width <= 0 || height <= 0) return Rectangle.Empty;
            return new Rectangle(rect.Left, rect.Top, width, height);
        }

        public static string TryGetPath(int pid)
        {
            IntPtr handle = OpenProcess(0x1000, false, pid);
            if (handle != IntPtr.Zero)
            {
                try
                {
                    StringBuilder buffer = new StringBuilder(1024);
                    int size = buffer.Capacity;
                    if (QueryFullProcessImageName(handle, 0, buffer, ref size) && size > 0)
                    {
                        return buffer.ToString(0, size);
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }

            try
            {
                using (Process process = Process.GetProcessById(pid))
                {
                    if (process.MainModule == null) return "";
                    string path = process.MainModule.FileName;
                    return string.IsNullOrEmpty(path) ? "" : path;
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ReadTitle(IntPtr hWnd)
        {
            int length = GetWindowTextLength(hWnd);
            if (length <= 0) return "";
            StringBuilder builder = new StringBuilder(length + 2);
            GetWindowText(hWnd, builder, builder.Capacity);
            return builder.ToString().Trim();
        }
    }

    internal sealed class AppPicker : BufferedControl
    {
        private readonly ContextMenuStrip _menu;
        private OpenAppInfo _selected;
        private string _manualPath = "";
        private bool _hover;
        private bool _applicationMode;

        public event EventHandler SelectionChanged;

        public AppPicker()
        {
            Height = 30;
            TabStop = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, false);

            _menu = new ContextMenuStrip();
            _menu.MinimumSize = new Size(520, 0);
            _menu.MaximumSize = new Size(520, 620);
            _menu.Width = 520;
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = false;
            _menu.BackColor = Theme.SurfaceRaised;
            _menu.ForeColor = Theme.Text;
            _menu.Font = Theme.Small;
            _menu.Renderer = new AppMenuRenderer();
        }

        public string SelectedPath
        {
            get { return _selected != null ? _selected.ExePath : _manualPath; }
        }

        public string SelectedTitle
        {
            get { return _selected != null ? _selected.Title : ""; }
        }

        public int SelectedProcessId
        {
            get { return _selected != null ? _selected.ProcessId : 0; }
        }

        public IntPtr SelectedHandle
        {
            get { return _selected != null ? _selected.Handle : IntPtr.Zero; }
        }

        public bool ApplicationMode
        {
            get { return _applicationMode; }
            set
            {
                if (_applicationMode == value) return;
                _applicationMode = value;
                Invalidate();
            }
        }

        public void SetPath(string path)
        {
            _manualPath = path == null ? "" : path.Trim();
            _selected = null;
            Invalidate();
        }

        public void RefreshSelection()
        {
            if (_selected == null) return;
            OpenAppInfo info = OpenAppService.FindByPath(_selected.ExePath);
            if (info != null && info.Handle != _selected.Handle)
            {
                _selected = info;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowMenu();
            }
            base.OnMouseUp(e);
        }

        private void ShowMenu()
        {
            List<OpenAppInfo> apps = OpenAppService.List();
            if (_applicationMode)
            {
                List<OpenAppInfo> unique = new List<OpenAppInfo>();
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < apps.Count; i++)
                {
                    string path = apps[i].ExePath;
                    if (string.IsNullOrEmpty(path) || seen.ContainsKey(path)) continue;
                    seen[path] = true;
                    unique.Add(apps[i]);
                }
                apps = unique;
            }
            _menu.Items.Clear();

            if (apps.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Нет открытых приложений с окном");
                empty.Enabled = false;
                StyleMenuItem(empty);
                _menu.Items.Add(empty);
            }
            else
            {
                for (int i = 0; i < apps.Count; i++)
                {
                    OpenAppInfo info = apps[i];
                    string label = _applicationMode ? info.ProcessName + ".exe" : info.Display;
                    ToolStripMenuItem item = new ToolStripMenuItem(label);
                    item.Tag = info;
                    item.ToolTipText = info.ExePath;
                    StyleMenuItem(item);
                    item.Click += delegate
                    {
                        _selected = info;
                        _manualPath = info.ExePath;
                        Invalidate();
                        if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                    };
                    _menu.Items.Add(item);
                }
            }

            _menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem refresh = new ToolStripMenuItem("Обновить список");
            StyleMenuItem(refresh);
            refresh.Click += delegate { ShowMenu(); };
            _menu.Items.Add(refresh);

            _menu.Width = 520;
            _menu.Show(this, new Point(0, Height + 4), ToolStripDropDownDirection.BelowRight);
        }

        private static void StyleMenuItem(ToolStripMenuItem item)
        {
            item.AutoSize = false;
            item.Height = 28;
            item.Width = 500;
            item.Padding = new Padding(8, 0, 8, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            Theme.Setup(g);

            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(box, Theme.ControlRadius))
            using (SolidBrush fill = new SolidBrush(_hover ? Theme.SurfaceHover : Theme.SurfaceRaised))
            using (Pen border = new Pen(_hover ? Theme.Alpha(Theme.Accent, 120) : Theme.BorderSoft, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            string primary;
            string secondary = "";
            if (_selected != null)
            {
                if (_applicationMode)
                {
                    primary = _selected.ProcessName + ".exe";
                    secondary = _selected.ExePath;
                }
                else
                {
                    primary = _selected.Title;
                    secondary = _selected.ProcessName + ".exe";
                }
            }
            else if (_manualPath.Length > 0)
            {
                primary = Path.GetFileName(_manualPath);
                secondary = _manualPath;
            }
            else
            {
                primary = "Выберите приложение";
                secondary = "Нажмите, чтобы увидеть запущенные игры и программы";
            }

            DrawEllipsis(g, primary, Theme.Body, _selected != null || _manualPath.Length > 0 ? Theme.Text : Theme.Muted, 12f, 6f, Width - 42f, 20f);
            if (secondary.Length > 0 && Height >= 44)
            {
                DrawEllipsis(g, secondary, Theme.Tiny, Theme.MutedDim, 12f, 24f, Width - 42f, 14f);
            }

            using (Pen chevron = new Pen(_hover ? Theme.Accent : Theme.MutedDim, 1.5f))
            {
                chevron.StartCap = LineCap.Round;
                chevron.EndCap = LineCap.Round;
                float cx = Width - 16f;
                float cy = Height / 2f;
                g.DrawLine(chevron, cx - 4f, cy - 3f, cx, cy + 1f);
                g.DrawLine(chevron, cx, cy + 1f, cx + 4f, cy - 3f);
            }
        }

        internal static void DrawEllipsis(Graphics g, string text, Font font, Color color, float x, float y, float width, float height)
        {
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, font, brush, new RectangleF(x, y, width, height), format);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _menu.Dispose();
            base.Dispose(disposing);
        }

        internal sealed class AppMenuRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(Theme.SurfaceRaised);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (Pen pen = new Pen(Theme.BorderSoft, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                }
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Rectangle r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
                using (GraphicsPath path = Theme.RoundRect(r, Theme.CardRadius))
                using (SolidBrush brush = new SolidBrush(Theme.SurfaceHover))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                Color color = e.Item.Enabled ? (e.Item.Selected ? Theme.Text : Theme.TextSoft) : Theme.MutedDim;
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, color, e.TextFormat);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                using (Pen pen = new Pen(Theme.BorderSoft, 1f))
                {
                    e.Graphics.DrawLine(pen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2);
                }
            }
        }
    }
    internal sealed class WindowPicker : BufferedControl
    {
        private readonly ContextMenuStrip _menu;
        private List<OpenAppInfo> _windows = new List<OpenAppInfo>();
        private OpenAppInfo _selected;
        private bool _hover;

        public event EventHandler SelectionChanged;
        public event EventHandler RefreshRequested;

        public WindowPicker()
        {
            Height = 30;
            TabStop = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, false);

            _menu = new ContextMenuStrip();
            _menu.MinimumSize = new Size(520, 0);
            _menu.MaximumSize = new Size(520, 620);
            _menu.Width = 520;
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = false;
            _menu.BackColor = Theme.SurfaceRaised;
            _menu.ForeColor = Theme.Text;
            _menu.Font = Theme.Small;
            _menu.Renderer = new AppPicker.AppMenuRenderer();
        }

        public OpenAppInfo Selected
        {
            get { return _selected; }
        }

        public string SelectedTitle
        {
            get { return _selected == null ? "" : _selected.Title; }
        }

        public IntPtr SelectedHandle
        {
            get { return _selected == null ? IntPtr.Zero : _selected.Handle; }
        }

        public int WindowCount
        {
            get { return _windows.Count; }
        }

        public void SetWindows(List<OpenAppInfo> windows, string title, IntPtr handle)
        {
            _windows = windows == null ? new List<OpenAppInfo>() : windows;
            _selected = null;

            if (handle != IntPtr.Zero)
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    if (_windows[i].Handle == handle)
                    {
                        _selected = _windows[i];
                        break;
                    }
                }
            }

            if (_selected == null && !string.IsNullOrEmpty(title))
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    if (string.Equals(_windows[i].Title, title, StringComparison.Ordinal))
                    {
                        _selected = _windows[i];
                        break;
                    }
                }
            }

            if (_selected == null && _windows.Count == 1) _selected = _windows[0];
            Invalidate();
        }

        public void SelectFirst()
        {
            if (_windows.Count == 0) return;
            _selected = _windows[0];
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) ShowMenu();
            base.OnMouseUp(e);
        }

        private void ShowMenu()
        {
            _menu.Items.Clear();
            if (_windows.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("Нет открытых окон этого приложения");
                empty.Enabled = false;
                StyleMenuItem(empty);
                _menu.Items.Add(empty);
            }
            else
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    OpenAppInfo info = _windows[i];
                    string title = string.IsNullOrEmpty(info.Title) ? "Окно без названия" : info.Title;
                    ToolStripMenuItem item = new ToolStripMenuItem(title + "  ·  PID " + info.ProcessId);
                    item.Tag = info;
                    item.ToolTipText = info.ExePath;
                    StyleMenuItem(item);
                    item.Click += delegate
                    {
                        _selected = info;
                        Invalidate();
                        if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                    };
                    _menu.Items.Add(item);
                }
            }

            _menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem refresh = new ToolStripMenuItem("Обновить список окон");
            StyleMenuItem(refresh);
            refresh.Click += delegate
            {
                if (RefreshRequested != null) RefreshRequested(this, EventArgs.Empty);
            };
            _menu.Items.Add(refresh);

            _menu.Width = 520;
            _menu.Show(this, new Point(0, Height + 4), ToolStripDropDownDirection.BelowRight);
        }

        private static void StyleMenuItem(ToolStripMenuItem item)
        {
            item.AutoSize = false;
            item.Height = 28;
            item.Width = 500;
            item.Padding = new Padding(8, 0, 8, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Prepare(g);
            Theme.Setup(g);

            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(box, Theme.ControlRadius))
            using (SolidBrush fill = new SolidBrush(_hover ? Theme.SurfaceHover : Theme.SurfaceRaised))
            using (Pen border = new Pen(_hover ? Theme.Alpha(Theme.Accent, 120) : Theme.BorderSoft, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            string primary;
            string secondary;
            if (_selected != null)
            {
                primary = string.IsNullOrEmpty(_selected.Title) ? "Окно без названия" : _selected.Title;
                secondary = _selected.ProcessName + ".exe  ·  PID " + _selected.ProcessId;
            }
            else if (_windows.Count > 0)
            {
                primary = "Выберите окно приложения";
                secondary = "Доступно окон: " + _windows.Count;
            }
            else
            {
                primary = "Окно не выбрано";
                secondary = "Сначала выберите запущенное приложение";
            }

            AppPicker.DrawEllipsis(g, primary, Theme.Body, _selected != null ? Theme.Text : Theme.Muted, 12f, 4f, Width - 42f, 20f);
            AppPicker.DrawEllipsis(g, secondary, Theme.Tiny, Theme.MutedDim, 12f, 17f, Width - 42f, 12f);

            using (Pen chevron = new Pen(_hover ? Theme.Accent : Theme.MutedDim, 1.5f))
            {
                chevron.StartCap = LineCap.Round;
                chevron.EndCap = LineCap.Round;
                float cx = Width - 16f;
                float cy = Height / 2f;
                g.DrawLine(chevron, cx - 4f, cy - 3f, cx, cy + 1f);
                g.DrawLine(chevron, cx, cy + 1f, cx + 4f, cy - 3f);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _menu.Dispose();
            base.Dispose(disposing);
        }
    }

}