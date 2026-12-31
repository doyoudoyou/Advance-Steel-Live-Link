#requires -Version 5.1
<#
  Advance Steel Live Link - HH Tools "Live Link Connect" button (current user, no admin).
  Usage: double-click install-launcher.cmd / uninstall-launcher.cmd, or
         powershell -ExecutionPolicy Bypass -File install-launcher.ps1 [-Uninstall]
#>
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $here 'AsLiveLink.Launcher.bundle'
$dst = Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\AsLiveLink.Launcher.bundle'
function Pause-End { Read-Host 'Press Enter' | Out-Null }
while (Get-Process -Name acad -ErrorAction SilentlyContinue) {
    Write-Host 'Advance Steel is running. Close every AS window, then press Enter (Q = cancel).' -ForegroundColor Yellow
    if ((Read-Host) -match '^[Qq]') { exit 1 }
}
if ($Uninstall) {
    if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Recurse -Force; Write-Host "Removed $dst" -ForegroundColor Green }
    else { Write-Host 'Not installed.' }
    Write-Host "The saved server path stays in $env:APPDATA\AsLiveLink\launcher.json (delete it to forget the path)."
    Pause-End; exit 0
}
if (-not (Test-Path -LiteralPath (Join-Path $src 'Contents\Windows\AsLiveLink.Launcher.dll'))) { Write-Host 'AsLiveLink.Launcher.bundle not found next to this script: extract the whole zip first.' -ForegroundColor Red; Pause-End; exit 1 }
if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null
Copy-Item -LiteralPath $src -Destination $dst -Recurse
Get-ChildItem -LiteralPath $dst -Recurse -File | Unblock-File
Write-Host "Installed to $dst" -ForegroundColor Green
Write-Host 'Start Advance Steel: HH Tools > Live Link > "Live Link Connect". The first press asks for AsLiveLink.Server.dll.'
Pause-End
