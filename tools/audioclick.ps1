param([string]$Out = 'C:\Users\User\AppData\Local\Temp\audio3.png', [int]$X = 300, [int]$Y = 526, [int]$NavY = 433)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public class GHHit {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, int f);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, int flags);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr ChildWindowFromPointEx(IntPtr parent, POINT pt, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT pt);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT pt);
  [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT pt);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  public static IntPtr Find(string title) { IntPtr found = IntPtr.Zero; EnumWindows(delegate(IntPtr h, IntPtr p) { StringBuilder sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero); return found; }
  public static void ClickParent(IntPtr h, int x, int y) { IntPtr lp = (IntPtr)((y << 16) | x); SendMessage(h, 0x200, IntPtr.Zero, lp); SendMessage(h, 0x201, (IntPtr)1, lp); SendMessage(h, 0x202, IntPtr.Zero, lp); }
  public static IntPtr FindByRect(IntPtr parent, POINT screen, int w, int h, int skip) { IntPtr found = IntPtr.Zero; EnumChildWindows(parent, delegate(IntPtr c, IntPtr p) { RECT r; GetWindowRect(c, out r); if (r.Right - r.Left == w && r.Bottom - r.Top == h && skip-- <= 0 && screen.X >= r.Left && screen.X < r.Right && screen.Y >= r.Top && screen.Y < r.Bottom) { found = c; return false; } return true; }, IntPtr.Zero); return found; }
  public static IntPtr DeepChild(IntPtr parent, POINT screen) { IntPtr best = IntPtr.Zero; long bestArea = long.MaxValue; EnumChildWindows(parent, delegate(IntPtr h, IntPtr p) { RECT r; GetWindowRect(h, out r); if (screen.X >= r.Left && screen.X < r.Right && screen.Y >= r.Top && screen.Y < r.Bottom) { long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top); if (area > 0 && area < bestArea) { bestArea = area; best = h; } } return true; }, IntPtr.Zero); return best; }
  public static string ClickChild(IntPtr parent, int x, int y) { POINT screen; screen.X = x; screen.Y = y; ClientToScreen(parent, ref screen); IntPtr child = FindByRect(parent, screen, 320, 34, 0); if (child == IntPtr.Zero) return "no child"; ScreenToClient(child, ref screen); IntPtr lp = (IntPtr)((screen.Y << 16) | screen.X); SendMessage(child, 0x200, IntPtr.Zero, lp); SendMessage(child, 0x201, (IntPtr)1, lp); SendMessage(child, 0x202, IntPtr.Zero, lp); return "child " + child; }
  public static void Save(IntPtr h, string path) { RECT r; GetClientRect(h, out r); Bitmap bmp = new Bitmap(r.Right, r.Bottom); Graphics g = Graphics.FromImage(bmp); IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 0); g.ReleaseHdc(dc); g.Dispose(); bmp.Save(path, ImageFormat.Png); bmp.Dispose(); }
}
'@ -ReferencedAssemblies System.Drawing
$h = [GHHit]::Find('GameHelper')
[GHHit]::ShowWindow($h, 9) | Out-Null
[GHHit]::SetWindowPos($h, [IntPtr](-1), 340, 122, 0, 0, 0x41) | Out-Null
Start-Sleep -Milliseconds 400
[GHHit]::ClickParent($h, 100, $NavY)
Start-Sleep -Milliseconds 500
'result: ' + 'result: ' + [GHHit]::ClickChild($h, $X, $Y)
Start-Sleep -Milliseconds 2500
[GHHit]::Save($h, $Out)
'saved ' + $Out