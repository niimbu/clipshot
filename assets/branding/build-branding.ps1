$ErrorActionPreference = "Stop"

$brandingDir = Split-Path -Parent $MyInvocation.MyCommand.Path
# Prefer the app mark (square) over the wide wordmark for Windows icons.
$svg = Join-Path $brandingDir "velvetshot-app.svg"
if (-not (Test-Path $svg)) {
    $svg = Join-Path $brandingDir "velvetshot-icon.svg"
}
if (-not (Test-Path $svg)) {
    $svg = Join-Path $brandingDir "VelvetShot_Logo.svg"
}
$png = Join-Path $brandingDir "velvetshot-icon.png"
$ico = Join-Path $brandingDir "velvetshot.ico"

if (-not (Test-Path $svg)) {
    throw "The VelvetShot source logo was not found. Place VelvetShot_Logo.svg in assets/branding/."
}

if (-not (Get-Command magick.exe -ErrorAction SilentlyContinue)) {
    throw "ImageMagick is required to export the VelvetShot logo. Install ImageMagick and run this script again."
}

# Render the SVG at high density so the brand mark stays sharp in icons and the app chrome.
& magick.exe -background none -density 1200 $svg -resize 1024x1024 -strip -define png:compression-level=9 $png
if ($LASTEXITCODE -ne 0) { throw "Failed to export velvetshot-icon.png." }

& magick.exe -background none -density 1200 $svg -define icon:auto-resize=256,128,64,48,32,16 $ico
if ($LASTEXITCODE -ne 0) { throw "Failed to export velvetshot.ico." }

Write-Host "Generated VelvetShot branding assets from $(Split-Path -Leaf $svg):"
Write-Host "  $png"
Write-Host "  $ico"
