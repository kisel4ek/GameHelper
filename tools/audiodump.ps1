Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class GHDump {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  public static IntPtr Find(string title) { IntPtr found = IntPtr.Zero; EnumWindows(delegate(IntPtr h, IntPtr p) { StringBuilder sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero); return found; }
  public static string Dump(IntPtr parent) { StringBuilder sb = new StringBuilder(); EnumChildWindows(parent, delegate(IntPtr h, IntPtr p) { RECT r; GetWindowRect(h, out r); StringBuilder cls = new StringBuilder(64); GetClassName(h, cls, 64); if (IsWindowVisible(h) && r.Right > r.Left) sb.AppendLine(h + " " + cls + " " + (r.Left - 340) + "," + (r.Top - 122) + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top)); return true; }, IntPtr.Zero); return sb.ToString(); }
}
'@
$h = [GHDump]::Find('GameHelper')
[GHDump]::Dump($h)