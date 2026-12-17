# VelvetShot installer for Windows
# Usage:
#   irm https://raw.githubusercontent.com/niimbu/clipshot/main/install.ps1 | iex

$ErrorActionPreference = "Stop"
$repo = "niimbu/clipshot"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\VelvetShot"
$shortcutPath = Join-Path ([Environment]::GetFolderPath("Programs")) "VelvetShot.lnk"
$apiUrl = "https://api.github.com/repos/$repo/releases/latest"
$exePath = Join-Path $installDir "VelvetShot.exe"
$uninstallScript = Join-Path $installDir "uninstall.ps1"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\VelvetShot"

function Stop-VelvetShotProcesses {
    # Also stop legacy ClipShot.exe so upgrades from the old name succeed.
    $running = @(Get-Process -Name "VelvetShot","ClipShot" -ErrorAction SilentlyContinue)
    if ($running.Count -eq 0) { return }

    # Closing the window only hides VelvetShot to the tray, so force-stop the process.
    Write-Host "VelvetShot is running — stopping it so the install can update the file..." -ForegroundColor Yellow
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500

    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-Process -Name "VelvetShot","ClipShot" -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Milliseconds 250
    }

    throw "VelvetShot is still running and locking $exePath. Open Task Manager, end VelvetShot, then run the installer again."
}

Write-Host "Finding the latest VelvetShot release..." -ForegroundColor Cyan
try {
    $release = Invoke-RestMethod -Uri $apiUrl -Headers @{ "User-Agent" = "VelvetShot-Installer" }
} catch {
    throw "Couldn't retrieve the latest VelvetShot release. Please try again later. Details: $($_.Exception.Message)"
}

$asset = $release.assets | Where-Object { $_.name -eq "VelvetShot.exe" } | Select-Object -First 1
if (-not $asset) {
    throw "The latest release does not contain VelvetShot.exe yet. Please check https://github.com/$repo/releases"
}

$version = ($release.tag_name -replace '^v', '')

# Migrate legacy ClipShot install folder / shortcut when present.
$legacyDir = Join-Path $env:LOCALAPPDATA "Programs\ClipShot"
$legacyShortcut = Join-Path ([Environment]::GetFolderPath("Programs")) "ClipShot.lnk"
$legacyUninstall = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ClipShot"
$legacyRun = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Stop-VelvetShotProcesses

if (Test-Path $legacyShortcut) { Remove-Item -LiteralPath $legacyShortcut -Force -ErrorAction SilentlyContinue }
if (Test-Path $legacyRun) { Remove-ItemProperty -LiteralPath $legacyRun -Name "ClipShot" -ErrorAction SilentlyContinue }
if (Test-Path $legacyUninstall) { Remove-Item -LiteralPath $legacyUninstall -Recurse -Force -ErrorAction SilentlyContinue }
if ((Test-Path $legacyDir) -and ($legacyDir -ne $installDir)) {
    Remove-Item -LiteralPath $legacyDir -Recurse -Force -ErrorAction SilentlyContinue
}

$tempPath = Join-Path $installDir ("VelvetShot.download." + [Guid]::NewGuid().ToString("N") + ".exe")
try {
    Write-Host "Downloading VelvetShot $($release.tag_name)..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $tempPath

    if (-not (Test-Path $tempPath)) {
        throw "The download did not produce VelvetShot.exe."
    }

    # Clear Mark-of-the-Web so Windows doesn't treat the file as an untrusted browser download.
    try {
        Unblock-File -LiteralPath $tempPath -ErrorAction Stop
    } catch {
        Write-Host "Note: couldn't clear the download mark on VelvetShot.exe (continuing)." -ForegroundColor DarkYellow
    }

    Move-Item -LiteralPath $tempPath -Destination $exePath -Force
}
finally {
    if (Test-Path $tempPath) {
        Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue
    }
}

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = "Capture and share screenshots with VelvetShot"
$shortcut.Save()

@'
# VelvetShot uninstaller
$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\VelvetShot"
$shortcutPath = Join-Path ([Environment]::GetFolderPath("Programs")) "VelvetShot.lnk"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\VelvetShot"
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Get-Process -Name "VelvetShot" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400
if (Test-Path $shortcutPath) { Remove-Item -LiteralPath $shortcutPath -Force -ErrorAction SilentlyContinue }
if (Test-Path $runKey) { Remove-ItemProperty -LiteralPath $runKey -Name "VelvetShot" -ErrorAction SilentlyContinue }
if (Test-Path $uninstallKey) { Remove-Item -LiteralPath $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue }
if (Test-Path $installDir) { Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction SilentlyContinue }
'@ | Set-Content -LiteralPath $uninstallScript -Encoding UTF8

New-Item -Path $uninstallKey -Force | Out-Null
Set-ItemProperty -LiteralPath $uninstallKey -Name "DisplayName" -Value "VelvetShot"
Set-ItemProperty -LiteralPath $uninstallKey -Name "DisplayVersion" -Value $version
Set-ItemProperty -LiteralPath $uninstallKey -Name "Publisher" -Value "niimbu"
Set-ItemProperty -LiteralPath $uninstallKey -Name "InstallLocation" -Value $installDir
Set-ItemProperty -LiteralPath $uninstallKey -Name "DisplayIcon" -Value $exePath
Set-ItemProperty -LiteralPath $uninstallKey -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`""
Set-ItemProperty -LiteralPath $uninstallKey -Name "QuietUninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`""
Set-ItemProperty -LiteralPath $uninstallKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -LiteralPath $uninstallKey -Name "NoRepair" -Value 1 -Type DWord

Write-Host ""
Write-Host "VelvetShot $($release.tag_name) was installed successfully." -ForegroundColor Green
Write-Host "Installed to: $exePath"
Write-Host "It also appears under Settings → Apps as VelvetShot."
Write-Host ""
Write-Host "Starting VelvetShot..." -ForegroundColor Cyan
Start-Process -FilePath $exePath
Write-Host ""
Write-Host "If Windows shows 'Windows protected your PC':" -ForegroundColor Yellow
Write-Host "  1. Click More info"
Write-Host "  2. Click Run anyway"
Write-Host "This is normal for a new open-source app until code signing builds reputation."
