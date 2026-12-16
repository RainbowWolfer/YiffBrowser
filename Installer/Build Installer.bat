@echo off
setlocal EnableExtensions
title Build Installer - YiffBrowser

:: Capture script directory before changing CWD (avoids cmd.exe relative %~dp0 quirk)
set "SCRIPT_DIR=%~dp0"
cd /d "%SCRIPT_DIR%"
if errorlevel 1 (
    echo [ERROR] Failed to change directory to: %SCRIPT_DIR%
    goto :Fail
)

set "NO_PAUSE=0"
for %%A in (%*) do (
    if /I "%%~A"=="--no-pause" (
        set "NO_PAUSE=1"
    )
)

set "ISS_FILE=%SCRIPT_DIR%YiffBrowser.iss"
set "PUBLISH_EXE=%SCRIPT_DIR%..\bin\Publish\win-x64\YiffBrowser.exe"

if not exist "%PUBLISH_EXE%" (
    echo [ERROR] Publish output not found:
    echo         %PUBLISH_EXE%
    echo         Run "scripts\Publish Win64.bat" first before building the installer.
    goto :Fail
)

set "ISCC_EXE="
for /f "delims=" %%I in ('where iscc 2^>nul') do (
    if not defined ISCC_EXE set "ISCC_EXE=%%I"
)
if not defined ISCC_EXE if exist "%ProgramFiles%\Inno Setup 7\ISCC.exe" set "ISCC_EXE=%ProgramFiles%\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe" set "ISCC_EXE=%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "%LocalAppData%\Programs\Inno Setup 7\ISCC.exe" set "ISCC_EXE=%LocalAppData%\Programs\Inno Setup 7\ISCC.exe"
if not defined ISCC_EXE if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC_EXE=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC_EXE=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC_EXE if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC_EXE=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"

if not defined ISCC_EXE (
    echo [ERROR] Inno Setup compiler ^(iscc.exe^) not found.
    echo         Install Inno Setup or add it to PATH, then retry.
    goto :Fail
)

echo [INFO] Compiling installer: %ISS_FILE%
echo [INFO] Compiler: %ISCC_EXE%
echo.

"%ISCC_EXE%" "%ISS_FILE%"
if errorlevel 1 (
    echo.
    echo [ERROR] Installer compilation failed.
    goto :Fail
)

echo.
echo ==========================================
echo [SUCCESS] Installer build finished.
echo ==========================================
goto :End

:Fail
echo.
echo [FAILED] Script stopped with errors.
if "%NO_PAUSE%"=="0" pause
endlocal
exit /b 1

:End
echo.
if "%NO_PAUSE%"=="0" pause
endlocal
exit /b 0
