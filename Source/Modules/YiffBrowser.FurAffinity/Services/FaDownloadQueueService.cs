using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

public interface IFaWorkerHost {
	Task<bool> EnsureReadyAsync(CancellationToken cancellationToken);
	Task<bool> NavigateAndWaitAsync(string url, CancellationToken cancellationToken);
	Task<FaPageParseResult?> ParsePageAsync(CancellationToken cancellationToken);
	Task<FaMediaParseResult?> ParseMediaAsync(CancellationToken cancellationToken);
	Task<bool> DownloadMediaToFileAsync(string mediaUrl, string tempPartPath, CancellationToken cancellationToken);
	Task<byte[]?> FetchImageBytesAsync(string imageUrl, CancellationToken cancellationToken);
	Task<(FaMediaParseResult? Media, byte[]? CapturedImageBytes)> LoadSubmissionForPreviewAsync(string pageUrl, CancellationToken cancellationToken);
	string CurrentUrl { get; }
}

public sealed class FaDownloadQueueService {
	private readonly IFaSettingsService settingsService;
	private readonly IFaDownloadIndexService indexService;
	private readonly Dispatcher dispatcher;

	private IFaWorkerHost? workerHost;
	private CancellationTokenSource? jobCts;
	private readonly Queue<PendingSectionCrawl> pendingSections = new();
	private readonly Queue<FaQueueItem> pendingItems = new();
	private readonly HashSet<string> enqueuedOrSeenIds = new(StringComparer.OrdinalIgnoreCase);
	private readonly object seenIdsLock = new();
	private readonly ManualResetEventSlim pauseGate = new(initialState: true);

	private bool skipCurrentRequested;
	private bool isProcessing;

	public ObservableCollection<FaQueueItem> QueueItems { get; } = [];

	public event EventHandler? StateChanged;
	public event EventHandler<string>? SubmissionSaved;

	public FaWorkerState WorkerState { get; private set; } = FaWorkerState.Initializing;
	public string CurrentJobSummary { get; private set; } = string.Empty;
	public string CurrentUrl { get; private set; } = string.Empty;
	public int CurrentPageIndex { get; private set; }
	public int SavedCount { get; private set; }
	public int SkippedCount { get; private set; }
	public int FailedCount { get; private set; }
	public int TotalQueuedCount { get; private set; }
	public int CompletedOrDoneCount => SavedCount + SkippedCount + FailedCount;

	public FaDownloadQueueService(IFaSettingsService settingsService, IFaDownloadIndexService indexService, Dispatcher dispatcher) {
		this.settingsService = settingsService;
		this.indexService = indexService;
		this.dispatcher = dispatcher;
	}

	public void AttachWorkerHost(IFaWorkerHost host) {
		workerHost = host;
		if (WorkerState == FaWorkerState.Initializing) {
			SetState(FaWorkerState.Idle, string.Empty);
		}
	}

	public void EnqueueSection(string startUrl, bool includeScraps, bool followNextPages) {
		FaParsedSectionInfo info = FaPathBuilder.ParseSectionFromUrl(startUrl);
		if (info.Kind == FaSectionKind.Unknown) {
			return;
		}

		ResetBatchCountersIfIdleAndFinished();
		pendingSections.Enqueue(new PendingSectionCrawl(startUrl, info, followNextPages));
		if (includeScraps && info.Kind == FaSectionKind.Gallery) {
			string? scrapsUrl = FaPathBuilder.BuildScrapsUrl(info.Artist);
			if (!string.IsNullOrWhiteSpace(scrapsUrl)) {
				FaParsedSectionInfo scrapsInfo = new(FaSectionKind.Scraps, info.Artist, FaPathBuilder.DefaultScrapsFolder, null, 1);
				pendingSections.Enqueue(new PendingSectionCrawl(scrapsUrl, scrapsInfo, followNextPages));
			}
		}

		EnsureProcessingLoop();
	}

