---
name: reference-enum-display
description: >-
  API reference for YiffBrowser.BaseFramework.Services.EnumDisplayService and AppStrings localization
  lookup. Use when displaying localized enum names in XAML ComboBox/TextBlock or C#.
---

# `EnumDisplayService` API Reference

**File**: `Source/YiffBrowser.BaseFramework/Services/EnumDisplayService.cs`  
**Namespace**: `YiffBrowser.BaseFramework.Services`

## How It Works
- Implements `IAppInitializeAsync` with `IntPriority.High`.
- Sets `EnumDisplayConverter.EnumDisplayManager = EnumDisplayManager` at startup.
- Internal `_EnumDisplayManager` inherits `EnumDisplayManagerWPF(typeof(AppStrings))`, reading localized display text from `Source/YiffBrowser.Strings/AppStrings.*.resx`.

## C# Usage
```csharp
using YiffBrowser.BaseFramework.Services;

string label = myEnumValue.GetEnumDisplay();
```

## XAML Usage
```xml
<TextBlock Text="{Binding SelectedMode, Converter={StaticResource EnumDisplayConverter}}"/>
```

When adding new enum values that appear in UI, add corresponding English (and localized) entries in `Source/YiffBrowser.Strings/AppStrings.*.resx`.
