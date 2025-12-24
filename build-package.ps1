# ShareTracker Standalone Package Build Script
# This script builds a self-contained package for Windows x64

param(
    [string]$Configuration = "Release",
    [string]$OutputDir = "publish\ShareTracker-win-x64"
)

$ErrorActionPreference = "Stop"

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  ShareTracker Package Builder" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Clean previous build
$publishPath = Join-Path $PSScriptRoot $OutputDir
if (Test-Path $publishPath) {
    Write-Host "Cleaning previous build..." -ForegroundColor Yellow
    Remove-Item -Recurse -Force $publishPath
}

# Build and publish
Write-Host "Building and publishing ShareTracker..." -ForegroundColor Green
dotnet publish ShareTracker.UI/ShareTracker.UI.csproj `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:PublishReadyToRun=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishPath

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}

# Verify output
Write-Host ""
Write-Host "Package created successfully!" -ForegroundColor Green
Write-Host "Location: $publishPath" -ForegroundColor White
Write-Host ""
Write-Host "Contents:" -ForegroundColor Cyan
Get-ChildItem $publishPath -Recurse | ForEach-Object {
    $relativePath = $_.FullName.Replace($publishPath, "").TrimStart("\")
    if ($_.PSIsContainer) {
        Write-Host "  [DIR]  $relativePath" -ForegroundColor Yellow
    } else {
        $size = "{0:N2} MB" -f ($_.Length / 1MB)
        Write-Host "  [FILE] $relativePath ($size)" -ForegroundColor White
    }
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  Build Complete!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "To install, copy the '$OutputDir' folder to the desired location." -ForegroundColor White
Write-Host "Run 'ShareTracker.exe' to start the application." -ForegroundColor White
