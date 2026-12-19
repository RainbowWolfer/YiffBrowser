---
name: reference-loading-status
description: >-
  API reference for YiffBrowser.BaseFramework.ViewModels.LoadingStatus (loading state, progress,
  speed/ETA formatting, HTTP maintenance/outage failure kinds). Use when binding or driving async
  loading UI in YiffBrowser.
---

# `LoadingStatus` API Reference

**File**: `Source/YiffBrowser.BaseFramework/ViewModels/LoadingStatus.cs`  
**Namespace**: `YiffBrowser.BaseFramework.ViewModels`  
**Base Class**: `DevExpress.Mvvm.BindableBase`

## Key Properties
| Property | Type | Purpose |
|---|---|---|
| `ShowLoading` | `bool` | Controls loading overlay visibility (bind `ProgressBar.IsIndeterminate` / `CircleProgressBar.IsIndeterminate` to active state, never hardcode `True`). |
| `DownloadInfo` | `string` | Status text shown in the loading indicator. |
| `SpeedText` / `EtaText` | `string` | Formatted transfer speed and remaining time (default `"—"`). |
| `BytesPerSecond` / `BytesRemaining` | `double` / `long` | Raw transfer metrics. |
| `Progress` | `double?` | `null` for indeterminate, `0..100` (or caller convention) for determinate. |
| `ErrorMessage` | `string` | Latest error message displayed to user. |
| `FailureKind` | `HttpFailureKind` | Raises `IsMaintenance`, `IsServerOutage`, `IsGenericError`. |
| `ServerMessage` / `RetryAfterSeconds` | `string?` / `int?` | Populated from `ApiRequestException`. |
| `ToolTip` | `string?` | Multi-line start/end/elapsed/speed/ETA summary. |
| `StartDateTime` / `EndDateTime` / `ElapsedTimeSpan` | `DateTime` / `TimeSpan` | Timing metadata. |

## Methods
- `Initialize(string downloadInfo = "Initializing")` — sets `ShowLoading = true`, resets errors/metrics, records `StartDateTime`.
- `SetProgress(double? progress, string downloadInfo, string speedText = "", string etaText = "", double bytesPerSecond = 0, long bytesRemaining = 0)` — keeps `ShowLoading = true`, updates metrics, elapsed time, and `ToolTip`.
- `Done(string downloadInfo = "Downloaded")` — sets `ShowLoading = false`, clears errors/metrics, records `EndDateTime`.
- `Error(string errorMessage, string? detail = null)` — keeps `ShowLoading = true` to display inline error state.
- `ErrorClose(string errorMessage, string? detail = null)` — records error, resets `FailureKind` / `ServerMessage` / `RetryAfterSeconds`, sets `ShowLoading = false`.
- `ErrorClose(Exception ex)` — inspects `ApiRequestException` to populate `FailureKind`, `ServerMessage`, `RetryAfterSeconds`, then sets `ShowLoading = false`.
- `static string FormatEtaText(long bytesRemaining, double bytesPerSecond)` — returns `"12s left"`, `"3m left"`, `"1h 05m left"`, or `"—"`.
