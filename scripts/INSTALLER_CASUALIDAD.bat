@echo off
setlocal EnableExtensions
title Installation de Casualidad

REM Le point final evite le probleme Robocopy avec un chemin source
REM qui se termine par une barre oblique inverse avant le guillemet.
set "SOURCE=%~dp0."
set "TARGET=%LOCALAPPDATA%\Casualidad"

if not exist "%SOURCE%\Casualidad.exe" (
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
robocopy "%SOURCE%" "%TARGET%" /E /R:2 /W:1 /XF "INSTALLER_CASUALIDAD.bat" /NFL /NDL /NJH /NJS /NP
set "ROBOCOPY_RESULT=%ERRORLEVEL%"

if %ROBOCOPY_RESULT% GEQ 8 (
  echo.
  echo ERREUR Robocopy : code %ROBOCOPY_RESULT%.
  echo Aucune autre action n'a ete effectuee.
  pause
  exit /b %ROBOCOPY_RESULT%
)

if not exist "%TARGET%\Casualidad.exe" (
  echo.
  echo ERREUR : Casualidad.exe n'a pas ete copie correctement.
  pause
  exit /b 1
)

echo.
echo Casualidad est maintenant installe dans :
echo %TARGET%
echo.

start "" "%TARGET%\Casualidad.exe"
exit /b 0