<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**A fast, keyboard-first Windows WPF desktop browser for E621, E926, E6AI, Floofgens, and Blep.art.**

*Spiritual successor to [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) by the same author — rebuilt from the ground up with .NET 10 & WPF.*

English | [简体中文](README_zh.md)

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[Download Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) · [Report a Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [Request a Feature](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [Changelog](CHANGELOG.md)

</div>

---

## Preview

<p align="center">
  <img src="docs/images/posts-grid.png" alt="Multi-tab posts grid with colored tab groups" width="900" />
  <br />
  <sub><b>Browser-Style Tabbed Workspace</b> — Colored collapsible tab groups, masonry/grid cards, rating badges, and live traffic stats.</sub>
</p>

<p align="center">
  <img src="docs/images/post-detail.png" alt="Post detail view with filmstrip, categorized tags, and color palette" width="900" />
  <br />
  <sub><b>Three-Column Detail View</b> — Top thumbnail filmstrip, color-coded tag categories, viewport-preserving zoom, and extracted color palette.</sub>
</p>

<p align="center">
  <img src="docs/images/shortcut-cheatsheet.png" alt="Live keyboard and mouse shortcut cheat sheet overlay" width="900" />
  <br />
  <sub><b>One-Handed Keyboard Ergonomics</b> — Press <code>F1</code> anytime for the live shortcut cheat sheet with dual-slot keybinding customization.</sub>
</p>

---

## Supported Sites

Yiff Browser supports **multi-window browsing across 5 platforms simultaneously** — each site runs with its own accent theme, persistent tabs, bookmarks, tag rules, and local collections (with grouped or per-site Windows taskbar icons):

| Site | Domain | Highlights |
| --- | --- | --- |
| **E621** | `e621.net` | Full browsing, boolean tag rules, pools & sets, comments, relations graph, cloud blacklist sync |
| **E926** | `e926.net` | Dedicated **SFW-locked (`rating:s`)** safe browsing window powered by the E621 API |
| **E6AI** | `e6ai.net` | Native integration with isolated tabs, tag rules, downloads, and local collections |
| **Floofgens** | `floofgens.net` | Native integration with custom violet accent theme |
| **Blep.art** | `blep.art` | Native integration with custom orange accent theme |

> Have another site you'd like to see supported? Suggest or vote for it in [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions)!

---

## Key Features

- **Left-Hand One-Handed Keyboard Control**
  - Designed so your left hand can drive everything effortlessly: `WASD` spatial navigation, `E` confirm/open, `Q` back, `F` context menu, `C` quick download, `V` multi-select, and `Z` / `X` pagination, image rotation, or video seeking.
  - Built-in **Quick Blur / Boss Key** (`F9` or `` ` ``), atomic borderless fullscreen (`F11`), and a live **Shortcut Cheat Sheet** (`F1` / `?`) with full dual-key rebinding and conflict detection.
- **Browser-Grade Tabbed Workspace**
  - Dockable tab strip on **Top, Bottom, Left, or Right**, color-coded collapsible tab groups, tab hover previews, and a bird's-eye **Tab Overview** (`Ctrl+Shift+O`).
  - `Ctrl+Tab` MRU (Most Recently Used) tab switcher, `Ctrl+1..9` direct tab jumps, in-place search tag editing, mouse Back/Forward buttons, and batch restoration of recently closed tabs (`Ctrl+Shift+T`).
- **Boolean Tag Engine, Highlights & Cloud Sync**
  - AST-powered boolean expressions (`AND`, `OR`, `NOT`, parentheses, meta-tags) for both **Blacklists** and custom **Highlight Badges**.
  - Instant tag autocomplete, per-site persistent **Hidden Posts** (hidden in grids while still accessible in Collections, Relations, and direct `id:` lookups), and cloud tag list sync with one-click undoable Pull.
- **Smooth Media, Native FFmpeg Video & 2-Tier Cache**
  - Image viewer preserves relative zoom and center anchor across window resizes, supports translation notes overlay (`N`), slideshow mode (`T`), and extracted color palettes.
  - Hardware-accelerated video player powered by **bundled FFmpeg** (frame-by-frame stepping, loop, reverse playback, scrubber preview, and one-click copy of original images, GIFs, or current video frames to the clipboard).
  - Configurable **2-tier media cache** (RAM LRU budget + disk cache) and real-time categorized network traffic statistics.
- **Offline Collections, Resilience & Privacy-Safe Portability**
  - Persistent **Local Collections** to curate posts offline across sessions.
  - Automatic HTTP `502 / 503 / 520+` site maintenance detection with auto-reconnect countdown.
  - Import/export settings packages (`Merge` or `Replace`) that **automatically strip passwords, API keys, proxy credentials, and account usernames**.
  - Multi-language UI: **English**, **简体中文**, **Русский**, and **Bahasa Melayu**.

---

## Quick Keyboard Reference

| Action | Default Primary / Secondary |
| --- | --- |
| Move / Navigate Cursor | `W` `A` `S` `D` / Arrow Keys |
| Confirm / Open · Back · Context Menu | `E` (`Enter`) · `Q` (`Mouse Back`) · `F` (`Menu`) |
| Switch Focus Region (Content ↔ Tags ↔ Details) | `Tab` / `Shift+Tab` |
| Quick Download · Multi-Select · Toggle Card | `C` · `V` · `Space` |
| Previous / Next Page (or Rotate / Video Seek) | `Z` / `X` |
| Detail Right Panel (Description / Comments / Relations) | `4` / `5` / `6` (or `Shift+Q` / `Shift+E`) |
| Recent Tab Switcher · Tab Overview | `Ctrl+Tab` · `Ctrl+Shift+O` |
| Quick Blur / Boss Key · Fullscreen · Cheat Sheet | `F9` (`` ` ``) · `F11` · `F1` (`?`) |

---

## Download & Installation

### System Requirements
- **OS**: Windows 10 (version 19041 or later) / Windows 11 (64-bit / x64)
- **Runtime**: None required — releases are **self-contained** (bundles .NET 10 runtime and FFmpeg).

### Choose Your Package
Download from the [Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) page:

| Package | Description |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | Standard Windows installer (`C:\Program Files\RainbowWolfer\Yiff Browser\`, Start Menu shortcut, clean uninstaller). |
| `YiffBrowser_V*_Win64_Portable.zip` | Portable archive — extract anywhere and run `YiffBrowser.exe`. |

> [!NOTE]
> **Windows SmartScreen Notice**: Because Yiff Browser is a free, independent open-source project without a commercial code-signing certificate, Windows SmartScreen may show a *"Windows protected your PC"* prompt on first launch. Click **More info → Run anyway** to proceed. Every release binary is compiled automatically on official GitHub Actions runners directly from public source code and includes `SHA256SUMS.txt` for verification.

---

## About This Project

- **From UWP to Modern WPF**: Yiff Browser is the spiritual successor to [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) by the same author (`@RainbowWolfer`). Moving away from legacy UWP constraints made it possible to support multi-site independent windows, unrestricted native FFmpeg video playback, richer tab management, and snappy .NET 10 desktop performance.
- **Personal Passion Project**: First and foremost, this is an opinionated personal project tailored around how the author enjoys browsing every day — "built for my own comfort first, and shared openly for anyone who vibes with the same workflow." Feature design and UX trade-offs prioritize daily usability and maintainability.
- **Development Approach**: Development began entirely hand-written from scratch and later evolved into a hybrid **AI-assisted coding** workflow (human-directed architecture, UX details, strict `.editorconfig` / zero-warning gates, and 200+ unit tests paired with AI coding assistance). *(Note: This refers strictly to software engineering/coding tools — Yiff Browser itself is purely a client viewer and does not include any generative AI media tools.)*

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
dotnet test YiffBrowser.slnx -c Release
```

### Packaging Scripts

- `Scripts\Publish Win64.bat` — Self-contained Win64 folder publish (`bin\Publish\win-x64`)
- `Scripts\Publish Single EXE.bat` — Self-contained single-file publish (keeps `FFmpeg\` alongside the exe)
- `Installer\Build Installer.bat` — Compiles the Inno Setup installer from `bin\Publish\win-x64`

---

## Contributing & Security

Bug reports, performance improvements, and translations are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md), our [Code of Conduct](CODE_OF_CONDUCT.md), and [SECURITY.md](SECURITY.md) for details.

---

## Disclaimer

Yiff Browser is an independent, open-source third-party desktop client. It does not host, generate, or distribute any artwork or media content; all content is fetched directly from the respective third-party websites via their public APIs. Users are solely responsible for complying with each platform's Terms of Service and applicable local age/content regulations.

---

## License

This project is licensed under the [MIT License](LICENSE).
