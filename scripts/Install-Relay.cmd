@echo off
title Relay Desktop Translator - Setup
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Relay.ps1" -LaunchAfterInstall
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo Installation failed with error code %ERRORLEVEL%.
    pause
)
