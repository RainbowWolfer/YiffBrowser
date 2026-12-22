@echo off
setlocal EnableExtensions
title Build Release Matrix (Win64 + ARM64) - YiffBrowser

for %%I in ("%~dp0..") do set "REPO_ROOT=%%~fI"
cd /d "%REPO_ROOT%"

set "NO_PAUSE=0"
set "APP_VERSION="

:ParseArgs
if "%~1"=="" goto :AfterArgs
if /I "%~1"=="--no-pause" (
    set "NO_PAUSE=1"
    shift
    goto :ParseArgs
)
if /I "%~1"=="--version" (
    set "APP_VERSION=%~2"
    shift
    shift
    goto :ParseArgs
)
shift
goto :ParseArgs
:AfterArgs

if defined APP_VERSION (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build Release Matrix.ps1" -Version "%APP_VERSION%"
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build Release Matrix.ps1"
)
set "EXIT_CODE=%errorlevel%"

echo.
if "%NO_PAUSE%"=="0" pause
endlocal & exit /b %EXIT_CODE%
