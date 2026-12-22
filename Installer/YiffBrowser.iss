; Inno Setup 7 Script for Yiff Browser
#if Ver < EncodeVer(7,0,0)
  #error Inno Setup 7.0 or newer is required to compile this installer.
#endif

; ==================== Application Metadata ====================
#define MyAppName "YiffBrowser"
#define MyAppDisplayName "Yiff Browser"
#define MyAppPublisher "RainbowWolfer"
#define MyAppCompanyName "RainbowWolfer"
#define MyAppURL "https://github.com/RainbowWolfer/YiffBrowser"
#define MyAppExeName "YiffBrowser.exe"
#define MyAppId "{{FE88B393-6164-408F-9776-956A33177993}"
#define CopyrightYear GetDateTimeString('yyyy', '', '')
#define MyAppDataDir "{localappdata}\" + MyAppCompanyName + "\" + MyAppName

; ==================== Target Architecture & Deployment Mode ====================
#ifndef TargetArch
  #define TargetArch "x64"
#endif

#if TargetArch == "arm64"
  #define TargetRid "win-arm64"
  #define ArchTag "ARM64"
  #define ArchAllowed "arm64"
  #define ArchInstall64 "arm64"
  #define DotNetDesktopInstaller "dotnet100desktop_arm64.exe"
#else
  #define TargetRid "win-x64"
  #define ArchTag "Win64"
  #define ArchAllowed "x64compatible"
  #define ArchInstall64 "x64compatible"
  #define DotNetDesktopInstaller "dotnet100desktop_x64.exe"
#endif

; Minimum .NET 10.0.x Desktop Runtime revision aligned with CodeDependencies.iss (Dependency_AddDotNet100Desktop)
#define DotNetDesktopMinRevision 16
#define DotNetDesktopInstallerSource ".\Prerequisites\" + DotNetDesktopInstaller

; ==================== Build Output & Versioning ====================
#ifndef BuildOutputDir
  #define BuildOutputDir "..\bin\Publish\" + TargetRid
#endif

#ifndef SelfContained
  #if FileExists(BuildOutputDir + "\hostfxr.dll")
    #define SelfContained "1"
  #else
    #define SelfContained "0"
  #endif
#endif

#if (SelfContained == "0") && FileExists(BuildOutputDir + "\hostfxr.dll")
  #error SelfContained=0 was specified, but hostfxr.dll exists in BuildOutputDir (publish output is self-contained).
#endif
#if (SelfContained == "1") && !FileExists(BuildOutputDir + "\hostfxr.dll")
  #error SelfContained=1 was specified, but hostfxr.dll is missing in BuildOutputDir (publish output is framework-dependent).
#endif

#define MainExePath BuildOutputDir + "\" + MyAppExeName
#define ExeFileVersion GetVersionNumbersString(MainExePath)
#ifndef MyAppVersion
  #if Copy(ExeFileVersion, Len(ExeFileVersion) - 1, 2) == ".0"
    #define MyAppVersion Copy(ExeFileVersion, 1, Len(ExeFileVersion) - 2)
  #else
    #define MyAppVersion ExeFileVersion
  #endif
#endif

; ==================== Installer Output ====================
; Framework-dependent is the default primary edition (no suffix); self-contained adds _SelfContained
#if SelfContained == "1"
  #define ModeSuffix "_SelfContained"
#else
  #define ModeSuffix ""
#endif

#ifndef SetupOutputDir
  #define SetupOutputDir ".\Output"
#endif

#ifndef SetupOutputBaseFilename
  #define SetupOutputBaseFilename MyAppName + "_V" + MyAppVersion + "_" + ArchTag + ModeSuffix + "_Installer"
#endif

[Setup]
AppId={#MyAppId}
AppName={#MyAppDisplayName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppDisplayName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

VersionInfoVersion={#ExeFileVersion}
VersionInfoTextVersion={#MyAppVersion}
VersionInfoProductName={#MyAppDisplayName}
VersionInfoProductVersion={#ExeFileVersion}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoCompany={#MyAppCompanyName}
VersionInfoDescription={#MyAppDisplayName} Installer
VersionInfoCopyright=Copyright (C) {#CopyrightYear} {#MyAppPublisher}

SetupIconFile=..\Source\YiffBrowser.Resources\Icons\App\AppIcon.ico
DefaultDirName={autopf}\{#MyAppCompanyName}\{#MyAppDisplayName}
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#ArchInstall64}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto
OutputDir={#SetupOutputDir}
OutputBaseFilename={#SetupOutputBaseFilename}
SolidCompression=yes
WizardStyle=modern dynamic

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

#include "UninstallEx_Languages.iss"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Clean previous application binaries and satellite folders before upgrade without touching unins000.*
Type: filesandordirs; Name: "{app}\FFmpeg"
Type: filesandordirs; Name: "{app}\runtimes"
Type: filesandordirs; Name: "{app}\cs"
Type: filesandordirs; Name: "{app}\de"
Type: filesandordirs; Name: "{app}\es"
Type: filesandordirs; Name: "{app}\fr"
Type: filesandordirs; Name: "{app}\it"
Type: filesandordirs; Name: "{app}\ja"
Type: filesandordirs; Name: "{app}\ko"
Type: filesandordirs; Name: "{app}\ms"
Type: filesandordirs; Name: "{app}\pl"
Type: filesandordirs; Name: "{app}\pt-BR"
Type: filesandordirs; Name: "{app}\ru"
Type: filesandordirs; Name: "{app}\tr"
Type: filesandordirs; Name: "{app}\zh"
Type: filesandordirs; Name: "{app}\zh-Hans"
Type: filesandordirs; Name: "{app}\zh-Hant"
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\createdump.exe"
Type: files; Name: "{app}\.portable"
Type: files; Name: "{app}\{#MyAppExeName}"
; Clean legacy root-level Start Menu shortcut from v0.0.1 when migrating to RainbowWolfer\Yiff Browser
Type: files; Name: "{autoprograms}\{#MyAppDisplayName}.lnk"

[Files]
#if (SelfContained == "0") && FileExists(DotNetDesktopInstallerSource)
; Place offline runtime first without recompression to prevent solid-archive startup freeze
Source: "{#DotNetDesktopInstallerSource}"; Flags: dontcopy noencryption nocompression
#endif
Source: "{#BuildOutputDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppCompanyName}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppDisplayName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
#include "CodeDependencies.iss"

function InitializeSetup: Boolean;
begin
#if SelfContained == "0"
  #if FileExists(DotNetDesktopInstallerSource)
  if not Dependency_IsNetCoreInstalled('Microsoft.WindowsDesktop.App', 10, 0, {#DotNetDesktopMinRevision}) then begin
    ExtractTemporaryFile('{#DotNetDesktopInstaller}');
  end;
  #endif
  Dependency_AddDotNet100Desktop;
#endif
  Result := True;
end;

#include "UninstallEx.iss"
