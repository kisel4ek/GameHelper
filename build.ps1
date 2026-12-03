$ErrorActionPreference = "Stop"
$publish = $true
if ($args -contains "-NoPublish") { $publish = $false }
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "C# compiler not found. Install .NET Framework 4.8." }

$source = Get-ChildItem (Join-Path $root "src\*.cs") | ForEach-Object { $_.FullName }
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "Visual Studio Installer/vswhere not found; C++ Build Tools are required for Windows Graphics Capture." }
$vs = & $vswhere -latest -products * -property installationPath
if (-not $vs) { throw "Visual Studio with C++ build tools was not found." }
$vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvarsall.bat"
if (-not (Test-Path $vcvars)) { throw "VC build environment not found: $vcvars" }
$native = Join-Path $root "src\WindowCaptureHost.cpp"
$nativeOut = Join-Path $root "WindowCaptureHost.exe"
$nativeBuild = Join-Path $env:TEMP "GameHelper-WindowCaptureHost-build.cmd"
$nativeLog = Join-Path $env:TEMP "GameHelper-WindowCaptureHost-build.log"
$cmd = "@echo off`r`ncall `"$vcvars`" x64 >nul`r`nif errorlevel 1 exit /b %errorlevel%`r`ncl /nologo /EHsc /std:c++17 /DUNICODE /D_UNICODE /O2 `"$native`" /link /SUBSYSTEM:WINDOWS /OUT:`"$nativeOut`"`r`nexit /b %errorlevel%`r`n"
[System.IO.File]::WriteAllText($nativeBuild, $cmd, [System.Text.Encoding]::ASCII)
& $env:ComSpec /d /c "`"$nativeBuild`" > `"$nativeLog`" 2>&1"
if ($LASTEXITCODE -ne 0) { Get-Content $nativeLog; throw "Native capture helper build failed with exit code $LASTEXITCODE" }
if (-not (Test-Path $nativeOut)) { throw "Native capture helper was not created." }
$out = Join-Path $root "GameHelper.exe"
$icon = Join-Path $root "assets\app.ico"
$manifest = Join-Path $root "app.manifest"
$refs = @(
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:System.Net.Http.dll",
    "/reference:System.Security.dll"
)
$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/langversion:5",
    "/codepage:65001",
    ("/out:" + $out),
    ("/win32icon:" + $icon),
    ("/win32manifest:" + $manifest)
) + $refs + $source

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
if (-not (Test-Path $out)) { throw "Executable was not created." }

$item = Get-Item $out
$nativeItem = Get-Item $nativeOut
Write-Host ""
Write-Host ("Built:  " + $item.FullName)
Write-Host ("Size:   " + [Math]::Round($item.Length / 1KB, 1) + " KB")
Write-Host ("Native: " + $nativeItem.FullName)
Write-Host ("Size:   " + [Math]::Round($nativeItem.Length / 1KB, 1) + " KB")

if ($publish) {
    # Публикация: установленная копия, ярлыки и инсталлятор.
    $deploy = Join-Path $root "deploy.ps1"
    if (Test-Path $deploy) { & $deploy }

    $iss = "C:\Users\User\Desktop\GameHelper-Installer\GameHelper.iss"
    $iscc = Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"
    if ((Test-Path $iscc) -and (Test-Path $iss)) {
        & $iscc $iss | Select-Object -Last 3
    }
}
