---
name: reference-typed-ui-object-service
description: >-
  API reference for RW.Base.WPF.ViewModelServices.TypedUIObjectService used in YiffBrowser dialogs
  and views to access associated WPF controls cleanly from ViewModels.
---

# `TypedUIObjectService` API Reference

**Namespace**: `RW.Base.WPF.ViewModelServices` (from local `./Nugets/RW.Base.WPF.*.nupkg`)  
**Already wired in**: `DialogViewModel<T>` (`protected IUIObjectService<UserControl> DialogUserControlService => GetService<ITypedUIObjectService>().As<UserControl>();`)

## Usage
Attach `TypedUIObjectService` in XAML behaviors when a ViewModel needs safe access to its host `Window` or `UserControl`:

```xml
<dxmvvm:Interaction.Behaviors>
	<base:TypedUIObjectService Name="WindowService"/>
</dxmvvm:Interaction.Behaviors>
```

Retrieve from ViewModel (UI thread **only** — never call `GetService<T>()` from background threads):

```csharp
IUIObjectService<Window> windowService = GetService<ITypedUIObjectService>("WindowService").As<Window>();
Window? window = windowService.UIObject;
```

## Thread Safety Pitfall
DevExpress `GetService<T>()` resolves an attached `ServiceBase` (`DependencyObject`) and triggers `VerifyAccess()` if called on a background thread. Capture any needed reference or marshal via `Application.Current?.Dispatcher` first.
