---
name: add-service
description: >-
  Create a new service in YiffBrowser (BaseFramework singleton/settings service or per-site E621 service).
  Use when adding state management, persistence, caching, or API/business services.
---

# Add a Service in YiffBrowser

## 1. Choose the Right Layer
- **Cross-site shared service** → `Source/YiffBrowser.BaseFramework/Services/`
  - App-wide singleton registered via Autofac: implement `ISingletonDependency` (and optionally `IAppInitialize` / `IAppInitializeAsync`).
  - JSON settings/profile persisted to `AppFolderConfig`: inherit `JsonSettingsServiceBase<TModel>` (if manually instantiated in `App.xaml.cs`, mark `INoDependency` like `AppSettingsService` / `AppProfileService`).
- **Per-site / E621 module service** → `Source/Modules/YiffBrowser.E621/Services/`
  - Services scoped to a `ModuleType` window or feature (e.g., `E621UserService`, `HiddenPostsService`, `LocalCollectionService`, `TagListsService`).

## 2. Implementation Conventions
- Tab indent (width 4), CRLF, file-scoped `namespace`, K&R same-line `{`, explicit types (zero `var`).
- Use `AppLog` (`IAppLog` / `AppLogService`) for structured logging; never leak passwords, API keys, or tokens into logs or exported settings packages.
- If the service writes files asynchronously or with debounce, **register its flush method in `E621SessionFlush.FlushAll()`** so multi-window shutdown never drops state.
- Any change to `AppProfileModel` or `ModuleSessionState` must stay strictly backward compatible so users never lose open windows or tabs.
- When raising events from background threads (`ConfigureAwait(false)`), isolate each subscriber in `try/catch` and marshal UI updates via `Application.Current?.Dispatcher` (never DevExpress `GetService<T>()`).

## 3. Minimal JSON Settings Service Skeleton
```csharp
using RW.Base.WPF.Interfaces;
using RW.Base.WPF.Services;
using System.IO;
using YiffBrowser.BaseFramework.Interfaces;

namespace YiffBrowser.BaseFramework.Services;

public interface IXxxService {
	XxxModel Model { get; }
}

internal sealed class XxxService : JsonSettingsServiceBase<XxxModel>, ISingletonDependency, IXxxService {
	protected override string FilePath { get; }

	public XxxService(AppFolderConfig folderConfig) {
		FilePath = Path.Combine(folderConfig.DataFolder, "Xxx.json");
	}
}
```

## 4. Verification
- Add xUnit tests in `Source/Tests/YiffBrowser.E621.Tests/`.
- Run `dotnet build Source\YiffBrowser\YiffBrowser.csproj -c Debug --nologo` (`0` warnings, `0` errors) and `dotnet test YiffBrowser.slnx -c Debug --nologo --verbosity minimal`.
