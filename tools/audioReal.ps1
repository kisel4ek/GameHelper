param([string]$Out = 'C:\Users\User\AppData\Local\Temp\audio4.png')
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public class GHMouse {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, int f);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, int flags);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT pt);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  public static IntPtr Find(string title) { IntPtr found = IntPtr.Zero; EnumWindows(delegate(IntPtr h, IntPtr p) { StringBuilder sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero); return found; }
  public static void ClickParent(IntPtr h, int x, int y) { IntPtr lp = (IntPtr)((y << 16) | x); SendMessage(h, 0x200, IntPtr.Zero, lp); SendMessage(h, 0x201, (IntPtr)1, lp); SendMessage(h, 0x202, IntPtr.Zero, lp); }
  public static string Info(int x, int y) { POINT pt; pt.X = x; pt.Y = y; IntPtr h = WindowFromPoint(pt); StringBuilder sb = new StringBuilder(128); GetClassName(h, sb, 128); RECT r; GetWindowRect(h, out r); return h + " " + sb + " " + r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top); }
  public static void RealClick(int x, int y) { SetForegroundWindow(Find("GameHelper")); SetCursorPos(x, y); System.Threading.Thread.Sleep(120); mouse_event(0x0002, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(0x0004, 0, 0, 0, IntPtr.Zero); }
  public static void Save(IntPtr h, string path) { RECT r; GetClientRect(h, out r); Bitmap bmp = new Bitmap(r.Right, r.Bottom); Graphics g = Graphics.FromImage(bmp); IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 0); g.ReleaseHdc(dc); g.Dispose(); bmp.Save(path, ImageFormat.Png); bmp.Dispose(); }
}
'@ -ReferencedAssemblies System.Drawing
$h = [GHMouse]::Find('GameHelper')
[GHMouse]::ShowWindow($h, 9) | Out-Null
[GHMouse]::SetWindowPos($h, [IntPtr](-1), 340, 122, 0, 0, 0x41) | Out-Null
Start-Sleep -Milliseconds 500
[GHMouse]::ClickParent($h, 100, 433)
Start-Sleep -Milliseconds 400
'at 640,648 after raise: ' + [GHMouse]::Info(640, 648)
[GHMouse]::RealClick(640, 648)
Start-Sleep -Milliseconds 2500
[GHMouse]::Save($h, $Out)
'saved'