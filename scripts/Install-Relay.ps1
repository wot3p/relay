<#
.SYNOPSIS
    Installs or uninstalls Relay Desktop Translator (per-user, no administrator elevation required).
#>
param(
    [switch]$Uninstall,
    [switch]$LaunchAfterInstall
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$appName = "Relay"
$appVersion = "1.0.0"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\Relay"
$startMenuDir = Join-Path ([Environment]::GetFolderPath("Programs")) "Relay"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "Relay.lnk"
$uninstallRegKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RelayTranslator"

function Stop-RelayIfRunning {
    Get-Process -Name "Relay" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

if ($Uninstall) {
    Write-Host "Uninstalling Relay..."
    Stop-RelayIfRunning

    # Remove Windows startup entry
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    if (Test-Path $runKey) {
        Remove-ItemProperty -Path $runKey -Name "RelayTranslator" -ErrorAction SilentlyContinue
    }

    if (Test-Path $startMenuDir) { Remove-Item -Recurse -Force $startMenuDir }
    if (Test-Path $desktopShortcut) { Remove-Item -Force $desktopShortcut }
    if (Test-Path $uninstallRegKey) { Remove-Item -Recurse -Force $uninstallRegKey }
    if (Test-Path $installDir) { Remove-Item -Recurse -Force $installDir }

    Write-Host "Relay has been uninstalled cleanly."
    exit 0
}

$payloadZip = Join-Path $PSScriptRoot "Relay-payload-win-x64.zip"
if (-not (Test-Path $payloadZip)) {
    throw "Installer payload not found: $payloadZip"
}

Write-Host "Installing Relay $appVersion to $installDir ..."
Stop-RelayIfRunning

if (Test-Path $installDir) { Remove-Item -Recurse -Force $installDir }
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

[System.IO.Compression.ZipFile]::ExtractToDirectory($payloadZip, $installDir)

# Remove portable marker in installed mode so user settings live in %LOCALAPPDATA%\Relay
$portableMarker = Join-Path $installDir "relay.portable"
if (Test-Path $portableMarker) { Remove-Item -Force $portableMarker }

# Copy uninstaller script into install folder
Copy-Item -Force $PSCommandPath (Join-Path $installDir "Uninstall-Relay.ps1")

$exePath = Join-Path $installDir "Relay.exe"
$iconPath = Join-Path $installDir "Assets\relay.ico"

# Create Start Menu and Desktop shortcuts
New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
$shell = New-Object -ComObject WScript.Shell

$smLink = $shell.CreateShortcut((Join-Path $startMenuDir "Relay.lnk"))
$smLink.TargetPath = $exePath
$smLink.WorkingDirectory = $installDir
$smLink.IconLocation = $iconPath
$smLink.Description = "Relay — Real-time Desktop Translator"
$smLink.Save()

$dtLink = $shell.CreateShortcut($desktopShortcut)
$dtLink.TargetPath = $exePath
$dtLink.WorkingDirectory = $installDir
$dtLink.IconLocation = $iconPath
$dtLink.Description = "Relay — Real-time Desktop Translator"
$dtLink.Save()

# Register in Windows Settings -> Installed Apps (Add/Remove Programs)
$sizeKb = [int][Math]::Ceiling(((Get-ChildItem -Recurse -File $installDir | Measure-Object -Property Length -Sum).Sum / 1KB))
New-Item -Path $uninstallRegKey -Force | Out-Null
Set-ItemProperty -Path $uninstallRegKey -Name "DisplayName" -Value "Relay — Real-time Desktop Translator"
Set-ItemProperty -Path $uninstallRegKey -Name "DisplayVersion" -Value $appVersion
Set-ItemProperty -Path $uninstallRegKey -Name "Publisher" -Value "Relay"
Set-ItemProperty -Path $uninstallRegKey -Name "InstallLocation" -Value $installDir
Set-ItemProperty -Path $uninstallRegKey -Name "DisplayIcon" -Value $iconPath
Set-ItemProperty -Path $uninstallRegKey -Name "EstimatedSize" -Value $sizeKb -Type DWord
Set-ItemProperty -Path $uninstallRegKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallRegKey -Name "NoRepair" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallRegKey -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$installDir\Uninstall-Relay.ps1`" -Uninstall"

Write-Host "Relay $appVersion installed successfully."
if ($LaunchAfterInstall) {
    Start-Process -FilePath $exePath -WorkingDirectory $installDir
}
