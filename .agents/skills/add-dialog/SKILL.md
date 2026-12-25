---
name: add-dialog
description: >-
  Create a new modal or non-modal dialog in YiffBrowser using DialogViewModel<T> / DialogService
  or a standalone WindowBase window. Use when adding an edit dialog, confirmation box, or tool window.
---

# Add a Dialog in YiffBrowser

Choose the pattern that matches the existing call site:

1. **Hosted Dialog (`DialogViewModel<T>` + `bf:DialogService`)** — preferred for MVVM views (e.g., `AppSettingsDialog`, `DownloadDialog`).
2. **Standalone `WindowBase` Dialog** — used when opening directly with explicit owner/geometry (e.g., `SettingsPackageDialog`).

## Pattern 1: Hosted `DialogViewModel<T>` (`YiffBrowser.BaseFramework.ViewModels`)

Available base classes:
- `DialogViewModel<T>` — custom buttons via `GetDialogCommands()`
- `DialogViewModelOk<T>` — single OK button
- `DialogViewModelOkCancel<T>` — Confirm (`IsPrimary = true`) / Cancel with `Validate(out string message)` -> `OnConfirmed()`

```csharp
using DevExpress.Mvvm;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.ViewModels;

namespace YiffBrowser.BaseFramework.Views.Dialogs;

public partial class XxxDialog : UserControl {
	public XxxDialog() => InitializeComponent();
}

public sealed record XxxDialogParameter(string? InitialValue) {
	public string? Result { get; set; }
}

internal class XxxDialogViewModel : DialogViewModelOkCancel<XxxDialogParameter> {
	public string InputText {
		get => GetProperty(() => InputText);
		set => SetProperty(() => InputText, value);
	}

	protected override void OnInitialized() {
		DialogTitle = LocalizationService.Instance.GetString(LocKeys.Common_Edit);
		InputText = Parameter.InitialValue ?? string.Empty;
	}

	protected override bool Validate(out string message) {
		if (string.IsNullOrWhiteSpace(InputText)) {
			message = "Value cannot be empty.";
			return false;
		}

		message = string.Empty;
		return true;
	}

	protected override bool OnConfirmed() {
		Parameter.Result = InputText.Trim();
		return true;
	}
}
```

### Register in Host View XAML
```xml
<dxmvvm:Interaction.Behaviors>
	<bf:DialogService x:Name="XxxDialog" ContentType="{x:Type dialogs:XxxDialog}"/>
</dxmvvm:Interaction.Behaviors>
```

## Pattern 2: Standalone `WindowBase` Dialog

Inherit `c:WindowBase` (`YiffBrowser.BaseFramework.Controls.WindowBase`) to preserve the fixed `Window` control template (never toggle `ResizeMode` dynamically at runtime).

```xml
<c:WindowBase
	x:Class="YiffBrowser.BaseFramework.Views.Dialogs.XxxDialog"
	xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
	xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
	xmlns:c="clr-namespace:YiffBrowser.BaseFramework.Controls"
	xmlns:icons="http://schemas.rainbowwolfer.com/icons"
	Width="520"
	SizeToContent="Height"
	ResizeMode="NoResize"
	WindowStartupLocation="CenterOwner"
	Background="{DynamicResource RegionBrush}"
	Foreground="{DynamicResource PrimaryTextBrush}"
	SnapsToDevicePixels="True"
	UseLayoutRounding="True">
	<Grid Margin="20,16">
		<!-- Content -->
	</Grid>
</c:WindowBase>
```

Set `CaptionButtons = DialogCaptionButtons.HideMinimizeAndMaximize;` in code-behind when appropriate. Localize dialog titles, labels, and validation messages via `Locales/en.json` + `zh-Hans.json` (`{loc:Tr ...}` / `LocalizationService.Instance`), keep UI baseline/code/comments in English, use Tab indent + K&R braces + explicit types (no `var`), and keep all `FontSize` values strictly on the even-integer scale (`10 / 12 / 14 / 16 / 18 / 20...`).
