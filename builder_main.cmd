@echo off
chcp 65001 >nul
setlocal EnableExtensions EnableDelayedExpansion

title Audion Dev Manager - Builder

set "BASE_DIR=%~dp0"
if "%BASE_DIR:~-1%"=="\" set "BASE_DIR=%BASE_DIR:~0,-1%"
cd /d "%BASE_DIR%" || exit /b 1

rem Steps follow the Audion Build Orchestrator contract: dispatch lines
rem `if /I "%RAW%"=="..." goto LABEL`, and every step block ends with
rem `goto MAIN`. The orchestrator cuts the block under a label into a batch
rem file of its own where only BASE_DIR is set, so each block is
rem self-contained and leaves the step's exit code as the last errorlevel.

set "DIRECT=0"
if not "%~1"=="" (
  set "RAW=%~1"
  set "DIRECT=1"
  goto DISPATCH
)

:MAIN
cls
echo ======================================================================
echo   AUDION DEV MANAGER - BUILDER
echo ======================================================================
echo Root: %BASE_DIR%
echo.
echo [01] BUILD APP        ^| build_app       ^| checks, then publish into App\ (self-contained win-x64)
echo [02] START LAUNCHER   ^| build_launcher  ^| compile Start.exe with the program icon
echo [03] CHECKS           ^| run_tests       ^| the core on throwaway folders; nothing touches the machine
echo [05] ICONS            ^| build_icons     ^| rebuild Source\Icons.cs from Lucide, Simple Icons and Devicons
echo.
echo [70] CLEAN CACHE      ^| clean_cache     ^| remove bin and obj of Source and Tests, stages, scratch
echo [71] VERIFY           ^| verify          ^| check App, Start.exe, Docs, Presets, translations and the version
echo.
echo [95] OPEN App         ^| open_app        ^| explorer App
echo [00] EXIT             ^| exit            ^| close builder
echo.
set "RAW="
set /p RAW="Select step number or id: "

:DISPATCH
call :TRIM RAW
if not defined RAW goto MAIN
if /I "%RAW%"=="01" goto BUILD_APP
if /I "%RAW%"=="1" goto BUILD_APP
if /I "%RAW%"=="01:build_app" goto BUILD_APP
if /I "%RAW%"=="build_app" goto BUILD_APP
if /I "%RAW%"=="02" goto BUILD_LAUNCHER
if /I "%RAW%"=="2" goto BUILD_LAUNCHER
if /I "%RAW%"=="02:build_launcher" goto BUILD_LAUNCHER
if /I "%RAW%"=="build_launcher" goto BUILD_LAUNCHER
if /I "%RAW%"=="03" goto RUN_TESTS
if /I "%RAW%"=="3" goto RUN_TESTS
if /I "%RAW%"=="03:run_tests" goto RUN_TESTS
if /I "%RAW%"=="run_tests" goto RUN_TESTS
if /I "%RAW%"=="05" goto BUILD_ICONS
if /I "%RAW%"=="5" goto BUILD_ICONS
if /I "%RAW%"=="05:build_icons" goto BUILD_ICONS
if /I "%RAW%"=="build_icons" goto BUILD_ICONS
if /I "%RAW%"=="70" goto CLEAN_CACHE
if /I "%RAW%"=="70:clean_cache" goto CLEAN_CACHE
if /I "%RAW%"=="clean_cache" goto CLEAN_CACHE
if /I "%RAW%"=="71" goto VERIFY
if /I "%RAW%"=="71:verify" goto VERIFY
if /I "%RAW%"=="verify" goto VERIFY
if /I "%RAW%"=="95" goto OPEN_APP
if /I "%RAW%"=="95:open_app" goto OPEN_APP
if /I "%RAW%"=="open_app" goto OPEN_APP
if /I "%RAW%"=="00" exit /b 0
if /I "%RAW%"=="0" exit /b 0
if /I "%RAW%"=="exit" exit /b 0
echo [ERROR] Unknown step: %RAW%
if "%DIRECT%"=="1" exit /b 2
goto MAIN

:BUILD_APP
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%BASE_DIR%\Engine\Build-App.ps1" -Root "%BASE_DIR%"
if not "!errorlevel!"=="0" echo [ERROR] Step finished with code !errorlevel!.
if "%DIRECT%"=="1" exit /b !errorlevel!
if not defined AUDION_NO_PAUSE pause
goto MAIN

:BUILD_LAUNCHER
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%BASE_DIR%\Engine\Build-Launcher.ps1" -Root "%BASE_DIR%"
if not "!errorlevel!"=="0" echo [ERROR] Step finished with code !errorlevel!.
if "%DIRECT%"=="1" exit /b !errorlevel!
if not defined AUDION_NO_PAUSE pause
goto MAIN

:RUN_TESTS
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%BASE_DIR%\Engine\Run-Tests.ps1" -Root "%BASE_DIR%"
if not "!errorlevel!"=="0" echo [ERROR] Step finished with code !errorlevel!.
if "%DIRECT%"=="1" exit /b !errorlevel!
if not defined AUDION_NO_PAUSE pause
goto MAIN

:BUILD_ICONS
where py >nul 2>nul
if errorlevel 1 (
  echo [ERROR] Python launcher py.exe not found.
) else (
  py -3.12 "%BASE_DIR%\Source\Tools\build_icons.py"
)
if not "!errorlevel!"=="0" echo [ERROR] Step finished with code !errorlevel!.
if "%DIRECT%"=="1" exit /b !errorlevel!
if not defined AUDION_NO_PAUSE pause
goto MAIN

:CLEAN_CACHE
for %%D in ("Source\bin" "Source\obj" "Engine\Tests\bin" "Engine\Tests\obj" "._runtime\app_stage" "._runtime\app_old" "._runtime\tests" "tmp") do (
  if exist "%BASE_DIR%\%%~D" rd /s /q "%BASE_DIR%\%%~D" >nul 2>nul
)
echo [OK] Build cache cleaned. App\ is the program and stays; Download\ and Portable\ are the owner's and stay.
cmd /c exit /b 0
if "%DIRECT%"=="1" exit /b 0
if not defined AUDION_NO_PAUSE pause
goto MAIN

:VERIFY
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%BASE_DIR%\Engine\Verify.ps1" -Root "%BASE_DIR%"
if not "!errorlevel!"=="0" echo [ERROR] Step finished with code !errorlevel!.
if "%DIRECT%"=="1" exit /b !errorlevel!
if not defined AUDION_NO_PAUSE pause
goto MAIN

:OPEN_APP
start "" explorer "%BASE_DIR%\App"
cmd /c exit /b 0
if "%DIRECT%"=="1" exit /b 0
goto MAIN

:TRIM
for /f "tokens=* delims= " %%z in ("!%~1!") do set "%~1=%%z"
:TRIM_R
if "!%~1:~-1!"==" " set "%~1=!%~1:~0,-1!" & goto TRIM_R
goto :eof
