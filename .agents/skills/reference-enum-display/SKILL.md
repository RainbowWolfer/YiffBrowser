---
name: reference-enum-display
description: >-
  API reference for YiffBrowser.BaseFramework.Services.EnumDisplayService, JSON enum localization
  (Enum.<Type>.<Member>), and {loc:EnumItems}/{loc:EnumText} hot-switching XAML extensions.
  Use when displaying localized enum names in XAML ComboBox/TextBlock or C#.
---

# `EnumDisplayService` & Enum Localization Reference

**Files**:
- `Source/YiffBrowser.BaseFramework/Services/EnumDisplayService.cs`
- `Source/YiffBrowser.BaseFramework/Localization/EnumItemsExtension.cs`
- `Source/YiffBrowser.BaseFramework/Localization/EnumTextExtension.cs`
- `Source/YiffBrowser.Strings/Locales/{en,zh-Hans,furry}.json`

## How It Works
- `EnumDisplayService` sets `EnumDisplayConverter.EnumDisplayManager` at startup to `LocalizedEnumDisplayManager`, which resolves `Enum.<EnumTypeName>.<MemberName>` via `LocalizationService.Instance`.
- Legacy `AppStrings.*.resx` files have been removed; `en.json` and `zh-Hans.json` must keep 100% key alignment (enforced by `LocalizationIntegrityTests`).

## C# Usage
```csharp
using YiffBrowser.BaseFramework.Services;

string label = myEnumValue.GetEnumDisplay();
```

## XAML Usage (Zero-Restart Hot Switching)
```xml
<!-- xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework" -->
<!-- xmlns:str="clr-namespace:YiffBrowser.Strings;assembly=YiffBrowser.Strings" -->

<!-- ComboBox that hot-switches labels without clearing SelectedValue -->
<hc:ComboBox
	DisplayMemberPath="Display"
	SelectedValuePath="Value"
	ItemsSource="{loc:EnumItems EnumType={x:Type enums:SortBy}}"
	SelectedValue="{Binding Sort, Mode=TwoWay}"/>

<!-- Read-only enum display that hot-switches automatically -->
<TextBlock Text="{loc:EnumText Path=State}"/>
```

Prefer `{loc:EnumItems}` / `{loc:EnumText}` over static `EnumDisplayConverter` in XAML so labels refresh live when the user switches languages. When adding any new UI enum member, add `Enum.<Type>.<Member>` to both `en.json` and `zh-Hans.json` (and optionally `furry.json`).
