<#
.SYNOPSIS
    Builds self-contained Windows x64 Portable and Installer distributions for Relay.
#>
param(
    [string]$DotnetExe = "C:\Users\xxars\.gemini\antigravity\scratch\.dotnet-sdk\dotnet.exe",
    [string]$NugetCache = "C:\Users\xxars\.gemini\antigravity\scratch\.nuget",
    [string]$Version = "",
    [switch]$IncludeBundledRuEnModels
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repoRoot = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $repoRoot "src\Relay.App\Relay.App.csproj"
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$projXml = Get-Content $appProj
    $Version = ($projXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
    if ([string]::IsNullOrWhiteSpace($Version)) { $Version = "1.1.0" }
}
$distRoot = Join-Path $repoRoot "dist"
$portableDir = Join-Path $distRoot "Relay-$Version-win-x64-portable"
$zipPath = Join-Path $distRoot "Relay-$Version-win-x64-portable.zip"
$updateZipPath = Join-Path $distRoot "Relay-$Version-win-x64-update.zip"
$installerDir = Join-Path $distRoot "Relay-$Version-win-x64-installer"
$installerZipPath = Join-Path $distRoot "Relay-$Version-win-x64-installer.zip"

if (-not (Test-Path $DotnetExe)) {
    $DotnetExe = "dotnet"
}
if (Test-Path $NugetCache) {
    $env:NUGET_PACKAGES = $NugetCache
}

Write-Host "==> Publishing Relay (Release, win-x64, self-contained .NET 10)..."
if (Test-Path $portableDir) { Remove-Item -Recurse -Force $portableDir }
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null

& $DotnetExe publish $appProj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    --no-restore `
    -m:1 `
    --tl:off `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=false `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $portableDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# Mark portable mode
Set-Content -Path (Join-Path $portableDir "relay.portable") -Value "Portable mode enabled. Settings are stored under .\data\settings.json." -Encoding UTF8

# Create lightweight incremental app-only Update ZIP (before copying large ONNX weights!)
Write-Host "==> Creating lightweight app-only Update ZIP (for fast in-app auto-updates)..."
if (Test-Path $updateZipPath) { Remove-Item -Force $updateZipPath }
[System.IO.Compression.ZipFile]::CreateFromDirectory($portableDir, $updateZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# Optionally bundle offline RU <-> EN and RU <-> UK quantized MarianMT ONNX models for instant zero-config offline translation
$modelsCache = Join-Path $repoRoot "models-cache"
if ($IncludeBundledRuEnModels -and (Test-Path $modelsCache)) {
    Write-Host "==> Bundling offline quantized RU <-> EN and RU <-> UK ONNX models..."
    $targetModels = Join-Path $portableDir "models"
    New-Item -ItemType Directory -Force -Path $targetModels | Out-Null
    foreach ($pair in @("ru-en", "en-ru", "ru-uk", "uk-ru")) {
        $src = Join-Path $modelsCache $pair
        if (Test-Path $src) {
            Copy-Item -Recurse -Force $src (Join-Path $targetModels $pair)
        }
    }
}

# Create Portable ZIP archive using .NET ZipFile (fast and headless-safe)
Write-Host "==> Creating portable ZIP archive..."
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
[System.IO.Compression.ZipFile]::CreateFromDirectory($portableDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# Create User-Scope Windows Installer bundle (no UAC needed, registers in Installed Apps + Start Menu)
Write-Host "==> Building Windows x64 Installer bundle..."
if (Test-Path $installerDir) { Remove-Item -Recurse -Force $installerDir }
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null
Copy-Item -Force (Join-Path $PSScriptRoot "Install-Relay.ps1") (Join-Path $installerDir "Install-Relay.ps1")
Copy-Item -Force (Join-Path $PSScriptRoot "Install-Relay.cmd") (Join-Path $installerDir "Install-Relay.cmd")
Copy-Item -Force $zipPath (Join-Path $installerDir "Relay-payload-win-x64.zip")

if (Test-Path $installerZipPath) { Remove-Item -Force $installerZipPath }
[System.IO.Compression.ZipFile]::CreateFromDirectory($installerDir, $installerZipPath, [System.IO.Compression.CompressionLevel]::NoCompression, $false)

$zipSizeMb = [Math]::Round((Get-Item $zipPath).Length / 1MB, 1)
$updSizeMb = [Math]::Round((Get-Item $updateZipPath).Length / 1MB, 1)
$instSizeMb = [Math]::Round((Get-Item $installerZipPath).Length / 1MB, 1)
Write-Host "==> Release v$Version complete!"
Write-Host "    Portable folder : $portableDir"
Write-Host "    Portable ZIP    : $zipPath ($zipSizeMb MB)"
Write-Host "    Update-only ZIP : $updateZipPath ($updSizeMb MB)"
Write-Host "    Installer ZIP   : $installerZipPath ($instSizeMb MB)"
