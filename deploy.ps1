$ErrorActionPreference = "Stop"

# Publish build: installed copy, desktop and start menu shortcuts, installer.
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root "GameHelper.exe"
if (-not (Test-Path $exe)) { throw "Build first: GameHelper.exe not found." }
$icon = Join-Path $root "assets\app.ico"
$native = Join-Path $root "WindowCaptureHost.exe"
if (-not (Test-Path $native)) { throw "Build first: WindowCaptureHost.exe not found." }

$installDir = Join-Path $env:LOCALAPPDATA "Programs\GameHelper"
$desktop = [Environment]::GetFolderPath("Desktop")
$startMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$targetExe = Join-Path $installDir "GameHelper.exe"

Get-Process GameHelper -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item $exe $targetExe -Force
Copy-Item $native (Join-Path $installDir "WindowCaptureHost.exe") -Force
if (Test-Path $icon) { Copy-Item $icon (Join-Path $installDir "GameHelper.ico") -Force }
# On the desktop only a shortcut stays; remove the old raw exe copy to avoid duplicates.
$desktopExe = Join-Path $desktop "GameHelper.exe"
if (Test-Path $desktopExe) { Remove-Item $desktopExe -Force }

# Payload for the installer (kept next to GameHelper.iss).
$issDir = "C:\Users\User\Desktop\GameHelper-Installer"
if (Test-Path $issDir) {
    $payload = Join-Path $issDir "payload"
    New-Item -ItemType Directory -Force -Path $payload | Out-Null
    Copy-Item $exe (Join-Path $payload "GameHelper.exe") -Force
    Copy-Item $native (Join-Path $payload "WindowCaptureHost.exe") -Force
    if (Test-Path $icon) { Copy-Item $icon (Join-Path $payload "GameHelper.ico") -Force }
}

$shell = New-Object -ComObject WScript.Shell
function Update-Shortcut([string]$path) {
    $dir = Split-Path -Parent $path
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $lnk = $shell.CreateShortcut($path)
    $lnk.TargetPath = $targetExe
    $lnk.WorkingDirectory = $installDir
    $lnk.IconLocation = ($targetExe + ",0")
    $lnk.Description = "GameHelper - game overlay helper"
    $lnk.WindowStyle = 1
    $lnk.Save()
    # Touch so Explorer re-reads the icon.
    (Get-Item $path).LastWriteTime = Get-Date
}
Update-Shortcut (Join-Path $desktop "GameHelper.lnk")
Update-Shortcut (Join-Path $startMenu "GameHelper.lnk")

Write-Host ("Installed: " + $targetExe)
Write-Host ("Shortcut:  " + (Join-Path $desktop "GameHelper.lnk"))
