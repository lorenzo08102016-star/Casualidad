@echo off
setlocal
title Installation de Casualidad

set "SOURCE=%~dp0"
set "TARGET=%LOCALAPPDATA%\Casualidad"

if not exist "%SOURCE%Casualidad.exe" (
  echo ERREUR : Casualidad.exe est introuvable.
  echo Extrais tout le contenu de Casualidad-win-x64.zip avant de lancer ce fichier.
  pause
  exit /b 1
)

echo.
echo Installation de Casualidad dans :
echo %TARGET%
echo.

echo Fermeture de Casualidad si elle est ouverte...
taskkill /IM Casualidad.exe /F >nul 2>nul
timeout /t 2 /nobreak >nul

if not exist "%TARGET%" mkdir "%TARGET%"

echo Copie des fichiers...
robocopy "%SOURCE%" "%TARGET%" /E /R:2 /W:1 /XF "INSTALLER_CASUALIDAD.bat"
if errorlevel 8 (
  echo.
  echo ERREUR pendant la copie des fichiers.
  pause
  exit /b 1
)

echo.
echo Casualidad est maintenant a jour.
echo.

start "" "%TARGET%\Casualidad.exe"
exit /b 0