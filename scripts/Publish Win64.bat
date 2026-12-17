@echo off
setlocal EnableExtensions
title Publish Win64 - YiffBrowser

:: Resolve repository root from script directory (avoids cmd.exe relative %~dp0 quirk)
for %%I in ("%~dp0..") do set "REPO_ROOT=%%~fI"
cd /d "%REPO_ROOT%"
if errorlevel 1 (
    echo [ERROR] Failed to change directory to: %REPO_ROOT%
    goto :Fail
)

set "RID=win-x64"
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

set "PROJ=%REPO_ROOT%\Source\YiffBrowser\YiffBrowser.csproj"
set "OUT_DIR=%REPO_ROOT%\bin\Publish\%RID%"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] dotnet SDK not found. Install the .NET 10 SDK first.
    goto :Fail
)

call :CleanDir "%OUT_DIR%" "publish output"
if errorlevel 1 goto :Fail

echo.
echo [INFO] Publishing YiffBrowser (%RID%, self-contained)...
echo [INFO] Project: %PROJ%
echo [INFO] Output:  %OUT_DIR%
if defined APP_VERSION echo [INFO] Version: %APP_VERSION%
echo.

set "VERSION_ARG="
if defined APP_VERSION set "VERSION_ARG=-p:Version=%APP_VERSION%"

dotnet publish "%PROJ%" ^
    -c Release ^
    -r %RID% ^
    --self-contained true ^
    --output "%OUT_DIR%" ^
    -p:PublishSingleFile=false ^
    -p:DebugType=None ^
    -p:IncludeSymbols=false ^
    %VERSION_ARG%
if errorlevel 1 (
    echo.
    echo [ERROR] Publish failed. Check the errors above.
    goto :Fail
)

echo.
echo ==========================================
echo [SUCCESS] Publish finished.
echo [SUCCESS] Folder: %OUT_DIR%
echo [SUCCESS] Exe:    %OUT_DIR%\YiffBrowser.exe
echo ==========================================
goto :End

:CleanDir
set "CLEAN_PATH=%~1"
set "CLEAN_NAME=%~2"
echo [INFO] Cleaning %CLEAN_NAME% folder: %CLEAN_PATH%
if not exist "%CLEAN_PATH%\" (
    echo [INFO] %CLEAN_NAME% folder does not exist. Skip delete.
    exit /b 0
)
rmdir /s /q "%CLEAN_PATH%"
if exist "%CLEAN_PATH%\" (
    echo.
    echo [ERROR] Failed to delete %CLEAN_NAME% folder. It may be locked by Explorer, antivirus, or another process:
    echo         %CLEAN_PATH%
    echo         Close the lock and retry.
    exit /b 1
)
echo [INFO] %CLEAN_NAME% folder deleted.
exit /b 0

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
