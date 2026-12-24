@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul

title Audion Dev Manager - Cleanup

set "BASE_DIR=%~dp0"
if "%BASE_DIR:~-1%"=="\" set "BASE_DIR=%BASE_DIR:~0,-1%"
set "AUTO_YES=0"
set "NO_PAUSE=0"
for %%A in (%*) do (
  if /I "%%~A"=="/Y" set "AUTO_YES=1"
  if /I "%%~A"=="/YES" set "AUTO_YES=1"
  if /I "%%~A"=="--yes" set "AUTO_YES=1"
  if /I "%%~A"=="/NOPAUSE" set "NO_PAUSE=1"
  if /I "%%~A"=="--no-pause" set "NO_PAUSE=1"
)
if defined AUDION_UNATTENDED set "AUTO_YES=1"
if defined AUDION_NO_PAUSE set "NO_PAUSE=1"

cd /d "%BASE_DIR%" || exit /b 1

rem The markers make sure this never runs against a wrong folder.
if not exist "%BASE_DIR%\Source\AudionSystemManager.csproj" goto NOT_PROJECT
if not exist "%BASE_DIR%\Engine\Launcher\Start.cs" goto NOT_PROJECT

echo ======================================================================
echo   AUDION DEV MANAGER - PROJECT CLEANUP
echo ======================================================================
echo Root:
echo   %BASE_DIR%
echo.
echo It brings the folder to the state of a release: what the program is stays, everything of the author goes.
echo It installs nothing, builds nothing and does not touch the system: what was installed for the machine stays installed.
echo.
echo The built program stays: Start.exe, App, the source, Engine, Assets, Presets, Docs and licenses.
echo Removes the choices of the author and what the buttons made here:
echo   - config\settings.json (no language chosen: the program takes the language of the system; the dark theme, the system modes)
echo   - config\presets.json (which settings files of this machine the program put the author's settings into)
echo   - Download (the installers and archives downloaded here)
echo   - Portable (the portable builds unpacked here, with their settings and extensions)
echo   - ._runtime (logs, the logs of the installers, the cache of versions, build stages)
echo   - Source\bin, Source\obj, Engine\Tests\bin, Engine\Tests\obj, tmp
echo   - config\*.bak, *.tmp (safety copies of settings)
echo.
if "%AUTO_YES%"=="1" goto CLEAN
set "ANSWER="
set /p "ANSWER=Type Y to clean: "
if /I not "%ANSWER%"=="Y" (
  echo Cleanup cancelled.
  goto DONE
)

:CLEAN
for %%D in ("Download" "Portable" "._runtime" "Source\bin" "Source\obj" "Engine\Tests\bin" "Engine\Tests\obj" "tmp") do (
  if exist "%BASE_DIR%\%%~D" (
    call :LINKED "%BASE_DIR%\%%~D"
    if errorlevel 1 (
      echo [SKIP] a link on the way, not touched: %%~D
    ) else (
      rd /s /q "%BASE_DIR%\%%~D"
      if exist "%BASE_DIR%\%%~D" (echo [WARN] still present: %%~D) else (echo [OK] removed: %%~D)
    )
  )
)
rem The author's choices: the program starts with its defaults (the language of the system, the dark theme) when the file is not there.
call :DELMASK "%BASE_DIR%\config" "settings.json"
call :DELMASK "%BASE_DIR%\config" "presets.json"
call :DELMASK "%BASE_DIR%\config" "*.bak"
call :DELMASK "%BASE_DIR%\config" "*.tmp"
echo.
echo [DONE] Cleanup finished.
goto DONE

:NOT_PROJECT
echo [ERROR] This is not the Audion Dev Manager project folder: nothing was removed.
echo Root: %BASE_DIR%
if "%NO_PAUSE%"=="1" exit /b 1
pause
exit /b 1

:DONE
if "%NO_PAUSE%"=="1" exit /b 0
pause
exit /b 0

:LINKED
rem Errorlevel 1 when the path, or any folder above it up to the project folder, is a link (a junction or a symbolic link): a delete
rem would follow the link out of the project. Errorlevel 0 - a plain path, or one that is not there.
setlocal EnableDelayedExpansion
set "WALK=%~1"
:LINKED_UP
if /I "!WALK!"=="%BASE_DIR%" (endlocal & exit /b 0)
if "!WALK!"=="" (endlocal & exit /b 1)
for %%I in ("!WALK!") do (set "PARENT=%%~dpI" & set "LEAF=%%~nxI")
if "!PARENT:~-1!"=="\" set "PARENT=!PARENT:~0,-1!"
if /I "!PARENT!"=="!WALK!" (endlocal & exit /b 1)
if exist "!WALK!" (
  dir /AL /B "!PARENT!" 2>nul | findstr /I /X /C:"!LEAF!" >nul
  if not errorlevel 1 (endlocal & exit /b 1)
)
set "WALK=!PARENT!"
goto LINKED_UP

:DELMASK
rem Deletes the files of a mask in a folder (%1 is the folder, %2 the mask), unless a link is on the way (see :LINKED).
call :LINKED "%~1"
if errorlevel 1 (
  echo [SKIP] a link on the way, not touched: %~1
  exit /b 0
)
for %%F in ("%~1\%~2") do (
  if exist "%%~F" (
    del /f /q "%%~F"
    if exist "%%~F" (echo [WARN] still present: %%~nxF) else (echo [OK] removed: %%~nxF)
  )
)
exit /b 0