	public int EnqueueItems(IEnumerable<FaPageLinkDto> links, FaParsedSectionInfo sectionInfo) {
		ResetBatchCountersIfIdleAndFinished();
		FaSettingsModel settings = settingsService.Model;
		int added = 0;

		foreach (FaPageLinkDto link in links) {
			if (string.IsNullOrWhiteSpace(link.SubmissionId) || string.IsNullOrWhiteSpace(link.Url)) {
				continue;
			}
			bool addedId;
			lock (seenIdsLock) {
				addedId = enqueuedOrSeenIds.Add(link.SubmissionId);
			}
			if (!addedId) {
				continue;
			}

			string artist = string.IsNullOrWhiteSpace(sectionInfo.Artist) ? FaPathBuilder.UnknownArtistFolder : sectionInfo.Artist;
			string section = string.IsNullOrWhiteSpace(sectionInfo.SectionFolderName) ? FaPathBuilder.DefaultGalleryFolder : sectionInfo.SectionFolderName;
			string previewRel = FaPathBuilder.BuildRelativePath(settings, link.SubmissionId, artist, section, link.Title, "jpg");

			FaQueueItem item = new() {
				SubmissionId = link.SubmissionId,
				PageUrl = link.Url,
				Artist = artist,
				SectionFolderName = section,
				Title = link.Title,
				DisplayPath = previewRel,
				State = FaQueueItemState.Pending,
				StatusText = "Pending",
			};
			pendingItems.Enqueue(item);
			InsertQueueItemOnUi(item);
			TotalQueuedCount++;
			added++;
		}

		if (added > 0) {
			NotifyState();
			EnsureProcessingLoop();
		}
		return added;
	}

	public void Pause() {
		if (WorkerState == FaWorkerState.Running) {
			pauseGate.Reset();
			SetState(FaWorkerState.Paused, CurrentJobSummary);
		}
	}

	public void Resume() {
		if (WorkerState is FaWorkerState.Paused or FaWorkerState.NeedsVerification) {
			pauseGate.Set();
			SetState(FaWorkerState.Running, CurrentJobSummary);
		}
	}

	public void SkipCurrent() {
		skipCurrentRequested = true;
		if (WorkerState is FaWorkerState.Paused or FaWorkerState.NeedsVerification) {
			pauseGate.Set();
			SetState(FaWorkerState.Running, CurrentJobSummary);
		}
	}

	public void CancelAll() {
		pendingSections.Clear();
		lock (seenIdsLock) {
			while (pendingItems.Count > 0) {
				FaQueueItem queued = pendingItems.Dequeue();
				_ = enqueuedOrSeenIds.Remove(queued.SubmissionId);
			}
		}
		skipCurrentRequested = false;
		pauseGate.Set();
		jobCts?.Cancel();

		RunOnUi(() => {
			foreach (FaQueueItem item in QueueItems) {
				if (item.State is FaQueueItemState.Pending or FaQueueItemState.Downloading) {
					item.State = FaQueueItemState.Cancelled;
					item.StatusText = "Cancelled";
					ReleaseSeenId(item.SubmissionId);
				}
			}
		});
		SetState(FaWorkerState.Idle, string.Empty);
	}

	public void ClearCompletedAndSkipped() {
		RunOnUi(() => {
			for (int i = QueueItems.Count - 1; i >= 0; i--) {
				if (QueueItems[i].State is FaQueueItemState.Completed or FaQueueItemState.Skipped or FaQueueItemState.Cancelled or FaQueueItemState.Failed) {
					QueueItems.RemoveAt(i);
				}
			}
			if (QueueItems.Count == 0 && WorkerState == FaWorkerState.Idle) {
				TotalQueuedCount = 0;
				SavedCount = 0;
				SkippedCount = 0;
				FailedCount = 0;
			}
			NotifyState();
		});
	}

	private void ResetBatchCountersIfIdleAndFinished() {
		if (!isProcessing && WorkerState == FaWorkerState.Idle && pendingItems.Count == 0 && pendingSections.Count == 0) {
			TotalQueuedCount = 0;
			SavedCount = 0;
			SkippedCount = 0;
			FailedCount = 0;
		}
	}

	private void EnsureProcessingLoop() {
		if (isProcessing || workerHost == null) {
			return;
		}

		isProcessing = true;
		jobCts?.Dispose();
		jobCts = new CancellationTokenSource();
		pauseGate.Set();
		skipCurrentRequested = false;
		CancellationToken token = jobCts.Token;

		_ = Task.Run(() => ProcessLoopAsync(token), token);
	}

