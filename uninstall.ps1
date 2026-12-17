# VelvetShot uninstaller for Windows
# Usage:
#   irm https://raw.githubusercontent.com/niimbu/clipshot/main/uninstall.ps1 | iex

$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\VelvetShot"
$shortcutPath = Join-Path ([Environment]::GetFolderPath("Programs")) "VelvetShot.lnk"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\VelvetShot"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"

Write-Host "Uninstalling VelvetShot..." -ForegroundColor Cyan

Get-Process -Name "VelvetShot" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

if (Test-Path $shortcutPath) {
    Remove-Item -LiteralPath $shortcutPath -Force -ErrorAction SilentlyContinue
}

if (Test-Path $runKey) {
    Remove-ItemProperty -LiteralPath $runKey -Name "VelvetShot" -ErrorAction SilentlyContinue
}

if (Test-Path $uninstallKey) {
    Remove-Item -LiteralPath $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue
}

if (Test-Path $installDir) {
    Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "VelvetShot was removed." -ForegroundColor Green
Write-Host "Settings were left in: $(Join-Path $env:APPDATA 'VelvetShot')"
