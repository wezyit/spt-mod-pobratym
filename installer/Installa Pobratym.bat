@echo off
chcp 65001 >nul
title Installa Pobratym
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0file\installa.ps1"
echo.
pause
