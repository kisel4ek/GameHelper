param([int]$Nav = -1, [string]$Out = 'C:\Users\User\AppData\Local\Temp\shot.png', [int]$WaitMs = 900)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class GHShot {
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  public static IntPtr FindTop(uint pid) {
    IntPtr found = IntPtr.Zero;
    EnumWindows(delegate(IntPtr h, IntPtr p) {
      uint id; GetWindowThreadProcessId(h, out id);
      if (id != pid) return true;
      StringBuilder t = new StringBuilder(64); GetWindowText(h, t, 64);
      if (t.ToString() == "GameHelper") { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
}
'@
$proc = Get-Process GameHelper -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $proc) { Start-Process 'C:\Users\User\Desktop\GameHelper.lnk'; Start-Sleep -Seconds 8; $proc = Get-Process GameHelper | Select-Object -First 1 }
$h = [GHShot]::FindTop([uint32]$proc.Id)
[void][GHShot]::ShowWindow($h, 9)
[void][GHShot]::SetWindowPos($h, [IntPtr](-1), 340, 122, 0, 0, 0x0041)
Start-Sleep -Milliseconds 500
if ($Nav -ge 0) {
  $y = 90 + $Nav * 46 + 21
  $lp = [IntPtr](($y -shl 16) -bor 100)
  [void][GHShot]::SendMessage($h, 0x0201, [IntPtr]1, $lp)
  [void][GHShot]::SendMessage($h, 0x0202, [IntPtr]0, $lp)
  Start-Sleep -Milliseconds $WaitMs
}
$bmp = New-Object System.Drawing.Bitmap 1240,788
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
[void][GHShot]::PrintWindow($h, $hdc, 0)
$g.ReleaseHdc($hdc)
$bmp.Save($Out)
$bmp.Dispose(); $g.Dispose()
Write-Output ('saved ' + $Out)