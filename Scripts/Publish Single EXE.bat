@echo off
setlocal EnableExtensions
for %%I in ("%~dp0..") do set "REPO_ROOT=%%~fI"
cd /d "%REPO_ROOT%"

rem Self-contained single-file publish for Windows (win-x64 / win-arm64).
rem FFmpeg native DLLs stay in bin\Publish\<RID>\FFmpeg\ because Flyleaf loads them from disk.
rem Note: Bundled FFmpeg DLLs in Source\YiffBrowser.Redist\FFmpeg support win-x64 and win-arm64.
rem
rem Usage:
rem   Scripts\Publish Single EXE.bat
rem   Scripts\Publish Single EXE.bat win-x64
rem   Scripts\Publish Single EXE.bat win-x64 --no-pause

set "RID=win-x64"
set "NO_PAUSE=0"
set "APP_VERSION="

:parse_args
if "%~1"=="" goto :after_args
if /I "%~1"=="--no-pause" (
  set "NO_PAUSE=1"
  shift
  goto :parse_args
)
if /I "%~1"=="--version" (
  set "APP_VERSION=%~2"
  shift
  shift
  goto :parse_args
)
set "RID=%~1"
shift
goto :parse_args
:after_args

if /I not "%RID%"=="win-x64" if /I not "%RID%"=="win-arm64" (
  echo [warn] Bundled FFmpeg native DLLs in YiffBrowser.Redist\FFmpeg cover win-x64 and win-arm64 only.
  echo [warn] Video playback on %RID% requires matching native FFmpeg DLLs.
)

set "PROJ=%REPO_ROOT%\Source\YiffBrowser\YiffBrowser.csproj"
set "OUT=%REPO_ROOT%\bin\Publish\%RID%"

where dotnet >nul 2>&1
if errorlevel 1 (
  echo [error] dotnet SDK not found. Install the .NET 10 SDK first.
  set "EXIT_CODE=1"
  goto :end
)

if exist "%OUT%" (
  echo Cleaning previous output at %OUT%...
  rmdir /s /q "%OUT%"
)

echo Publishing YiffBrowser as a self-contained single-file app
echo   RID:    %RID%
echo   Output: %OUT%
if defined APP_VERSION echo   Version: %APP_VERSION%
echo.

set "VERSION_ARG="
if defined APP_VERSION set "VERSION_ARG=-p:Version=%APP_VERSION%"

dotnet publish "%PROJ%" -c Release -r %RID% -m:1 -t:Rebuild,Publish --disable-build-servers --self-contained true --output "%OUT%" -p:TargetFFmpegRid=%RID% -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -p:IncludeSymbols=false %VERSION_ARG%

if errorlevel 1 (
  echo.
  echo [error] Publish failed.
  set "EXIT_CODE=1"
  goto :end
)

set "EXIT_CODE=0"
echo.
echo Done.
echo   Folder: %OUT%
echo   Exe:    %OUT%\YiffBrowser.exe
echo.
echo FFmpeg DLLs remain in the FFmpeg folder next to the exe. Copy that folder with the exe.
echo.

dir /n "%OUT%"

:end
echo.
if "%NO_PAUSE%"=="0" pause
endlocal & exit /b %EXIT_CODE%