	private async Task ProcessLoopAsync(CancellationToken token) {
		try {
			IFaWorkerHost? host = workerHost;
			if (host == null) {
				return;
			}

			SetState(FaWorkerState.Running, "Preparing worker...");
			bool ready = await host.EnsureReadyAsync(token).ConfigureAwait(false);
			if (!ready) {
				SetState(FaWorkerState.Error, "Worker initialization failed");
				return;
			}

			while (!token.IsCancellationRequested) {
				await WaitWhilePausedAsync(token).ConfigureAwait(false);

				if (pendingItems.Count > 0) {
					FaQueueItem nextItem = pendingItems.Dequeue();
					await ProcessItemAsync(host, nextItem, token).ConfigureAwait(false);

					int delayMs = Math.Clamp(settingsService.Model.ItemDelayMs, FaSettingsModel.MinItemDelayMs, FaSettingsModel.MaxItemDelayMs);
					if (delayMs > 0 && (pendingItems.Count > 0 || pendingSections.Count > 0)) {
						await Task.Delay(delayMs, token).ConfigureAwait(false);
					}
					continue;
				}

				if (pendingSections.Count > 0) {
					PendingSectionCrawl section = pendingSections.Dequeue();
					await CrawlSectionAsync(host, section, token).ConfigureAwait(false);
					continue;
				}

				break;
			}

			SetState(FaWorkerState.Idle, string.Empty);
		} catch (OperationCanceledException) {
			SetState(FaWorkerState.Idle, string.Empty);
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FaDownloadQueueService)).Error(ex, "FA worker loop failed");
			SetState(FaWorkerState.Error, ex.Message);
		} finally {
			isProcessing = false;
			NotifyState();
		}
	}

	private async Task CrawlSectionAsync(IFaWorkerHost host, PendingSectionCrawl section, CancellationToken token) {
		string? nextUrl = section.StartUrl;
		int maxPages = Math.Clamp(settingsService.Model.MaxPagesPerJob, FaSettingsModel.MinMaxPages, FaSettingsModel.MaxMaxPages);
		int pageCounter = 0;

		while (!string.IsNullOrWhiteSpace(nextUrl) && pageCounter < maxPages) {
			token.ThrowIfCancellationRequested();
			await WaitWhilePausedAsync(token).ConfigureAwait(false);

			pageCounter++;
			CurrentPageIndex = pageCounter;
			CurrentUrl = nextUrl;
			SetState(FaWorkerState.Running, $"{section.Info.Artist}\\{section.Info.SectionFolderName} · p.{pageCounter}");

			bool navigated = await host.NavigateAndWaitAsync(nextUrl, token).ConfigureAwait(false);
			if (!navigated) {
				AppLogService.Instance?.For(nameof(FaDownloadQueueService)).Warn("FA worker failed to navigate to {Url}", nextUrl);
				break;
			}

			FaPageParseResult? parsed = await host.ParsePageAsync(token).ConfigureAwait(false);
			if (parsed == null) {
				break;
			}

			if (parsed.IsVerificationPage) {
				await HandleVerificationPauseAsync(nextUrl, token).ConfigureAwait(false);
				if (skipCurrentRequested) {
					skipCurrentRequested = false;
					break;
				}
				pageCounter--;
				continue;
			}

			FaParsedSectionInfo currentSection = FaPathBuilder.ParseSectionFromUrl(nextUrl);
			if (currentSection.Kind == FaSectionKind.Unknown) {
				currentSection = section.Info;
			}

			EnqueueItems(parsed.List, currentSection);

			while (pendingItems.Count > 0) {
				token.ThrowIfCancellationRequested();
				await WaitWhilePausedAsync(token).ConfigureAwait(false);
				FaQueueItem item = pendingItems.Dequeue();
				await ProcessItemAsync(host, item, token).ConfigureAwait(false);

				int delayMs = Math.Clamp(settingsService.Model.ItemDelayMs, FaSettingsModel.MinItemDelayMs, FaSettingsModel.MaxItemDelayMs);
				if (delayMs > 0 && pendingItems.Count > 0) {
					await Task.Delay(delayMs, token).ConfigureAwait(false);
				}
			}

			bool shouldFollow = section.FollowNextPages && settingsService.Model.FollowNextPages;
			if (!shouldFollow || string.IsNullOrWhiteSpace(parsed.NextPageUrl) || string.Equals(parsed.NextPageUrl, nextUrl, StringComparison.OrdinalIgnoreCase)) {
				break;
			}

			nextUrl = parsed.NextPageUrl;
		}
	}

	private async Task ProcessItemAsync(IFaWorkerHost host, FaQueueItem item, CancellationToken token) {
		FaSettingsModel settings = settingsService.Model;
		string rootFolder = settingsService.GetEffectiveDownloadFolder();

		if (settings.SkipIndexedSubmissions && indexService.IsDownloaded(item.SubmissionId)) {
			string? existingPath = indexService.TryResolveExistingFilePath(item.SubmissionId);
			MarkItem(item, FaQueueItemState.Skipped, "Skipped", savedFilePath: existingPath ?? string.Empty);
			SkippedCount++;
			NotifyState();
			return;
		}

		CurrentUrl = item.PageUrl;
		CurrentJobSummary = $"{CompletedOrDoneCount + 1}/{Math.Max(1, TotalQueuedCount)} · {item.Artist}\\{item.SectionFolderName} · #{item.SubmissionId}";
		MarkItem(item, FaQueueItemState.Downloading, "Loading");
		NotifyState();

		try {
			bool navigated = await host.NavigateAndWaitAsync(item.PageUrl, token).ConfigureAwait(false);
			token.ThrowIfCancellationRequested();
			if (!navigated) {
				MarkItem(item, FaQueueItemState.Failed, "Failed", "Navigation failed");
				FailedCount++;
				return;
			}

			FaMediaParseResult? media = await host.ParseMediaAsync(token).ConfigureAwait(false);
			token.ThrowIfCancellationRequested();
			if (media == null) {
				MarkItem(item, FaQueueItemState.Failed, "Failed", "Media link not found");
				FailedCount++;
				return;
			}

			if (media.IsVerificationPage) {
				await HandleVerificationPauseAsync(item.PageUrl, token).ConfigureAwait(false);
				if (skipCurrentRequested) {
					skipCurrentRequested = false;
					MarkItem(item, FaQueueItemState.Skipped, "Skipped");
					SkippedCount++;
					return;
				}
				media = await host.ParseMediaAsync(token).ConfigureAwait(false);
				token.ThrowIfCancellationRequested();
				if (media == null || string.IsNullOrWhiteSpace(media.Url)) {
					MarkItem(item, FaQueueItemState.Failed, "Failed", "Verification retry failed");
					FailedCount++;
					return;
				}
			}

			if (string.IsNullOrWhiteSpace(media.Url)) {
				MarkItem(item, FaQueueItemState.Failed, "Failed", "Media URL empty");
				FailedCount++;
				return;
			}

			string artist = string.IsNullOrWhiteSpace(media.Author) ? item.Artist : media.Author;
			string submissionId = string.IsNullOrWhiteSpace(media.SubmissionId) ? item.SubmissionId : media.SubmissionId;
			string relativePath = FaPathBuilder.BuildRelativePath(
				settings,
				submissionId,
				artist,
				item.SectionFolderName,
				media.Filename,
				media.Extension);
			string destPath = FaPathBuilder.BuildFullPath(rootFolder, relativePath);

			RunOnUi(() => {
				item.Artist = artist;
				item.Title = media.Title;
				item.DisplayPath = relativePath;
			});

			if (File.Exists(destPath) && !settings.OverwriteExisting) {
				indexService.Upsert(new FaDownloadRecord {
					SubmissionId = submissionId,
					MediaUrl = media.Url,
					PageUrl = item.PageUrl,
					Artist = artist,
					Section = item.SectionFolderName,
					Title = media.Title,
					FileName = Path.GetFileName(destPath),
					RelativePath = relativePath,
					FileSize = new FileInfo(destPath).Length,
					DownloadedAtUtc = DateTime.UtcNow,
				});
				MarkItem(item, FaQueueItemState.Skipped, "Skipped", savedFilePath: destPath);
				SkippedCount++;
				SubmissionSaved?.Invoke(this, submissionId);
				return;
			}

			string? destDir = Path.GetDirectoryName(destPath);
			if (!string.IsNullOrWhiteSpace(destDir)) {
				Directory.CreateDirectory(destDir);
			}

			string partPath = destPath + ".part";
			TryDeleteFile(partPath);

			bool downloaded = await host.DownloadMediaToFileAsync(media.Url, partPath, token).ConfigureAwait(false);
			token.ThrowIfCancellationRequested();
			if (!downloaded || !File.Exists(partPath) || new FileInfo(partPath).Length == 0) {
				TryDeleteFile(partPath);
				MarkItem(item, FaQueueItemState.Failed, "Failed", "WebView download returned empty file");
				FailedCount++;
				return;
			}

			File.Move(partPath, destPath, overwrite: true);
			long finalSize = new FileInfo(destPath).Length;

			indexService.Upsert(new FaDownloadRecord {
				SubmissionId = submissionId,
				MediaUrl = media.Url,
				PageUrl = item.PageUrl,
				Artist = artist,
				Section = item.SectionFolderName,
				Title = media.Title,
				FileName = Path.GetFileName(destPath),
				RelativePath = relativePath,
				FileSize = finalSize,
				DownloadedAtUtc = DateTime.UtcNow,
			});

			MarkItem(item, FaQueueItemState.Completed, "Saved", savedFilePath: destPath);
			SavedCount++;
			SubmissionSaved?.Invoke(this, submissionId);
		} catch (OperationCanceledException) {
			throw;
		} catch (Exception ex) {
			if (token.IsCancellationRequested) {
				throw new OperationCanceledException(token);
			}
			MarkItem(item, FaQueueItemState.Failed, "Failed", ex.Message);
			FailedCount++;
		} finally {
			NotifyState();
		}
	}

	private async Task HandleVerificationPauseAsync(string url, CancellationToken token) {
		CurrentUrl = url;
		pauseGate.Reset();
		SetState(FaWorkerState.NeedsVerification, "Verification required");
		await WaitWhilePausedAsync(token).ConfigureAwait(false);
	}

	private async Task WaitWhilePausedAsync(CancellationToken token) {
		while (!pauseGate.IsSet) {
			token.ThrowIfCancellationRequested();
			await Task.Delay(200, token).ConfigureAwait(false);
		}
	}

	private void SetState(FaWorkerState state, string summary) {
		WorkerState = state;
		CurrentJobSummary = summary;
		NotifyState();
	}

	private void NotifyState() => StateChanged?.Invoke(this, EventArgs.Empty);

	private void InsertQueueItemOnUi(FaQueueItem item) {
		RunOnUi(() => {
			QueueItems.Add(item);
			while (QueueItems.Count > 250) {
				int removeIdx = -1;
				for (int i = 0; i < QueueItems.Count; i++) {
					if (QueueItems[i].State is FaQueueItemState.Completed or FaQueueItemState.Skipped or FaQueueItemState.Cancelled) {
						removeIdx = i;
						break;
					}
				}
				QueueItems.RemoveAt(removeIdx >= 0 ? removeIdx : 0);
			}
		});
	}

	private void MarkItem(FaQueueItem item, FaQueueItemState state, string statusText, string error = "", string savedFilePath = "") {
		if (state is FaQueueItemState.Failed or FaQueueItemState.Cancelled) {
			ReleaseSeenId(item.SubmissionId);
		}
		RunOnUi(() => {
			item.State = state;
			item.StatusText = statusText;
			item.ErrorMessage = error;
			if (!string.IsNullOrEmpty(savedFilePath)) {
				item.SavedFilePath = savedFilePath;
			}
		});
	}

	private void ReleaseSeenId(string submissionId) {
		if (string.IsNullOrWhiteSpace(submissionId)) {
			return;
		}
		lock (seenIdsLock) {
			_ = enqueuedOrSeenIds.Remove(submissionId);
		}
	}

	private void RunOnUi(Action action) {
		if (dispatcher.CheckAccess()) {
			action();
		} else {
			_ = dispatcher.BeginInvoke(action, DispatcherPriority.Background);
		}
	}

	private static void TryDeleteFile(string path) {
		try {
			if (File.Exists(path)) {
				File.Delete(path);
			}
		} catch {
		}
	}

	private sealed record PendingSectionCrawl(
		string StartUrl,
		FaParsedSectionInfo Info,
		bool FollowNextPages
	);
}
