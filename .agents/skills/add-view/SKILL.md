---
name: add-view
description: >-
  Create a new View + ViewModel pair in YiffBrowser (YiffBrowser.E621 or YiffBrowser.BaseFramework).
  Use when adding a new page, dock panel, or sub-view to YiffBrowser.
---

# Add a View + ViewModel in YiffBrowser

## Naming Conventions
- Feature name `Xxx` excludes the `View` suffix (e.g., `SearchHistory`, `TabOverview`, `PostDetail`).
- View XAML: `Views/XxxView.xaml` (or `Views/DockPanels/XxxPanel.xaml` / `Views/Subs/XxxView.xaml`).
- ViewModel class: `XxxViewModel` (never `XxxViewViewModel`).
- Keep UI labels, code identifiers, comments, and commit messages in **English**.

## XAML Template
Use Tab indent (width 4), CRLF, `xmlns:bf="YiffBrowser.BaseFramework"`, `xmlns:icons="http://schemas.rainbowwolfer.com/icons"` for `RW.Icons 2.0.0` vector icons, and `xmlns:loc` / `xmlns:str` for hot-switchable localization:

```xml
<UserControl
	x:Class="YiffBrowser.E621.Views.XxxView"
	xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
	xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
	xmlns:bf="YiffBrowser.BaseFramework"
	xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
	xmlns:icons="http://schemas.rainbowwolfer.com/icons"
	xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework"
	xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
	xmlns:str="clr-namespace:YiffBrowser.Strings;assembly=YiffBrowser.Strings"
	xmlns:vms="clr-namespace:YiffBrowser.E621.ViewModels"
	d:DataContext="{d:DesignInstance Type=vms:XxxViewModel}"
	d:DesignHeight="450"
	d:DesignWidth="800"
	mc:Ignorable="d">
	<Grid>
		<bf:HorizontalIconText IconName="Box_Regular" Text="{loc:Tr Key={x:Static str:LocKeys.Common_Open}}"/>
	</Grid>
</UserControl>
```

## Icon Rules (`RW.Icons 2.0.0`)
- Use `<icons:IconView Icon="..."/>` (themed to `16px` + `PrimaryTextBrush` via `IconViewBaseStyle` in `FrameworkTheme.xaml`; `IconSize="Auto"` snaps to the matching native grid).
- Any inline `<Style TargetType="icons:IconView">` **must** specify `BasedOn="{StaticResource IconViewBaseStyle}"` so it does not fall back to the library's `24px` default.
- Fluent icons carry `*_Regular`, `*_Filled`, `*_Color`, or `*_Light` suffixes; custom icons (`Block`, `BlueLight`, `CaretSolidUp`, `DateTime`, `DeveloperTools`, `Empty`, `EyeOpen`, `FavoriteList`, `FlashOn`, `Manage`) stay suffixless.
- For menu items, use `bf:IconExtension.Icon="..."`. Never reintroduce `IconText`.
- All `FontSize` values on text controls and `<icons:IconView/>` must be **even integers** (`10 / 12 / 14 / 16 / 18 / 20 / 24...`), never odd or fractional values (`11`, `11.5`, `13`, `13.5`, etc.).

## Code-Behind & ViewModel
Follow K&R braces (`{` on same line), Tab indent, file-scoped `namespace`, and explicit types (no `var`):

```csharp
using DevExpress.Mvvm;
using System.Windows.Controls;

namespace YiffBrowser.E621.Views;

public partial class XxxView : UserControl {
	public XxxView() => InitializeComponent();
}

internal class XxxViewModel : ViewModelBase {
	public string Title {
		get => GetProperty(() => Title);
		set => SetProperty(() => Title, value);
	}
}
```

## Safety Checklist
- Localize all user-facing strings in both `Source/YiffBrowser.Strings/Locales/en.json` and `zh-Hans.json` (100% key/placeholder parity). Use `{loc:Tr}`, `{loc:TrFmt}` (`Arg0..Arg3` must be `BindingBase`), `{loc:EnumItems}`, and `{loc:EnumText}`; subscribe in C# via `WeakEventManager<ILocalizationService, LanguageChangedEventArgs>`.
- Register any new keyboard shortcut in `Source/YiffBrowser.BaseFramework/Shortcuts/ShortcutActions.cs` and wire dynamic hints via `ShortcutUI`.
- Never call synchronous `Dispatcher.Invoke` in `Loaded` or `Resize` handlers; use `CheckAccess()` or `_ = Dispatcher.BeginInvoke(...)`.
- Never access DevExpress `GetService<T>()` from background threads (`ConfigureAwait(false)` or event callbacks); use `Application.Current?.Dispatcher`.
