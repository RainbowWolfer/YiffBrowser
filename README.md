<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**A multi-site Windows desktop browser for E621, E926, Floofgens and Blep.art.**

*Successor to [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) by the same author, rewritten from scratch with .NET 10 and WPF.*

English | [简体中文](README_zh.md)

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64%20%7C%20ARM64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[Website](https://rainbowwolfer.github.io/YiffBrowser/) · [Download](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) · [Report a Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [Request a Feature](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [Changelog](CHANGELOG.md)

</div>

---

## Preview

<p align="center">
  <img src="docs/images/posts-grid.png" alt="Posts grid with colored tab groups" width="900" />
  <br />
  <sub><b>Tabs and tab groups</b>: keep many searches open, group them by color and collapse the ones you are not using.</sub>
</p>

<p align="center">
  <img src="docs/images/post-detail.png" alt="Post detail view with thumbnail strip, tags and color palette" width="900" />
  <br />
  <sub><b>Post view</b>: tags on the left, image in the middle, description, comments and related posts on the right.</sub>
</p>

<p align="center">
  <img src="docs/images/shortcut-cheatsheet.png" alt="Keyboard shortcut cheat sheet overlay" width="900" />
  <br />
  <sub><b>Shortcut cheat sheet</b>: press <code>F1</code> to see every shortcut. Each action can have two keys, and you can rebind them all.</sub>
</p>

---

## Supported Sites

Each site opens in its own window with its own tabs, bookmarks, tag rules and collections, so you can have several open side by side. Taskbar icons can be grouped or kept separate per site.

| Site | Domain | Notes |
| --- | --- | --- |
| **E621** | `e621.net` | Everything below, plus pools, sets, comments, the relations graph and blacklist sync with your account |
| **E926** | `e926.net` | Safe-only window: every search is forced to `rating:s` |
| **Floofgens** | `floofgens.net` | Browsing, tag filters, downloads and collections |
| **Blep.art** | `blep.art` | Browsing, tag filters, downloads and collections |

> Want another site supported? Suggest or vote for it in [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions).

---

## Features

- **A window for each site**
  - Every site keeps its own tabs, bookmarks, tag rules and collections. Put windows side by side, and group their taskbar icons or keep them apart.
- **Tabs and tab groups**
  - Keep dozens of searches open, group tabs by color, collapse the groups you aren't using, edit a tab's tags in place (`F2`) and preview a tab by hovering over it.
  - Put the tab bar on any side, save searches or watch pools in Bookmarks and check them for `+N` new posts. `Ctrl+Tab` switches to recent tabs, `Ctrl+1..9` jumps to a tab, `Ctrl+Shift+T` brings back closed tabs and `Ctrl+Shift+O` shows them all.
- **Download manager**
  - Download the selected posts, the current page, a range of pages, a pool or set, or a local collection into its own folder. You can also drag posts straight out to File Explorer or chat apps.
  - Set a file name pattern, optional `.txt` tag sidecars, the number of downloads at once and what to do when a file already exists. Files can go into folders named after the artist or the search tags, cached media is reused, and posts you already downloaded are marked.
- **Focused viewing and playback**
  - Fullscreen (`F11`), chrome-free immersive fullscreen (`F12`), Fit Width comic mode (`Shift+R`), slideshow (`T`) and collapsible side panels keep the art in front. The image viewer keeps your zoom and position when you resize the window, can flip images (`H` / `Shift+H`) and shows translation notes (`N`).
  - Videos play through the bundled FFmpeg with hardware decoding: `0.25x–2x` playback speed, A-B segment loop, frame by frame, loop, reverse and a preview on the timeline. Images, GIFs and the current video frame can be copied to the clipboard.
  - `F9` or `` ` `` blurs the window instantly.
- **Filters and highlights**
  - Write blacklist rules with `AND`, `OR`, `NOT`, parentheses and meta tags. Matching posts can be hidden, blurred or covered, and single posts can be exempted.
  - Give the tags you care about a colored badge, filter or sort the current page on the fly (`Ctrl+F`), and hide single posts per site. Hidden posts stay out of search results but still show up in your collections, in related posts and when you open them by `id:`.
- **Make it yours**
  - Dark, light or follow Windows. Choose between page-by-page browsing and infinite scroll, pick card size, posts per page, card format/resolution badges, preview quality and when GIFs play.
  - Every shortcut can have two keys and can be rebound; conflicts are flagged. The UI switches live between English and 简体中文 (plus a playful Paw & Fur mode and custom JSON language packs in `Data/Languages/`).
- **Keyboard, mouse and touch**
  - Browse one-handed: `WASD` to move, `E` to open, `Q` to go back, `F` for the context menu, `C` to download, `V` to select, `Z` / `X` to change page. `F1` shows every shortcut.
  - The mouse back button goes back and the forward button reopens the last post. On a touchscreen, pinch to zoom and drag to pan in the image viewer and relations graph.
- **And more**
  - Works without an account. Add your username and API key to favorite, vote, comment, manage your sets and sync your blacklist.
  - Proxy support, a portable mode, reverse image search, recently viewed history, and local collections on your PC with drag-and-drop ordering.
  - Memory and disk cache sizes are configurable, and you can see how much data each site is using.
  - When a site is down for maintenance (HTTP `502 / 503 / 520+`), the app tells you and reconnects automatically.
  - Settings can be exported and imported (merge or replace). Exports never include passwords, API keys, proxy credentials or account names.

---

## Keyboard Reference

| Action | Default key / Alternative |
| --- | --- |
| Move | `W` `A` `S` `D` / Arrow keys |
| Open · Back · Context menu | `E` (`Enter`) · `Q` (`Mouse Back`) · `F` (`Menu`) |
| Move focus between content, tags and details | `Tab` / `Shift+Tab` |
| Download · Select mode · Select current card | `C` · `V` · `Space` |
| Previous / Next page (or rotate / seek) | `Z` / `X` |
| Description / Comments / Relations | `4` / `5` / `6` (or `Shift+Q` / `Shift+E`) |
| Recent tabs · All tabs · Edit tab tags | `Ctrl+Tab` · `Ctrl+Shift+O` · `F2` |
| Blur window · Fullscreen · Immersive · Cheat sheet | `F9` (`` ` ``) · `F11` · `F12` · `F1` (`?`) |

