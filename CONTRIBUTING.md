# Contributing to Yiff Browser

Thank you for your interest in contributing to **Yiff Browser**!

> **Project Philosophy**: Yiff Browser is primarily an opinionated, dogfooded personal project built around the author's daily browsing workflow (such as one-handed left-hand keyboard navigation and multi-window session persistence). Bug fixes, performance improvements, translations, and well-aligned UX enhancements are very welcome; for major architectural changes or new feature directions, please open an issue or discussion first so we can align before you invest time coding.

## Development Environment

- **OS**: Windows 10 (19041+) or Windows 11 (x64 or ARM64)
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download) (C# 14)
- **IDE**: Visual Studio 2026 or JetBrains Rider (with WPF workload)

### Local NuGet Packages

This repository includes a local NuGet feed configured in `nuget.config` pointing to `./Nugets`. Running `dotnet restore YiffBrowser.slnx` will automatically resolve both public NuGet packages and the bundled `RW.*` packages.

*(Note: Debug-only MCP visual tree probes are conditionally referenced under `Configuration == 'Debug'` and are never included in `Release` builds.)*

## Code Style & Quality Gates

Please follow the rules enforced by `.editorconfig` (see `AGENTS.md` for full architectural guidelines):

1. **Indentation & Line Endings**: **Tabs** (width 4) and **CRLF** across all `.cs` and `.xaml` files.
2. **Braces & Namespaces**: **K&R same-line opening braces** (`csharp_new_line_before_open_brace = none`) and file-scoped namespaces (`namespace Foo.Bar;`).
3. **Explicit Types**: Prefer explicit local variable types over `var` (`csharp_style_var_* = false`), combined with target-typed `new(...)` and C# collection expressions `[]`.
4. **Zero Warnings Gate**: Every change must build with **0 Warnings, 0 Errors** and pass 100% of xUnit tests in `Source/Tests/YiffBrowser.E621.Tests`.
5. **Keyboard Shortcuts**: Any new shortcut must be registered in `ShortcutActions.cs` and pass `ShortcutSystemTests` with zero keybinding conflicts.

## Pull Request Workflow

1. **Fork & Clone** the repository.
2. **Create a feature branch** from `master`:
   ```bash
   git checkout -b feat/your-feature-name
   ```
3. **Build and test** before committing:
   ```powershell
   dotnet build YiffBrowser.slnx -c Release
   dotnet test YiffBrowser.slnx -c Release
   ```
4. **Commit** with a clear English commit message (e.g., `feat: add ...`, `fix: resolve ...`, `perf: optimize ...`).
5. **Open a Pull Request** targeting `master` and fill out the PR template.

## Translations

UI strings live in JSON locale files under `Source/YiffBrowser.Strings/Locales/` (`en.json` as the baseline, `zh-Hans.json` for Simplified Chinese, and `furry.json` for the playful Paw & Fur mode), with strongly typed `LocKeys` generated at compile time and verified by `LocalizationIntegrityTests`. Users and translators can also drop custom or override `*.json` language packs into `Data/Languages/` and switch languages live in **Settings -> General** without restarting. Adding or improving translations is always appreciated!

## Code of Conduct & Content Guidelines

- Please review our [Code of Conduct](CODE_OF_CONDUCT.md).
- Keep all public issues, pull requests, discussions, and screenshots strictly **SFW (Safe For Work)** (tip: use an **E926** window when capturing screenshots).
