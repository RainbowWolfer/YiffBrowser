---
name: review-rules
description: >-
  Review YiffBrowser code or diffs against all AGENTS.md coding, WPF, HandyControl, Flyleaf,
  icon, shortcut, and session-safety rules. Use when the user asks to audit, review, or check
  rule compliance (review-rules).
---

# YiffBrowser Rule Compliance Review

Review the requested files or `git diff` against `AGENTS.md` and report concrete violations with exact `file:line`, severity, and minimal fix snippets.

## Checklist
| Severity | Area | What to Verify |
|---|---|---|
| High | Threading | No synchronous `Dispatcher.Invoke` in `Loaded`/`Resize` paths; use `CheckAccess()` or `_ = Dispatcher.BeginInvoke(...)`. No `GetService<T>()` / `DispatcherService` / `BindableBase.GetProperty` from background threads. |
| High | Window / Fullscreen | No runtime mutation of `Window.ResizeMode`; fullscreen uses `WindowBase.SetFullScreen` atomic Win32 path. |
| High | FlyleafHost | `ShowSurface()` / `HideSurface()` stay strictly paired; keyboard/mouse hooks track `Surface` and `Overlay` separately. |
| High | ContextMenu / Style | No direct `Click` / `Opened` event attributes on `<ContextMenu>` / `<MenuItem>` inside a `<Style>`. |
| High | ProgressBar Performance | No hardcoded `IsIndeterminate="True"`; HandyControl `ProgressBar` override in `FrameworkTheme.xaml` stays intact; unvirtualized `PostCardControl` keeps `IsInViewport` gating. |
| High | Session & Privacy | `AppProfileModel` / `ModuleSessionState` remain backward compatible; delayed-save services hook `E621SessionFlush.FlushAll()`; `SettingsPackageService` excludes passwords/API keys/tokens/`SyncedUser`. |
| High | Shortcuts | New hotkeys registered in `ShortcutActions.cs` with `ShortcutUI` hints and zero conflicts (`ShortcutSystemTests`). Global hotkeys keep cross-`PopupRoot` handling. |
| High | Icons (`RW.Icons 2.0.0`) | No `IconText`, no old `MarkupExtensions`, no raw Unicode glyphs. Uses `<icons:IconView/>` (`BasedOn="{StaticResource IconViewBaseStyle}"` on any inline `<Style>`), `<bf:HorizontalIconText/>`, or `bf:IconExtension.Icon`. Fluent icons use `*_Regular` / `*_Filled` / `*_Color` / `*_Light`; custom icons stay suffixless. `FluentGlyphMap.FromGlyph` retains v1 compatibility. |
| High | Touchscreen & DragDrop | All `dd:DragDrop.IsDragSource="True"` elements set `MinimumHorizontalDragDistance` / `MinimumVerticalDragDistance` (>= 10); custom `ScrollViewer` templates set `PanningMode` + `Stylus.IsFlicksEnabled="False"`; `TabControlEx` preserves single-container `IsSelected` sync; no hover-only / wheel-only dead ends or raw `VisualTreeHelper.GetParent` on `OriginalSource`. |
| High | Typography (`FontSize`) | All XAML and C# `FontSize` values (including `<Setter Property="FontSize">`, `<icons:IconView FontSize="..."/>`, and `DTextView` dynamic sizes) are strictly positive **even integers** (`10 / 12 / 14 / 16 / 18 / 20 / 24...`); zero `.5` fractional or odd font sizes (`TypographyRuleTests`). |
| High | Localization (i18n) | UI strings live in `Source/YiffBrowser.Strings/Locales/{en,zh-Hans,furry}.json` (`en.json` & `zh-Hans.json` parity, no legacy `.resx`). XAML uses `{loc:Tr}`, `{loc:TrFmt}` (`ArgN` must be `BindingBase`), `{loc:EnumItems}`, `{loc:EnumText}`; C# uses `WeakEventManager<ILocalizationService, LanguageChangedEventArgs>`. Never mutate `DefaultThreadCurrentCulture`; add `, Microsoft YaHei UI, Segoe UI` fallback when monospace fonts render localized text. |
| Medium | C# Style | Tab indent (width 4), CRLF, file-scoped `namespace`, K&R same-line `{`, explicit types (zero `var`), no redundant `this.`, 0 warnings / 0 errors. |
| Medium | Language & SFW | UI strings, identifiers, comments, logs, and `YiffBrowser` git commit messages in English; public docs/screenshots remain SFW. |
| Medium | Tests | Added/changed behavior has xUnit tests in `Source/Tests/YiffBrowser.E621.Tests/`. |

## Output Format
Present a compact Markdown table (`# | Severity | Area | Location | Issue | Fix`) and ask before applying non-trivial behavioral fixes.