---

## Download

### Requirements
- Windows 10 (version 19041 or later) or Windows 11, on **x64** or **ARM64**.

### Which file?
Every [release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) has 8 packages. Pick one by answering three questions:

1. **x64 or ARM64?** Most PCs are x64 (`Win64`). Pick `ARM64` for Snapdragon PCs such as the Surface Pro 11.
2. **Installer or portable?** The installer puts the app in `C:\Program Files\RainbowWolfer\Yiff Browser\` (or your user folder) and adds a Start menu entry and an uninstaller. The portable zip runs from any folder and keeps all its data in a `UserData` folder next to `YiffBrowser.exe`.
3. **Framework-dependent or self-contained?** Framework-dependent files are smaller but need the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). The installer installs it for you; for the portable zip you need to install it yourself. Self-contained files include the runtime and need nothing else.

| File | Package |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | x64 installer, framework-dependent (**recommended for most people**) |
| `YiffBrowser_V*_Win64_Portable.zip` | x64 portable, framework-dependent |
| `YiffBrowser_V*_Win64_SelfContained_Installer.exe` | x64 installer, self-contained |
| `YiffBrowser_V*_Win64_SelfContained_Portable.zip` | x64 portable, self-contained |
| `YiffBrowser_V*_ARM64_*` | The same four packages for ARM64 |

> [!NOTE]
> **Windows SmartScreen**: Yiff Browser is not signed with a paid code-signing certificate, so Windows may show *"Windows protected your PC"* the first time you run it. Click **More info → Run anyway**. All release files are built by GitHub Actions from the public source code, and `SHA256SUMS.txt` lets you check them.

---

## About This Project

- **Why a rewrite**: Yiff Browser replaces [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP). Leaving UWP made it possible to open several sites in separate windows, play video through FFmpeg without sandbox limits, manage tabs properly and run on ARM64.
- **A personal project**: I built it the way I like to browse every day and share it for anyone who works the same way. Features and trade-offs follow my own use and the time I have to maintain it.
- **How it is developed**: It started as fully hand-written code. These days I use AI coding assistants as well, while I decide the architecture and UX and keep the code under strict style rules, a zero-warning build and 500+ unit tests. *(This is only about how the code is written. The app is a viewer and has no AI image generation.)*

---

## Building from Source

### Prerequisites
- Windows 10 (19041+) or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Optional: Visual Studio 2026 or JetBrains Rider
- Optional, for installers: [Inno Setup 7](https://jrsoftware.org/isinfo.php)

### Build & Test

```powershell
git clone https://github.com/RainbowWolfer/YiffBrowser.git
cd YiffBrowser

# Local NuGet packages in ./Nugets are picked up automatically via nuget.config
dotnet restore YiffBrowser.slnx
dotnet build YiffBrowser.slnx -c Release

dotnet test YiffBrowser.slnx -c Release
```

### Packaging Scripts

- `Scripts\Build Release Matrix.bat`: builds all 8 release packages plus `SHA256SUMS.txt` and the release notes (the same script GitHub Actions runs).
- `Scripts\Publish Win64.bat`: publishes one build into `bin\Publish\<RID>`. Framework-dependent by default; options: `--rid win-arm64`, `--self-contained`, `--version`, `--output`.
- `Scripts\Publish Single EXE.bat`: self-contained single-file build for `win-x64` or `win-arm64` (the `FFmpeg\` folder stays next to the exe).
- `Installer\Build Installer.bat`: compiles the Inno Setup 7 installer from a published folder. Options: `--arch`, `--self-contained`, `--input-dir`, `--version`.

---

## Contributing & Security

Bug reports, performance fixes and translations are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md), the [Code of Conduct](CODE_OF_CONDUCT.md) and [SECURITY.md](SECURITY.md) first.

---

## Disclaimer

Yiff Browser is an independent third-party client. It does not host, create or distribute any artwork; everything is loaded directly from each site's public API. You are responsible for following each site's terms of service and the laws where you live.

---

## License

[MIT License](LICENSE)
