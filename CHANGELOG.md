# Changelog

All notable changes to **Yiff Browser** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Native **Win64 (x64)** and **ARM64** 8-package release matrix covering **Framework-dependent** and **Self-contained** builds across both **Full (Installer)** and **Portable** editions, complete with bundled multi-architecture FFmpeg 9.1 libraries.
- Portable `UserData` storage mode (`.portable` marker) with one-click migration and mode switching in **Settings -> Storage**.
- Rich DText formatting engine for post descriptions and comments, interactive comment author detail flyout, configurable **Posts per page** (`1–320`, default `75`), and simultaneous multi-window video playback setting.
- Bilingual README showcase with SFW UI screenshots, full 5-site documentation (**E621**, **E926**, **E6AI**, **Floofgens**, **Blep.art**), shortcut quick reference, and Windows SmartScreen verification notice.
- Added `SECURITY.md` and `CODE_OF_CONDUCT.md`, and expanded `CONTRIBUTING.md` with C# / XAML code style and zero-warning quality gates.

### Improved
- Upgraded installer and uninstaller to **Inno Setup 7** with per-user / all-users install mode selection, automatic `.NET 10 Desktop Runtime` provisioning, high-DPI dark/light theme support, and 5-language localization.
- Comprehensive touchscreen interaction improvements for Windows tablets (2-finger pinch-to-zoom and pan in `ImageViewer` and `RelationsGraphView`, directional `PanningMode`, wider splitter/tab touch targets, and anti-jitter drag thresholds).
- Redesigned post detail header capsule, metadata flyout, comment list pagination placement, smooth `WASD` and `Shift+WASD` viewport scrolling and panning, unified even-stepped typography scale (`10 / 12 / 14 / 16 / 18 / 20...`), and block tag editor ergonomics.
- Optimized indeterminate `ProgressBar` templates using pure `TranslateTransform` animations and visibility-gated storyboards to eliminate idle UI/render thread overhead.

### Fixed
- Fixed video timeline scrubber ghost-drag seek loop causing frame jitter around a timestamp when scrubbing or switching across multiple playing windows.
- Fixed multi-selected tab highlight state corruption when switching or reordering tabs via touchscreen input.
- Fixed video player HWND overlay obscuring the `Ctrl+Tab` MRU tab switcher and dynamic button `ClippingBorder` truncating loading indicators.
- Preserved borderless fullscreen state and restored window bounds accurately across multi-window session restarts.

## [0.0.2] - 2026-12-17

### Fixed
- Fixed cross-thread dispatcher marshaling in `SiteStatusService` and status event subscribers.
- Fixed release workflow version propagation for Win64 portable and Inno Setup installer packaging.
- Renamed `scripts/` directory to `Scripts/` and updated build/workflow references.

## [0.0.1] - 2026-12-17

### Added
- Initial public release of **Yiff Browser** (.NET 10 + WPF), spiritual successor to *E621 Browser for UWP*.
- Multi-window browsing support for **E621**, **E926** (`rating:s` safe mode), **E6AI**, **Floofgens**, and **Blep.art** with site-specific accent themes.
- Left-hand one-handed keyboard navigation (`WASD`, `E/Q/F/C/V`, `Z/X`), Quick Blur / Boss Key (`F9`), borderless fullscreen (`F11`), and live Shortcut Cheat Sheet (`F1`) with dual-key customization.
- Browser-style 4-way dockable tab strip with colored collapsible tab groups, Tab Overview, `Ctrl+Tab` MRU switcher, and in-place search tag editing.
- AST boolean tag engine for blacklists and highlight badges, tag autocomplete, cloud tag list sync (with undoable Pull), persistent hidden posts, and offline local collections.
- Hardware-accelerated video player with bundled FFmpeg, viewport-preserving image viewer, extracted color palettes, media clipboard actions, configurable 2-tier media cache, site maintenance auto-reconnect, and privacy-safe settings package export.
