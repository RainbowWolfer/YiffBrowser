# Changelog

All notable changes to **Yiff Browser** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Live language switching** in **Settings -> General**: switch between **English**, **简体中文** and **Paw & Fur** mode without restarting, or load custom JSON language packs from `Data/Languages/`.
- **Infinite scroll** option alongside page-by-page browsing, configurable separately for posts and comments in **Settings -> Browsing**, plus browsing past e621's 750-page limit using ID cursors.
- **Immersive fullscreen** (`F12`): hides all toolbars and tab bars so only the artwork or video fills the screen, while `Ctrl+Tab` and shortcuts still work.
- **In-page quick filter and local sort** (`Ctrl+F`) to filter or reorder the loaded page by tag, media type, download state or highlight status, plus a **Page statistics** popup showing ratings, media counts and matched rules.
- **Watched pools and bookmark update checks**: save pools to Bookmarks, check saved searches and watched pools for new posts on demand, and see `+N` badges that clear automatically when opened.
- **Cloud "My Sets" tools**: filter **Pools & Sets -> Sets** to sets owned by your logged-in account, and add or remove single or selected posts in your sets from the right-click menu.
- **Local collections upgrades**: drag post cards to reorder them inside a collection, move selected posts to another collection, or download an entire collection into a subfolder named after it.
- **Post card media badge options** in **Settings -> Browsing**: show badges on animated/video posts only, add `4K+` hints, or display file format and resolution on every card.
- **Comic & image tools**: **Fit Width** reading mode (`Shift+R`) aligned to the top across posts, horizontal/vertical image flip (`H` / `Shift+H`), and background prefetching of neighboring posts in detail view.
- **Video playback speed & A-B loop**: `0.25x`–`2x` speed steps (`[` / `]` / `Backspace`) and A-B segment looping (`L`).
- **Recently viewed posts** dock panel (`Alt+6`) and viewed badge on post cards.
- **Drag-out file export & download upgrades**: drag a post card or detail view directly into Explorer, Discord or Telegram as a file; reuse cached media when downloading; save optional `.txt` tag sidecar files; open or reveal downloaded files from the context menu; and check for new app releases in **Settings -> About**.
- **Quick open & reverse search**: paste or quick-open post URLs and `#ID`s from the clipboard, edit a tab's search tags in place (`F2`), exempt individual posts from blacklist rules, and run reverse image searches (SauceNAO, e621 IQDB, Google Lens, Yandex) from any post's right-click menu.

### Improved
- Reworked light theme contrast, full-width post card grid stretching, compact dock panels for narrow (`760px`) windows, masked proxy password input, high-density shortcut table in Settings, and confirmation prompts on statistics resets.
- `Ctrl+Tab` tab switcher keeps a fixed layout and previews the open post alongside the 2x2 tab mosaic, with middle-click or `Delete` to close tabs in place.
- Off-screen post cards in large pages stay virtualized to cut layout work and memory use, and the mouse cursor auto-hides over idle media in detail view.

### Removed
- E6AI is no longer offered: e6ai.net shut down in November 2026. Its entry is gone from the site switcher and Settings, and a previously open E6AI window is not restored. Saved E6AI tabs and credentials stay in your profile untouched.

### Fixed
- The Floofgens link in **Settings -> About** pointed to `floofgens.com` instead of `floofgens.net`.
- Fixed keyboard shortcuts occasionally stopping after popup/fullscreen focus changes, horizontal indeterminate progress bars disappearing under DPI layout rounding, and blank detail state when opening a background single-post tab.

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
