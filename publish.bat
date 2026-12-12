@echo off
setlocal EnableExtensions
cd /d "%~dp0"

rem Self-contained single-file publish for Windows.
rem FFmpeg native DLLs stay in bin\Publish\FFmpeg\ because Flyleaf loads them from disk.
rem
rem Usage:
rem   publish.bat
rem   publish.bat win-x64
rem   publish.bat win-arm64

set "RID=win-x64"
if not "%~1"=="" set "RID=%~1"

set "PROJ=%~dp0Source\YiffBrowser\YiffBrowser.csproj"
set "OUT=%~dp0bin\Publish"

where dotnet >nul 2>&1
if errorlevel 1 (
  echo [error] dotnet SDK not found. Install the .NET 10 SDK first.
  goto :end
)

echo Publishing YiffBrowser as a self-contained single-file app
echo   RID:    %RID%
echo   Output: %OUT%
echo.

dotnet publish "%PROJ%" -c Release -r %RID% --self-contained true --output "%OUT%" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -p:IncludeSymbols=false

if errorlevel 1 (
  echo.
  echo [error] Publish failed.
  goto :end
)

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
pause
endlocal
