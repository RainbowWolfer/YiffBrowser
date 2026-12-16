# Contributing to Yiff Browser

Thank you for your interest in contributing to **Yiff Browser**!

## Development Environment

- **OS**: Windows 10 (19041+) or Windows 11 (x64)
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download)
- **IDE**: Visual Studio 2022/2026 or JetBrains Rider (with WPF workload)

### Local NuGet Packages

This repository includes a local NuGet feed configured in `nuget.config` pointing to `./Nugets`. Running `dotnet restore YiffBrowser.slnx` will automatically resolve both public NuGet packages and the bundled `RW.*` packages.

## Workflow

1. **Fork & Clone** the repository.
2. **Create a feature branch** from `master`:
   ```bash
   git checkout -b feat/your-feature-name
   ```
3. **Make your changes** following the repository's `.editorconfig` formatting rules.
4. **Build and test** before committing:
   ```powershell
   dotnet build YiffBrowser.slnx -c Release
   dotnet test Source/Tests/YiffBrowser.E621.Tests/YiffBrowser.E621.Tests.csproj -c Release
   ```
5. **Commit** with a clear message (Conventional Commits style is recommended, e.g., `feat: add ...`, `fix: resolve ...`, `perf: optimize ...`).
6. **Open a Pull Request** targeting `master` and fill out the PR template.

## Translations

UI strings are maintained in `Source/YiffBrowser.Strings/AppStrings.*.resx`. Adding or improving translations is very welcome!

## Code of Conduct & Content Guidelines

- Keep public issues, pull requests, and screenshots **SFW (Safe For Work)**.
- Be respectful and constructive in all discussions.
