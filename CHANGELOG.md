# Changelog

All notable changes to **Yiff Browser** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Removed
- E6AI is no longer offered: e6ai.net shut down in November 2026. Its entry is gone from the site switcher and Settings, and a previously open E6AI window is not restored. Saved E6AI tabs and credentials stay in your profile untouched.

### Fixed
- The Floofgens link in **Settings -> About** pointed to `floofgens.com` instead of `floofgens.net`.

## [0.0.4] - 2026-12-23

### Added
- **Posts per page** setting (`1-320`, default `75`).

### Improved
- Moving through the posts grid with `WASD` now scrolls smoothly instead of jumping, and `Shift+WASD` scrolling and panning glide the same way.
- Font sizes are now consistent across the app, including post descriptions and comments.
- Clearer install-mode dialog in the installer. Framework-dependent packages are now the default downloads, and release notes are grouped by architecture and package type.

### Fixed
- After scrubbing the video timeline, playback could keep jumping back and forth around one point, especially with videos playing in several windows.

## [0.0.3] - 2026-12-22

### Added
- Builds for both **x64** and **ARM64**, each available as an installer or a portable zip, in framework-dependent or self-contained form (8 packages in total).
- Portable mode: keep settings, tabs and collections in a `UserData` folder next to `YiffBrowser.exe`. You can switch modes in **Settings -> Storage**.
- Formatted post descriptions and comments (DText): links, quotes, spoilers and post/pool/set references are now rendered and clickable.
- Clicking a comment author opens a small profile card.
- Option to let videos keep playing in several windows at the same time.

### Improved
- The installer now uses Inno Setup 7. You can install for the current user or for all users, it installs the .NET 10 Desktop Runtime when needed, and it supports dark mode, high-DPI screens and 5 languages.
- Touchscreen support: pinch to zoom and drag to pan in the image viewer and relations graph, touch scrolling in lists, larger splitters and tab close buttons, and fewer accidental drags when tapping.
- Redesigned post detail header and info flyout. "Load more comments" now sits at the end of the comment list.
- Videos keep their playback state when a dialog opens on top of them.
- Loading spinners no longer use CPU when they are off screen or idle.

### Fixed
- Tab highlight could get out of sync when switching or reordering tabs by touch.
- The video layer could cover the `Ctrl+Tab` tab switcher.
- Some buttons cut off their loading spinner, and comment avatars were clipped.
- Fullscreen state and window position were not always restored after restarting the app.

## [0.0.2] - 2026-12-17

### Fixed
- Fixed cross-thread dispatcher marshaling in `SiteStatusService` and status event subscribers.
- Fixed release workflow version propagation for Win64 portable and Inno Setup installer packaging.
- Renamed `scripts/` directory to `Scripts/` and updated build/workflow references.

## [0.0.1] - 2026-12-17

### Added
- Initial public release of **Yiff Browser** (.NET 10 + WPF), successor to *E621 Browser for UWP*.
- Multi-window browsing support for **E621**, **E926** (`rating:s` safe mode), **E6AI**, **Floofgens**, and **Blep.art** with site-specific accent themes.
- Left-hand one-handed keyboard navigation (`WASD`, `E/Q/F/C/V`, `Z/X`), Quick Blur / Boss Key (`F9`), borderless fullscreen (`F11`), and live Shortcut Cheat Sheet (`F1`) with dual-key customization.
- Browser-style 4-way dockable tab strip with colored collapsible tab groups, Tab Overview, `Ctrl+Tab` MRU switcher, and in-place search tag editing.
- Boolean tag rules for blacklists and highlight badges, tag autocomplete, cloud blacklist sync (with undoable Pull), persistent hidden posts, and local collections.
- Hardware-accelerated video player with bundled FFmpeg, image viewer that keeps zoom across window resizes, extracted color palettes, copy image / GIF / video frame to clipboard, configurable memory and disk cache, site maintenance auto-reconnect, and settings export that leaves out credentials.
