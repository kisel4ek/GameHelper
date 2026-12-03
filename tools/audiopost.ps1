Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public class GHPost {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, int f);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, int flags);
  [DllImport("user32.dll")] public static extern IntPtr GetFocus();
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  public static IntPtr Find(string title) { IntPtr found = IntPtr.Zero; EnumWindows(delegate(IntPtr h, IntPtr p) { StringBuilder sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero); return found; }
  public static IntPtr FindByRect(IntPtr parent, int left, int top, int w, int h) { IntPtr found = IntPtr.Zero; EnumChildWindows(parent, delegate(IntPtr c, IntPtr p) { RECT r; GetWindowRect(c, out r); if (r.Right - r.Left == w && r.Bottom - r.Top == h && r.Left == left && r.Top == top) { found = c; return false; } return true; }, IntPtr.Zero); return found; }
  public static void Save(IntPtr h, string path) { RECT r; GetClientRect(h, out r); Bitmap bmp = new Bitmap(r.Right, r.Bottom); Graphics g = Graphics.FromImage(bmp); IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 0); g.ReleaseHdc(dc); g.Dispose(); bmp.Save(path, ImageFormat.Png); bmp.Dispose(); }
}
'@ -ReferencedAssemblies System.Drawing
$h = [GHPost]::Find('GameHelper')
[GHPost]::ShowWindow($h, 9) | Out-Null
[GHPost]::SetWindowPos($h, [IntPtr](-1), 340, 122, 0, 0, 0x41) | Out-Null
Start-Sleep -Milliseconds 500
$navLp = [IntPtr]((433 -shl 16) -bor 100)
[GHPost]::PostMessage($h, 0x201, [IntPtr]1, $navLp) | Out-Null
[GHPost]::PostMessage($h, 0x202, [IntPtr]0, $navLp) | Out-Null
Start-Sleep -Milliseconds 700
$start = [GHPost]::FindByRect($h, 570, 628, 294, 40)
'start hwnd: ' + $start
$lp = [IntPtr]((20 -shl 16) -bor 147)
[GHPost]::PostMessage($start, 0x200, [IntPtr]::Zero, $lp) | Out-Null
[GHPost]::PostMessage($start, 0x201, [IntPtr]1, $lp) | Out-Null
[GHPost]::PostMessage($start, 0x202, [IntPtr]0, $lp) | Out-Null
Start-Sleep -Milliseconds 2500
$log = Join-Path $env:TEMP 'gh-audio.log'
if (Test-Path $log) { 'LOG:'; Get-Content $log } else { 'no log' }
[GHPost]::Save($h, 'C:\Users\User\AppData\Local\Temp\audio8.png')
'saved'