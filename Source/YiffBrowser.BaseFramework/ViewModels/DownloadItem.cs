using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.ViewModels;

public class DownloadItem : BindableBase {
	private readonly Func<HttpClient> httpClientProvider;
	private readonly DownloadConcurrencyLimiter semaphore;
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(DownloadItem));
	private CancellationTokenSource? cts;
	private readonly Stopwatch downloadStopwatch = new();
	private long lastUiUpdateMs;

	// Distinguishes a hard cancel from a pause-triggered cancel.
	private bool isCanceling = false;
	// Tracks whether this DownloadItem created or wrote to DestinationPath so Cancel never deletes pre-existing untouched files.
	private bool hasWrittenToDestination = false;
	private string? statusKey;
	private string? completionReasonKey;
	private bool isSkippedCompletion;

	private HttpClient CurrentHttpClient => httpClientProvider();

	private static void PostToUi(Action action) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) {
			return;
		}
		if (dispatcher.CheckAccess()) {
			action();
		} else {
			_ = dispatcher.BeginInvoke(action);
		}
	}

	private static Task RunOnUiAsync(Action action) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) {
			return Task.CompletedTask;
		}
		if (dispatcher.CheckAccess()) {
			action();
			return Task.CompletedTask;
		}
		return dispatcher.InvokeAsync(action).Task;
	}

	public string FileUrl { get; }
	public string DestinationPath { get; private set; }
	public string FileName { get; private set; }
	public string DirectoryPath { get; private set; }
	public string? PreviewUrl { get; }
	public FileCollisionBehaviorType CollisionBehavior { get; }

	/// <summary>Download-root folder used for the on-disk index (batch destination).</summary>
	public string? IndexRootFolder { get; private set; }
	public string? IndexSite { get; private set; }
	public string? IndexItemId { get; private set; }
	public string? IndexMd5 { get; private set; }
	public DownloadedPostSnapshot? IndexMetadata { get; private set; }
	public MediaCacheKey? CacheKey { get; }
	public long ExpectedFileSize { get; }
	public string? SidecarTextContent { get; }

	public string FileSizeText {
		get => GetProperty(() => FileSizeText);
		private set => SetProperty(() => FileSizeText, value);
	}

	/// <summary>Short label on Completed items: "Downloaded" or "Skipped".</summary>
	public string CompletionSummary {
		get => GetProperty(() => CompletionSummary);
		private set => SetProperty(() => CompletionSummary, value);
	}

	/// <summary>Full completion detail for tooltip (e.g. skip reason).</summary>
	public string CompletionReason {
		get => GetProperty(() => CompletionReason);
		private set => SetProperty(() => CompletionReason, value);
	}

	/// <summary>When the item finished (completed, failed, or canceled).</summary>
	public DateTime? FinishedAt {
		get => GetProperty(() => FinishedAt);
		private set {
			if (SetProperty(() => FinishedAt, value)) {
				RaisePropertyChanged(() => StateBadgeToolTip);
			}
		}
	}

	/// <summary>Tooltip for the colored state badge: status + finished time.</summary>
	public string StateBadgeToolTip {
		get {
			string label = State.GetEnumDisplay();
			if (FinishedAt is DateTime finishedAt) {
				return $"{label}\n{finishedAt:yyyy-MM-dd HH:mm:ss}";
			}

			if (Status.EndDateTime != default) {
				return $"{label}\n{Status.EndDateTime:yyyy-MM-dd HH:mm:ss}";
			}

			return label;
		}
	}

	public void RefreshLocalization() {
		RaisePropertyChanged(() => StateBadgeToolTip);

		if (State == DownloadItemState.Completed) {
			CompletionSummary = LocalizationService.Instance.GetString(
				isSkippedCompletion ? LocKeys.Download_Status_Skipped : LocKeys.Download_Status_Downloaded);
			if (completionReasonKey != null) {
				CompletionReason = LocalizationService.Instance.GetString(completionReasonKey);
				Status.DownloadInfo = CompletionReason;
			}
		} else if (statusKey != null) {
			Status.DownloadInfo = LocalizationService.Instance.GetString(statusKey);
			if (State == DownloadItemState.Canceled) {
				Status.ErrorMessage = Status.DownloadInfo;
			}
		}
	}

	public LoadingStatus Status { get; } = new LoadingStatus();

	public bool IsActive => State is DownloadItemState.Pending or DownloadItemState.Downloading or DownloadItemState.Paused;
	public bool IsCompleted => State == DownloadItemState.Completed;
	public bool IsFailed => State is DownloadItemState.Error or DownloadItemState.Canceled;
	public bool IsFinished => IsCompleted || IsFailed;

	public DownloadItemState State {
		get => GetProperty(() => State);
		set {
			SetProperty(() => State, value);
			RaisePropertyChanged(() => IsActive);
			RaisePropertyChanged(() => IsCompleted);
			RaisePropertyChanged(() => IsFailed);
			RaisePropertyChanged(() => IsFinished);
			RaisePropertyChanged(() => StateBadgeToolTip);
			PauseCommand.RaiseCanExecuteChanged();
			ResumeCommand.RaiseCanExecuteChanged();
			RetryCommand.RaiseCanExecuteChanged();
			CancelCommand.RaiseCanExecuteChanged();
			RemoveFromListCommand.RaiseCanExecuteChanged();
			OpenFileCommand.RaiseCanExecuteChanged();
			OpenFolderCommand.RaiseCanExecuteChanged();
		}
	}

	public DelegateCommand PauseCommand => field ??= new DelegateCommand(Pause, CanPause);
	public AsyncCommand ResumeCommand => field ??= new AsyncCommand(ResumeAsync, CanResume);
	public AsyncCommand RetryCommand => field ??= new AsyncCommand(RetryAsync, CanRetry);
	public DelegateCommand CancelCommand => field ??= new DelegateCommand(Cancel, CanCancel);
	public DelegateCommand OpenFileCommand => field ??= new DelegateCommand(OpenFile, CanOpenFile);
	public DelegateCommand OpenFolderCommand => field ??= new DelegateCommand(OpenFolder, CanOpenFolder);
	public DelegateCommand RemoveFromListCommand => field ??= new DelegateCommand(RemoveFromList, () => IsFinished);
	public DelegateCommand CopyUrlCommand => field ??= new DelegateCommand(CopyUrl, FileUrl.IsNotBlank);
	public DelegateCommand CopyFilePathCommand => field ??= new DelegateCommand(CopyFilePath, DestinationPath.IsNotBlank);
	public DelegateCommand CopyFileNameCommand => field ??= new DelegateCommand(CopyFileName, FileName.IsNotBlank);

	public event EventHandler? RemoveRequested;

	internal DownloadItem(
		string fileUrl,
		string destinationPath,
		Func<HttpClient> httpClientProvider,
		DownloadConcurrencyLimiter semaphore,
		string? previewUrl = null,
		FileCollisionBehaviorType collisionBehavior = FileCollisionBehaviorType.SkipIfSameSize,
		string? indexRootFolder = null,
		string? indexSite = null,
		string? indexItemId = null,
		string? indexMd5 = null,
		MediaCacheKey? cacheKey = null,
		long expectedFileSize = 0,
		string? sidecarTextContent = null,
		DownloadedPostSnapshot? indexMetadata = null) {
		FileUrl = fileUrl;
		DestinationPath = destinationPath;
		FileName = Path.GetFileName(destinationPath);
		DirectoryPath = Path.GetDirectoryName(destinationPath) ?? string.Empty;
		PreviewUrl = previewUrl;
		IndexRootFolder = indexRootFolder;
		IndexSite = indexSite;
		IndexItemId = indexItemId;
		IndexMd5 = indexMd5;
		IndexMetadata = indexMetadata;
		CacheKey = cacheKey;
		ExpectedFileSize = Math.Max(0, expectedFileSize);
		SidecarTextContent = sidecarTextContent;
		this.httpClientProvider = httpClientProvider;
		this.semaphore = semaphore;
		CollisionBehavior = collisionBehavior;

		State = DownloadItemState.Pending;
		statusKey = LocKeys.Download_Status_PendingInQueue;
		Status.Initialize(LocalizationService.Instance.GetString(statusKey));
		Status.Progress = 0;
	}

	private static string? TryMapKnownStatusKey(string? text) => text switch {
		"Pending in Queue" => LocKeys.Download_Status_PendingInQueue,
		"Waiting for available slot" => LocKeys.Download_Status_WaitingForSlot,
		"Downloading" => LocKeys.Download_Status_Downloading,
		"Resuming" => LocKeys.Download_Status_Resuming,
		"Paused" => LocKeys.Download_Status_Paused,
		"Canceled" => LocKeys.Download_Status_Canceled,
		"Downloaded" => LocKeys.Download_Status_Downloaded,
		"Downloaded (from local cache)" => LocKeys.Download_Status_DownloadedFromCache,
		"Downloaded (resumed)" => LocKeys.Download_Status_DownloadedResumed,
		"Skipped" => LocKeys.Download_Status_Skipped,
		"Skipped: local file already complete" => LocKeys.Download_Status_SkippedAlreadyComplete,
		"Skipped: file already exists with the same size" => LocKeys.Download_Status_SkippedSameSize,
		"Skipped: file already exists" => LocKeys.Download_Status_SkippedExists,
		_ => null,
	};

	public void SetIndexInfo(string? indexRootFolder, string? indexSite, string? indexItemId, string? indexMd5) {
		IndexRootFolder = indexRootFolder;
		IndexSite = indexSite;
		IndexItemId = indexItemId;
		IndexMd5 = indexMd5;
	}

	/// <summary>Applies persisted state without starting a transfer. Active states become Paused.</summary>
	public void ApplyRestoredSnapshot(DownloadItemSnapshot snapshot) {
		DownloadItemState restoredState = snapshot.State switch {
			DownloadItemState.Pending or DownloadItemState.Downloading or DownloadItemState.Paused
				=> DownloadItemState.Paused,
			_ => snapshot.State,
		};

		CompletionSummary = snapshot.CompletionSummary ?? string.Empty;
		CompletionReason = snapshot.CompletionReason ?? string.Empty;
		FileSizeText = snapshot.FileSizeText ?? string.Empty;
		FinishedAt = snapshot.FinishedAt;

		State = restoredState;

		switch (restoredState) {
			case DownloadItemState.Paused:
				Status.ShowLoading = false;
				Status.Progress = snapshot.Progress ?? 0;
				string? mappedInfoKey = TryMapKnownStatusKey(snapshot.DownloadInfo);
				if (string.IsNullOrWhiteSpace(snapshot.DownloadInfo)
					|| mappedInfoKey is LocKeys.Download_Status_Downloading
						or LocKeys.Download_Status_Resuming
						or LocKeys.Download_Status_WaitingForSlot
						or LocKeys.Download_Status_PendingInQueue
						or LocKeys.Download_Status_Paused) {
					statusKey = LocKeys.Download_Status_Paused;
					Status.DownloadInfo = LocalizationService.Instance.GetString(statusKey);
				} else {
					statusKey = mappedInfoKey;
					Status.DownloadInfo = mappedInfoKey != null
						? LocalizationService.Instance.GetString(mappedInfoKey)
						: snapshot.DownloadInfo;
				}
				Status.SpeedText = "—";
				Status.EtaText = "—";
				Status.BytesPerSecond = 0;
				Status.BytesRemaining = 0;
				Status.ErrorMessage = string.Empty;
				break;

			case DownloadItemState.Completed:
				completionReasonKey = TryMapKnownStatusKey(snapshot.CompletionReason)
					?? TryMapKnownStatusKey(snapshot.DownloadInfo);
				string doneText = completionReasonKey != null
					? LocalizationService.Instance.GetString(completionReasonKey)
					: (snapshot.CompletionReason.IsNotBlank() ? snapshot.CompletionReason! : (snapshot.DownloadInfo ?? LocalizationService.Instance.GetString(LocKeys.Download_Status_Downloaded)));
				Status.Done(doneText);
				Status.Progress = snapshot.Progress ?? 100;
				if (FinishedAt is DateTime finishedAt) {
					Status.EndDateTime = finishedAt;
				} else {
					FinishedAt = Status.EndDateTime;
				}

				if (FileSizeText.IsBlank()) {
					RefreshFileSizeText();
				}

				isSkippedCompletion = (CompletionReason?.StartsWith("Skipped", StringComparison.OrdinalIgnoreCase) ?? false)
					|| string.Equals(CompletionSummary, "Skipped", StringComparison.OrdinalIgnoreCase)
					|| completionReasonKey is LocKeys.Download_Status_Skipped
						or LocKeys.Download_Status_SkippedAlreadyComplete
						or LocKeys.Download_Status_SkippedSameSize
						or LocKeys.Download_Status_SkippedExists;
				if (CompletionSummary.IsBlank() || isSkippedCompletion || string.Equals(CompletionSummary, "Downloaded", StringComparison.OrdinalIgnoreCase)) {
					CompletionSummary = LocalizationService.Instance.GetString(
						isSkippedCompletion ? LocKeys.Download_Status_Skipped : LocKeys.Download_Status_Downloaded);
				}
				if (completionReasonKey != null) {
					CompletionReason = doneText;
				}
				break;

			case DownloadItemState.Error:
			case DownloadItemState.Canceled:
				if (restoredState == DownloadItemState.Canceled) {
					statusKey = LocKeys.Download_Status_Canceled;
					string canceledText = LocalizationService.Instance.GetString(statusKey);
					Status.ErrorClose(canceledText, canceledText);
				} else {
					Status.ErrorClose(
						snapshot.ErrorMessage.IsNotBlank() ? snapshot.ErrorMessage! : (snapshot.DownloadInfo ?? restoredState.GetEnumDisplay()),
						snapshot.ErrorMessage);
				}
				Status.Progress = snapshot.Progress;
				if (FinishedAt is DateTime failedAt) {
					Status.EndDateTime = failedAt;
				} else {
					FinishedAt = Status.EndDateTime;
				}
				break;
		}
	}

	public DownloadItemSnapshot ToSnapshot() => new() {
		FileUrl = FileUrl,
		DestinationPath = DestinationPath,
		PreviewUrl = PreviewUrl,
		State = State,
		Progress = Status.Progress,
		DownloadInfo = Status.DownloadInfo,
		ErrorMessage = Status.ErrorMessage,
		CompletionSummary = CompletionSummary,
		CompletionReason = CompletionReason,
		FileSizeText = FileSizeText,
		CollisionBehavior = CollisionBehavior,
		IndexRootFolder = IndexRootFolder,
		IndexSite = IndexSite,
		IndexItemId = IndexItemId,
		IndexMd5 = IndexMd5,
		IndexMetadata = IndexMetadata,
		CacheKey = CacheKey,
		ExpectedFileSize = ExpectedFileSize,
		SidecarTextContent = SidecarTextContent,
		FinishedAt = FinishedAt,
	};

	public async Task StartDownloadAsync() {
		CancellationTokenSource? oldCts = cts;
		cts = new CancellationTokenSource();
		oldCts?.Dispose();
		CancellationToken token = cts.Token;
		bool isSemaphoreAcquired = false;

		isCanceling = false;

		// Keep prior progress while waiting/resuming so the bar does not jump back to 0.
		double? preservedProgress = Status.Progress is > 0 ? Status.Progress : null;
		string? preservedInfo = Status.DownloadInfo;
		long existingLength = GetExistingFileLength();
		bool isResume = existingLength > 0 && preservedProgress is > 0;
		if (isResume) {
			hasWrittenToDestination = true;
		}

		try {
			// Stay Pending while queued for a slot; only flip to Downloading once transfer starts.
			PostToUi(() => {
				State = DownloadItemState.Pending;
				statusKey = LocKeys.Download_Status_WaitingForSlot;
				Status.Initialize(LocalizationService.Instance.GetString(statusKey));
				ApplyPreservedProgress(preservedProgress, preservedInfo, existingLength);
			});

			await semaphore.WaitAsync(token).ConfigureAwait(false);
			isSemaphoreAcquired = true;

			existingLength = GetExistingFileLength();
			isResume = existingLength > 0 && preservedProgress is > 0;

			if (!isResume && File.Exists(DestinationPath)) {
				bool handled = await TryHandleExistingFileAsync(token).ConfigureAwait(false);
				if (handled) {
					return;
				}

				existingLength = GetExistingFileLength();
			}

			if (TryCompleteFromLocalCache(token, out long cachedBytes)) {
				NetworkTrafficService.Instance?.RecordCacheHit(cachedBytes);
				hasWrittenToDestination = false;
				await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_DownloadedFromCache, skipped: false)).ConfigureAwait(false);
				return;
			}

			PostToUi(() => {
				State = DownloadItemState.Downloading;
				statusKey = isResume && existingLength > 0
					? LocKeys.Download_Status_Resuming
					: LocKeys.Download_Status_Downloading;
				Status.Initialize(LocalizationService.Instance.GetString(statusKey));
				ApplyPreservedProgress(preservedProgress, preservedInfo, existingLength);
			});
			downloadStopwatch.Restart();
			lastUiUpdateMs = 0;

			using HttpRequestMessage request = new(HttpMethod.Get, FileUrl);
			ApplyUserAgent(request);
			// A file kept by the collision check is not ours to append to; only our own partial is.
			bool requestRange = isResume && existingLength > 0;
			if (requestRange) {
				request.Headers.Range = new RangeHeaderValue(existingLength, null);
			}

			string trafficSite = NetworkTrafficService.ResolveSiteFromHint(FileUrl);
			NetworkTrafficService.Instance.RecordRequest(TrafficCategory.Downloads, FileUrl);
			using IDisposable transferLease = NetworkTrafficService.Instance.TrackActiveTransfer();

			using HttpResponseMessage response = await CurrentHttpClient
				.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
				.ConfigureAwait(false);

			long startOffset = 0;
			long? totalBytes = null;

			if (requestRange && response.StatusCode == HttpStatusCode.PartialContent) {
				// Server accepted Range — continue from existing bytes.
				startOffset = existingLength;
				if (response.Content.Headers.ContentRange?.Length is long totalLength) {
					totalBytes = totalLength;
				} else if (response.Content.Headers.ContentLength is long contentLength) {
					totalBytes = existingLength + contentLength;
				}
			} else if (requestRange && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) {
				// 416: only treat as complete when sizes match exactly; an oversized file is corrupt/mismatched.
				if (response.Content.Headers.ContentRange?.Length is long completeLength && existingLength == completeLength) {
					await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_SkippedAlreadyComplete, skipped: true)).ConfigureAwait(false);
					return;
				}

				response.EnsureSuccessStatusCode();
			} else {
				// 200 OK: full body. Restart from byte 0 even if a range was requested.
				response.EnsureSuccessStatusCode();
				startOffset = 0;
				totalBytes = response.Content.Headers.ContentLength;

				// Skip-if-same-size when we only learned remote size from GET.
				if (!isResume
					&& CollisionBehavior == FileCollisionBehaviorType.SkipIfSameSize
					&& existingLength > 0
					&& totalBytes is long remoteSize
					&& existingLength == remoteSize) {
					await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_SkippedSameSize, skipped: true)).ConfigureAwait(false);
					return;
				}
			}

			using Stream contentStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
			await using FileStream fileStream = CreateDestinationStream(startOffset);
			hasWrittenToDestination = true;

			byte[] buffer = new byte[65536];
			long totalRead = startOffset;
			int readBytes;

			// Speed should reflect the current transfer, not include already-downloaded bytes.
			long sessionStartOffset = startOffset;

			// Sync bar to resumed offset as soon as total size is known.
			if (startOffset > 0) {
				UpdateProgress(totalRead, totalBytes, sessionStartOffset);
				if (preservedProgress is > 0) {
					PostToUi(() => Status.Progress ??= preservedProgress);
				}
			}

			while ((readBytes = await contentStream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0) {
				NetworkTrafficService.Instance.RecordDownloadBytes(TrafficCategory.Downloads, trafficSite, readBytes);
				await fileStream.WriteAsync(buffer.AsMemory(0, readBytes), token).ConfigureAwait(false);
				totalRead += readBytes;
				UpdateProgress(totalRead, totalBytes, sessionStartOffset);
			}

			hasWrittenToDestination = false;
			await RunOnUiAsync(() => MarkCompleted(
				startOffset > 0 ? LocKeys.Download_Status_DownloadedResumed : LocKeys.Download_Status_Downloaded,
				skipped: false)).ConfigureAwait(false);
		} catch (OperationCanceledException) {
			if (isCanceling) {
				DeleteIncompleteFile();
				await RunOnUiAsync(() => {
					statusKey = LocKeys.Download_Status_Canceled;
					completionReasonKey = null;
					isSkippedCompletion = false;
					CompletionSummary = string.Empty;
					CompletionReason = string.Empty;
					FinishedAt = DateTime.Now;
					string canceledText = LocalizationService.Instance.GetString(statusKey);
					Status.ErrorClose(canceledText, canceledText);
					State = DownloadItemState.Canceled;
				}).ConfigureAwait(false);
			} else {
				await RunOnUiAsync(() => {
					Status.SpeedText = "—";
					Status.EtaText = "—";
					Status.BytesPerSecond = 0;
					Status.ShowLoading = false;
					// Keep determinate progress (0 if nothing transferred yet) — never leave indeterminate after pause.
					Status.Progress ??= 0;
					if (string.IsNullOrWhiteSpace(Status.DownloadInfo)
						|| statusKey is LocKeys.Download_Status_Downloading
							or LocKeys.Download_Status_Resuming
							or LocKeys.Download_Status_WaitingForSlot
							or LocKeys.Download_Status_PendingInQueue) {
						statusKey = LocKeys.Download_Status_Paused;
						Status.DownloadInfo = LocalizationService.Instance.GetString(statusKey);
					}
					State = DownloadItemState.Paused;
				}).ConfigureAwait(false);
			}
		} catch (Exception ex) {
			await RunOnUiAsync(() => {
				CompletionSummary = string.Empty;
				CompletionReason = string.Empty;
				FinishedAt = DateTime.Now;
				Status.ErrorClose(ex.Message, ex.ToString());
				State = DownloadItemState.Error;
			}).ConfigureAwait(false);
		} finally {
			downloadStopwatch.Stop();
			if (isSemaphoreAcquired) {
				semaphore.Release();
			}
		}
	}

	/// <returns>True if the item was completed/skipped and the download should stop.</returns>
	private async Task<bool> TryHandleExistingFileAsync(CancellationToken token) {
		long localLength = GetExistingFileLength();
		if (localLength <= 0 && !File.Exists(DestinationPath)) {
			return false;
		}

		switch (CollisionBehavior) {
			case FileCollisionBehaviorType.Skip:
				await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_SkippedExists, skipped: true)).ConfigureAwait(false);
				return true;

			case FileCollisionBehaviorType.SkipIfSameSize: {
				if (ExpectedFileSize > 0) {
					if (localLength == ExpectedFileSize) {
						await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_SkippedSameSize, skipped: true)).ConfigureAwait(false);
						return true;
					}

					TryDeleteDestination();
					return false;
				}

				long? remoteSize = await TryGetRemoteContentLengthAsync(token).ConfigureAwait(false);
				if (remoteSize is long size) {
					if (localLength == size) {
						await RunOnUiAsync(() => MarkCompleted(LocKeys.Download_Status_SkippedSameSize, skipped: true)).ConfigureAwait(false);
						return true;
					}

					TryDeleteDestination();
					return false;
				}

				// HEAD failed: keep the local file and let GET compare sizes.
				return false;
			}

			case FileCollisionBehaviorType.Overwrite:
				TryDeleteDestination();
				return false;

			case FileCollisionBehaviorType.AutoRename:
				await RunOnUiAsync(ApplyUniqueDestinationPath).ConfigureAwait(false);
				return false;

			default:
				return false;
		}
	}

	private async Task<long?> TryGetRemoteContentLengthAsync(CancellationToken token) {
		try {
			using HttpRequestMessage request = new(HttpMethod.Head, FileUrl);
			ApplyUserAgent(request);
			NetworkTrafficService.Instance.RecordRequest(TrafficCategory.Downloads, FileUrl);
			using HttpResponseMessage response = await CurrentHttpClient
				.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
				.ConfigureAwait(false);
			if (response.IsSuccessStatusCode && response.Content.Headers.ContentLength is long length) {
				return length;
			}
		} catch (OperationCanceledException) when (token.IsCancellationRequested) {
			throw;
		} catch (Exception ex) {
			Log.Warn(ex, "HEAD request failed for collision check: {Url}", FileUrl);
			Debug.WriteLine($"HEAD request failed for collision check: {ex.Message}");
		}

		return null;
	}

	private static void ApplyUserAgent(HttpRequestMessage request) {
		try {
			request.Headers.UserAgent.ParseAdd(NetCode.UserAgent);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private void ApplyUniqueDestinationPath() {
		string uniquePath = GetAvailablePath(DestinationPath);
		if (uniquePath == DestinationPath) {
			return;
		}

		DestinationPath = uniquePath;
		FileName = Path.GetFileName(uniquePath);
		DirectoryPath = Path.GetDirectoryName(uniquePath) ?? string.Empty;
		RaisePropertyChanged(nameof(DestinationPath));
		RaisePropertyChanged(nameof(FileName));
		RaisePropertyChanged(nameof(DirectoryPath));
	}

	private static string GetAvailablePath(string path) {
		if (!File.Exists(path)) {
			return path;
		}

		string? directory = Path.GetDirectoryName(path);
		string name = Path.GetFileNameWithoutExtension(path);
		string extension = Path.GetExtension(path);

		for (int i = 1; i < 10_000; i++) {
			string candidate = Path.Combine(directory ?? string.Empty, $"{name} ({i}){extension}");
			if (!File.Exists(candidate)) {
				return candidate;
			}
		}

		return Path.Combine(directory ?? string.Empty, $"{name} ({Guid.NewGuid():N}){extension}");
	}

	private void TryDeleteDestination() {
		try {
			if (File.Exists(DestinationPath)) {
				File.Delete(DestinationPath);
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to delete existing file before overwrite: {ex.Message}");
		}
	}

	private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

	public static string GetSidecarFilePath(string mediaDestinationPath) =>
		Path.ChangeExtension(mediaDestinationPath, ".txt");

	internal void TryWriteSidecarFile(bool overwriteExisting) {
		if (string.IsNullOrWhiteSpace(SidecarTextContent) || string.IsNullOrWhiteSpace(DestinationPath)) {
			return;
		}

		try {
			string sidecarPath = GetSidecarFilePath(DestinationPath);
			if (!overwriteExisting && File.Exists(sidecarPath)) {
				return;
			}

			string? dir = Path.GetDirectoryName(sidecarPath);
			if (!string.IsNullOrEmpty(dir)) {
				Directory.CreateDirectory(dir);
			}

			string partial = $"{sidecarPath}.{Guid.NewGuid():N}.part";
			try {
				File.WriteAllText(partial, SidecarTextContent, Utf8NoBom);
				File.Move(partial, sidecarPath, overwrite: true);
			} catch {
				try {
					if (File.Exists(partial)) {
						File.Delete(partial);
					}
				} catch {
				}
				throw;
			}
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
			Log.Warn(ex, "Failed to write tag sidecar for {Path}", DestinationPath);
		}
	}

	private void MarkCompleted(string reasonKey, bool skipped) {
		TryWriteSidecarFile(overwriteExisting: !skipped || CollisionBehavior == FileCollisionBehaviorType.Overwrite);
		isSkippedCompletion = skipped;
		statusKey = null;
		completionReasonKey = reasonKey;
		string reason = LocalizationService.Instance.GetString(reasonKey);
		CompletionSummary = LocalizationService.Instance.GetString(
			skipped ? LocKeys.Download_Status_Skipped : LocKeys.Download_Status_Downloaded);
		CompletionReason = reason;
		FinishedAt = DateTime.Now;
		RefreshFileSizeText();
		Status.Done(reason);
		State = DownloadItemState.Completed;
	}

	private void RefreshFileSizeText() {
		try {
			if (File.Exists(DestinationPath)) {
				FileSizeText = new FileInfo(DestinationPath).Length.FileSizeToKB();
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to read file size: {ex.Message}");
		}
	}

	private void ApplyPreservedProgress(double? preservedProgress, string? preservedInfo, long existingLength) {
		if (preservedProgress is > 0) {
			Status.Progress = preservedProgress;
			if (existingLength > 0
				&& preservedInfo.IsNotBlank()
				&& TryMapKnownStatusKey(preservedInfo) is not (LocKeys.Download_Status_WaitingForSlot
					or LocKeys.Download_Status_Resuming
					or LocKeys.Download_Status_Downloading
					or LocKeys.Download_Status_PendingInQueue
					or LocKeys.Download_Status_Paused)) {
				Status.DownloadInfo = preservedInfo;
			}
		} else {
			Status.Progress = 0;
		}
	}

	private FileStream CreateDestinationStream(long startOffset) {
		if (startOffset > 0) {
			FileStream stream = new(DestinationPath, FileMode.Open, FileAccess.Write, FileShare.None, 8192, true);
			stream.Seek(startOffset, SeekOrigin.Begin);
			return stream;
		}

		return new FileStream(DestinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
	}

	private long GetExistingFileLength() {
		try {
			if (File.Exists(DestinationPath)) {
				long length = new FileInfo(DestinationPath).Length;
				if (length > 0) {
					return length;
				}
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to read partial download length: {ex.Message}");
		}

		return 0;
	}

	private void UpdateProgress(long totalRead, long? totalBytes, long sessionStartOffset) {
		long elapsedMs = downloadStopwatch.ElapsedMilliseconds;
		bool isComplete = totalBytes.HasValue && totalRead >= totalBytes.Value;
		if (!isComplete && elapsedMs - lastUiUpdateMs < 200) {
			return;
		}

		lastUiUpdateMs = elapsedMs;

		double seconds = Math.Max(downloadStopwatch.Elapsed.TotalSeconds, 0.001);
		long sessionBytes = Math.Max(0, totalRead - sessionStartOffset);
		double bytesPerSecond = sessionBytes / seconds;
		string speedText = FormatSpeed(bytesPerSecond);

		if (totalBytes.HasValue) {
			long remaining = Math.Max(0, totalBytes.Value - totalRead);
			double progress = Math.Clamp((double)totalRead / totalBytes.Value * 100, 0, 100);
			string info = $"{totalRead.FileSizeToKB()} / {totalBytes.Value.FileSizeToKB()}";
			string etaText = LoadingStatus.FormatEtaText(remaining, bytesPerSecond);
			statusKey = null;
			PostToUi(() => Status.SetProgress(progress, info, speedText, etaText, bytesPerSecond, remaining));
		} else {
			string info = LocalizationService.Instance.FormatNamed(LocKeys.Download_Status_DownloadedBytes, ("size", totalRead.FileSizeToKB()));
			statusKey = null;
			PostToUi(() => Status.SetProgress(null, info, speedText, "—", bytesPerSecond, 0));
		}
	}

	private static string FormatSpeed(double bytesPerSecond) {
		if (bytesPerSecond < 1) {
			return "—";
		}

		return $"{((long)bytesPerSecond).FileSizeToKB()}/s";
	}

	private void Pause() => cts?.Cancel();

	private bool CanPause() => State is DownloadItemState.Downloading or DownloadItemState.Pending;

	private async Task ResumeAsync() => await StartDownloadAsync();

	private bool CanResume() => State == DownloadItemState.Paused;

	private async Task RetryAsync() => await StartDownloadAsync();

	private bool CanRetry() => State is DownloadItemState.Error or DownloadItemState.Canceled;

	private void Cancel() {
		isCanceling = true;

		if (State is DownloadItemState.Pending or DownloadItemState.Downloading) {
			cts?.Cancel();
		} else {
			statusKey = LocKeys.Download_Status_Canceled;
			completionReasonKey = null;
			isSkippedCompletion = false;
			CompletionSummary = string.Empty;
			CompletionReason = string.Empty;
			FinishedAt = DateTime.Now;
			string canceledText = LocalizationService.Instance.GetString(statusKey);
			Status.ErrorClose(canceledText, canceledText);
			DeleteIncompleteFile();
			State = DownloadItemState.Canceled;
		}
	}

	private bool CanCancel() => State is not DownloadItemState.Completed and not DownloadItemState.Canceled;

	private void DeleteIncompleteFile() {
		if (!hasWrittenToDestination) {
			return;
		}
		hasWrittenToDestination = false;
		try {
			if (File.Exists(DestinationPath)) {
				File.Delete(DestinationPath);
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to delete cancelled file: {ex.Message}");
		}
	}

	internal bool TryCompleteFromLocalCache(CancellationToken token, out long copiedBytes) {
		copiedBytes = 0;
		if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(DestinationPath)) {
			return false;
		}

		try {
			if (CacheKey != null && MediaDiskCache.TryGetExistingFile(CacheKey, ExpectedFileSize, out string cachedFilePath)) {
				return TryCopyCachedFileAtomically(cachedFilePath, DestinationPath, out copiedBytes);
			}

			VideoCacheItem videoItem = VideoCacheService.Get(FileUrl, ExpectedFileSize, CacheKey);
			if (!videoItem.IsNull && videoItem.HasCompleted) {
				if (!string.IsNullOrWhiteSpace(videoItem.LocalPath) && File.Exists(videoItem.LocalPath)) {
					FileInfo localInfo = new(videoItem.LocalPath);
					if (localInfo.Length > 0 && (ExpectedFileSize <= 0 || localInfo.Length == ExpectedFileSize)) {
						return TryCopyCachedFileAtomically(videoItem.LocalPath, DestinationPath, out copiedBytes);
					}
				}

				using MemoryStream? videoStream = videoItem.CreateReadStream();
				if (videoStream != null && videoStream.Length > 0 && (ExpectedFileSize <= 0 || videoStream.Length == ExpectedFileSize)) {
					return TryWriteCachedStreamAtomically(videoStream, DestinationPath, out copiedBytes);
				}
			}

			BitmapCacheItem bitmapItem = BitmapCacheService.Get(FileUrl, CacheKey);
			if (!bitmapItem.IsNull && bitmapItem.HasCompleted && bitmapItem.GifImage != null) {
				using MemoryStream? gifStream = bitmapItem.GifImage.GetMemoryStream();
				if (gifStream != null && gifStream.Length > 0 && (ExpectedFileSize <= 0 || gifStream.Length == ExpectedFileSize)) {
					return TryWriteCachedStreamAtomically(gifStream, DestinationPath, out copiedBytes);
				}
			}
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			Log.Warn(ex, "Local cache reuse failed for {Path}, falling back to network", DestinationPath);
		}

		return false;
	}

	internal static bool TryCopyCachedFileAtomically(string sourceFilePath, string destinationPath, out long copiedBytes) {
		copiedBytes = 0;
		FileInfo sourceInfo = new(sourceFilePath);
		if (!sourceInfo.Exists || sourceInfo.Length <= 0) {
			return false;
		}

		string? dir = Path.GetDirectoryName(destinationPath);
		if (!string.IsNullOrEmpty(dir)) {
			Directory.CreateDirectory(dir);
		}

		string partial = $"{destinationPath}.{Guid.NewGuid():N}.part";
		try {
			File.Copy(sourceFilePath, partial, overwrite: true);
			File.Move(partial, destinationPath, overwrite: true);
			copiedBytes = sourceInfo.Length;
			return true;
		} catch {
			try {
				if (File.Exists(partial)) {
					File.Delete(partial);
				}
			} catch {
			}
			return false;
		}
	}

	private static bool TryWriteCachedStreamAtomically(Stream source, string destinationPath, out long copiedBytes) {
		copiedBytes = 0;
		string? dir = Path.GetDirectoryName(destinationPath);
		if (!string.IsNullOrEmpty(dir)) {
			Directory.CreateDirectory(dir);
		}

		string partial = $"{destinationPath}.{Guid.NewGuid():N}.part";
		try {
			source.Position = 0;
			using (FileStream fs = new(partial, FileMode.Create, FileAccess.Write, FileShare.None)) {
				source.CopyTo(fs);
			}
			long written = new FileInfo(partial).Length;
			if (written <= 0) {
				File.Delete(partial);
				return false;
			}
			File.Move(partial, destinationPath, overwrite: true);
			copiedBytes = written;
			return true;
		} catch {
			try {
				if (File.Exists(partial)) {
					File.Delete(partial);
				}
			} catch {
			}
			return false;
		}
	}

	private void OpenFile() {
		if (CanOpenFile()) {
			ExplorerFileHelper.TryOpenFile(DestinationPath);
		}
	}

	private bool CanOpenFile() => State == DownloadItemState.Completed && ExplorerFileHelper.CanAccessFile(DestinationPath);

	private void OpenFolder() {
		if (DestinationPath.IsNotBlank() && File.Exists(DestinationPath)) {
			if (ExplorerFileHelper.TryRevealInExplorer(DestinationPath)) {
				return;
			}
		}

		if (DirectoryPath.IsNotBlank()) {
			DirectoryPath.OpenPathInSystemDefault();
		}
	}

	private bool CanOpenFolder() => DirectoryPath.IsNotBlank() && (State == DownloadItemState.Completed || Directory.Exists(DirectoryPath));

	private void RemoveFromList() => RemoveRequested?.Invoke(this, EventArgs.Empty);

	private void CopyUrl() => FileUrl.CopyToClipboard();

	private void CopyFilePath() => DestinationPath.CopyToClipboard();

	private void CopyFileName() => FileName.CopyToClipboard();
}
