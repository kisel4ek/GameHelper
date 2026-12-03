param([string]$Version = '4.1.9', [string]$Notes = '', [string]$Exe = 'C:\Users\User\.deepai-code\scratch\2026-11-28-exe-157e31c4\GameHelper.exe')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$base = 'https://plain-lab-f75a.savvakiselev40.workers.dev/'
$token = '8f3c1d9a5e7b2c40d6a1f9e3b7c5d204ab6d17e5'
$hwid = '6734-E901-EC2C-FA7E'
$bytes = [System.IO.File]::ReadAllBytes($Exe)
$req = [System.Net.HttpWebRequest]::Create($base)
$req.Method = 'POST'
$req.ContentType = 'application/octet-stream'
$req.ContentLength = $bytes.Length
$req.Timeout = 120000
$req.Headers.Add('X-Admin-Token', $token)
$req.Headers.Add('X-Admin-Hwid', $hwid)
$req.Headers.Add('X-Version', $Version)
$req.Headers.Add('X-Notes', [System.Uri]::EscapeDataString($Notes))
$stream = $req.GetRequestStream()
$stream.Write($bytes, 0, $bytes.Length)
$stream.Close()
$resp = $req.GetResponse()
$reader = New-Object System.IO.StreamReader($resp.GetResponseStream())
$body = $reader.ReadToEnd()
$reader.Close(); $resp.Close()
'published: ' + $body
$vreq = [System.Net.WebRequest]::Create($base + 'version')
$vresp = $vreq.GetResponse()
$vr = New-Object System.IO.StreamReader($vresp.GetResponseStream())
'version: ' + $vr.ReadToEnd()
$vr.Close(); $vresp.Close()
'sha256: ' + (Get-FileHash $Exe -Algorithm SHA256).Hash