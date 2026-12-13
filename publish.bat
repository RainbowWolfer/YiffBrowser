@echo off
setlocal EnableExtensions
cd /d "%~dp0"

rem Self-contained single-file publish for Windows (x64).
rem FFmpeg native DLLs stay in bin\Publish\<RID>\FFmpeg\ because Flyleaf loads them from disk.
rem Note: Bundled FFmpeg DLLs in Source\YiffBrowser.Redist\FFmpeg are x64 (AMD64).
rem
rem Usage:
rem   publish.bat
rem   publish.bat win-x64
rem   publish.bat win-x64 --no-pause

set "RID=win-x64"
set "NO_PAUSE=0"

for %%A in (%*) do (
  if /I "%%~A"=="--no-pause" (
    set "NO_PAUSE=1"
  ) else (
    set "RID=%%~A"
  )
)

if /I not "%RID%"=="win-x64" (
  echo [warn] Bundled FFmpeg native DLLs in YiffBrowser.Redist\FFmpeg are x64 only.
  echo [warn] Video playback on %RID% requires matching native FFmpeg DLLs.
)

set "PROJ=%~dp0Source\YiffBrowser\YiffBrowser.csproj"
set "OUT=%~dp0bin\Publish\%RID%"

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
echo.

dotnet publish "%PROJ%" -c Release -r %RID% --self-contained true --output "%OUT%" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -p:IncludeSymbols=false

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
