<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**A modern Windows WPF desktop client for E621 and furry art sites.**

English | [简体中文](README_zh.md)

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[Download Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [Report a Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [Request a Feature](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [Changelog](CHANGELOG.md)

</div>

---

## Preview

<!--
  Tip: Add SFW screenshots or a short demo GIF under docs/images/ and uncomment below!
  <p align="center">
    <img src="docs/images/main-window.png" alt="Yiff Browser Main Window" width="850" />
  </p>
-->

> Screenshots and demo GIFs coming soon — check [Releases](https://github.com/RainbowWolfer/YiffBrowser/releases) to try the latest build.

---

## Features

- **Browser-Style Tabbed Workspace**
  - Multi-tab browsing with tab grouping, MRU (Most Recently Used) tab switcher, direct tab shortcuts, and mouse Back/Forward navigation.
  - Edit search tags directly in-place on any tab without losing your workflow.
- **Advanced Tag Search & Filtering**
  - Fast boolean tag rules, tag autocomplete, cloud tag list synchronization, and hidden post controls.
- **Smooth Media & Video Viewing**
  - Native image viewport that preserves zoom/pan across window resizes, fullscreen toggle, keyboard navigation in detail views, and one-click media clipboard actions.
  - Integrated video playback powered by bundled FFmpeg (no external codecs needed).
- **Local Collections & Personalization**
  - Persistent local collections to organize posts offline.
  - Configurable keyboard shortcuts, importable/exportable settings packages, and real-time network traffic statistics.
- **Multi-Language Support**
  - Built-in UI localization for **English**, **简体中文 (Simplified Chinese)**, **Русский (Russian)**, and **Bahasa Melayu (Malay)**.

---

## Supported Sites & Roadmap

- [x] **E621** — Full browsing, tag search, cloud tag sync, and media playback
- [ ] **E6AI** — Planned
- [ ] **FurAffinity** — Planned
- [ ] Additional furry art platforms (suggest one in [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) or [Issues](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml))

---

## Download & Installation

### System Requirements
- **OS**: Windows 10 (version 19041 or later) / Windows 11 (64-bit / x64)
- **Runtime**: None required — releases are **self-contained** (includes .NET 10 runtime and FFmpeg).

### Choose Your Package
Download from the [Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) page:

| Package | Description |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | Standard Windows installer (Start Menu & optional Desktop shortcut, clean uninstaller). |
| `YiffBrowser_V*_Win64_Portable.zip` | Portable archive — extract anywhere and run `YiffBrowser.exe`. |

---

## Building from Source

### Prerequisites
- Windows 10 (19041+) or Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Optional: Visual Studio 2022/2026 or JetBrains Rider
- Optional (for building the installer): [Inno Setup 6/7](https://jrsoftware.org/isinfo.php)

### Build & Test

```powershell
git clone https://github.com/RainbowWolfer/YiffBrowser.git
cd YiffBrowser

# Restore & build (local NuGet packages in ./Nugets are configured automatically via nuget.config)
dotnet restore YiffBrowser.slnx
dotnet build YiffBrowser.slnx -c Release

# Run unit tests
dotnet test Source/Tests/YiffBrowser.E621.Tests/YiffBrowser.E621.Tests.csproj -c Release
```

### Packaging Scripts

- `scripts\Publish Win64.bat` — Self-contained Win64 folder publish (`bin\Publish\win-x64`)
- `scripts\Publish Single EXE.bat` — Self-contained single-file publish (keeps `FFmpeg\` alongside the exe)
- `Installer\Build Installer.bat` — Compiles the Inno Setup installer from `bin\Publish\win-x64`

---

## Contributing

Contributions, bug reports, translations, and feature ideas are always welcome!  
Please read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request.

---

## Disclaimer

Yiff Browser is an independent, open-source third-party desktop client. It does not host or distribute any artwork or media content; all content is fetched directly from the respective third-party websites via their public APIs. Users are responsible for complying with each platform's Terms of Service and applicable local age/content regulations.

---

## License

This project is licensed under the [MIT License](LICENSE).
