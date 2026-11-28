@echo off
setlocal
cd /d "%~dp0"
title Casualidad - Build

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 8 SDK est introuvable. Installe le SDK puis relance ce fichier.
  pause
  exit /b 1
)

echo [1/4] Restauration de l'icone...
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Restore-Icon.ps1" || goto ERROR

if exist publish rmdir /s /q publish
mkdir publish

echo [2/4] Compilation de Casualidad...
dotnet publish Casualidad.csproj -c Release -r win-x64 --self-contained true -o publish || goto ERROR

echo [3/4] Compilation de l'updater...
dotnet publish Updater\Casualidad.Updater.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish || goto ERROR

echo [4/4] Terminé.
echo Application : %~dp0publish\Casualidad.exe
start "" "%~dp0publish\Casualidad.exe"
exit /b 0

:ERROR
echo.
echo ERREUR : la compilation a échoué.
pause
exit /b 1