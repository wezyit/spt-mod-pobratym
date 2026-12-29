@echo off
chcp 65001 >nul
title Installa Pobratym
set "PROGRAMMA=%~dp0file\mod\pannello\PobratymPannello.exe"

if not exist "%PROGRAMMA%" (
  echo Prima estrai tutto lo zip in una cartella, poi avvia di nuovo questo file da li'.
  echo.
  pause
  exit /b 1
)

rem Il server SPT 5.0 usa gli stessi componenti di Microsoft: di solito ci sono gia'
dotnet --list-runtimes 2>nul | findstr /b /c:"Microsoft.AspNetCore.App 10." >nul
if errorlevel 1 (
  echo Mancano i componenti .NET 10 di Microsoft, che servono anche al server SPT 5.0. Li installo...
  winget install --id Microsoft.DotNet.Runtime.10 -e --accept-source-agreements --accept-package-agreements
  winget install --id Microsoft.DotNet.AspNetCore.10 -e --accept-source-agreements --accept-package-agreements
)

echo Apro l'installazione. Questa finestra si chiude da sola.
start "" "%PROGRAMMA%" --installa
