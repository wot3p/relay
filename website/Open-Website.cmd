@echo off
title Relay Download Website (http://127.0.0.1:4173)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Serve-Website.ps1" -OpenBrowser
