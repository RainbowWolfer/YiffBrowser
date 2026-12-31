using RW.Common;
using RW.Common.Helpers;
using System.Collections.Concurrent;
using System.IO;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public static class VideoCacheService {
	private static ConcurrentDictionary<string, VideoCacheItem> Pool { get; } = [];

	private static IAppLog? log;

	internal static IAppLog? Log {
		get {
			if (log != null) {
				return log;
			}

			try {
				return log = AppLogService.Instance.For(nameof(VideoCacheService));
			} catch (InvalidOperationException) {
				return null;
			}
		}
	}

	public static VideoCacheItem Get(string? url, long fileSize, MediaCacheKey? cacheKey = null) {
		if (url.IsBlank() || !Uri.TryCreate(url, UriKind.Absolute, out _)) {
			return VideoCacheItem.Null;
		}

		VideoCacheItem item = Pool.GetOrAdd(url, key => new VideoCacheItem(key, fileSize));
		item.AttachKey(cacheKey);
		MediaMemoryCache.TouchVideo(url);
		return item;
	}

	/// <summary>
	/// Writes media that was decoded before the disk cache was turned on.
	/// Already-open videos are copied from memory; anything else is downloaded again.
	/// </summary>
	public static void BackfillDisk() {
		if (!MediaDiskCache.IsEnabled) {
			return;
		}

		foreach (VideoCacheItem item in Pool.Values) {
			item.BackfillDisk();
		}
	}

	internal static bool CanEvict(string url) =>
		Pool.TryGetValue(url, out VideoCacheItem? item) && item.CanEvict;

	internal static void ReleaseDecoded(string url) {
		if (Pool.TryGetValue(url, out VideoCacheItem? item) && item.CanEvict) {
			item.Clear();
		}
	}

	/// <summary>
	/// Resets every item no player is using, so the next open reloads from the (possibly cleared)
	/// disk cache. Items in use are left alone.
	/// </summary>
	internal static int ReleaseUnused() {
		int count = 0;
		foreach (VideoCacheItem item in Pool.Values) {
			if (item.IsNull || item.IsInUse || (!item.HasMemoryPayload && item.LocalPath == null)) {
				continue;
			}

			item.Clear();
			count++;
		}

		return count;
	}

}

public class VideoCacheItem(string? url, long fileSize) {
	private TypedEventHandler<VideoCacheItem, CacheLoadingModel>? updated;
	private int subscriberCount;

	public event TypedEventHandler<VideoCacheItem, CacheLoadingModel>? Updated {
		add {
			if (value == null) {
				return;
			}
			lock (stateLock) {
				updated += value;
				subscriberCount++;
			}
		}
		remove {
			if (value == null) {
				return;
			}
			bool becameEvictable;
			lock (stateLock) {
				updated -= value;
				subscriberCount = Math.Max(0, subscriberCount - 1);
				becameEvictable = CanEvict_NoLock;
			}
			if (becameEvictable) {
				MediaMemoryCache.ScheduleTrim();
			}
		}
	}

	public bool IsNull => UrlString is null;
	public string? UrlString { get; } = url;
	public Guid ID { get; } = Guid.NewGuid();
	public Uri? Uri { get; } = TryAbsolute(url);

	private static Uri? TryAbsolute(string? url) {
		if (url.IsBlank()) {
			return null;
		}

		return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;
	}

	public bool HasError { get; private set; } = false;
	public bool HasCompleted { get; private set; } = false;
	public bool IsLoading { get; private set; } = false;

	/// <summary>Set when the bytes live on disk (either in the media cache or the user's Downloads folder). Prefer this over <see cref="CreateReadStream"/>.</summary>
	public string? LocalPath { get; private set; }

	/// <summary>True when <see cref="LocalPath"/> points to an external file (such as the user's Downloads folder) that must never be deleted by cache eviction or reload.</summary>
	public bool IsExternalLocalFile { get; private set; }

	private byte[]? memoryBytes;

	internal bool HasMemoryPayload => memoryBytes != null;

	/// <summary>Returns a fresh independent read-only stream over the cached bytes so concurrent tabs do not share a cursor.</summary>
	public MemoryStream? CreateReadStream() {
		byte[]? data = memoryBytes;
		return data != null ? new MemoryStream(data, writable: false) : null;
	}

	private readonly object stateLock = new();
	private MediaCacheKey? cacheKey;
	private Func<string?>? localFileResolver;
	private bool skipExternalLocalFile;
	private int generation;
	private int lastProgress;
	private long lastBytesReceived;
	private long lastTotalBytes;
	private CacheLoadingStage lastStage = CacheLoadingStage.Pending;
	private long lastProgressReportTick;
	private CancellationTokenSource? loadCts;
	public long FileSize { get; } = fileSize;

	public void AttachKey(MediaCacheKey? key) {
		if (key != null && cacheKey == null) {
			cacheKey = key;
		}
	}

	public void AttachLocalFileResolver(Func<string?>? resolver) {
		if (resolver != null) {
			lock (stateLock) {
				localFileResolver = resolver;
			}
		}
	}

	public void Initialize(MediaDownloadPriority priority = MediaDownloadPriority.Background) {
		if (Uri is null) {
			return;
		}

		int startedGeneration;
		CancellationToken token;
		lock (stateLock) {
			if (HasCompleted) {
				long total = lastTotalBytes > 0 ? lastTotalBytes : FileSize;
				Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, total, total));
				return;
			}

			if (IsLoading) {
				MediaDownloadService.RaisePriority(Uri, priority);
				bool started = lastStage is CacheLoadingStage.Downloading or CacheLoadingStage.ReadingCache;
				Raise(new CacheLoadingModel(started, false, false, lastProgress, null, lastStage, lastBytesReceived, lastTotalBytes));
				return;
			}

			if (HasError) {
				Clear_NoLock();
			}

			IsLoading = true;
			lastProgress = 0;
			lastBytesReceived = 0;
			lastTotalBytes = FileSize;
			lastStage = CacheLoadingStage.Connecting;
			lastProgressReportTick = 0;
			loadCts?.Dispose();
			loadCts = new CancellationTokenSource();
			token = loadCts.Token;
			startedGeneration = generation;
		}

		Raise(new CacheLoadingModel(false, false, false, 0, null, CacheLoadingStage.Connecting, 0, FileSize));
		_ = Task.Run(() => LoadAsync(Uri, startedGeneration, priority, token));
	}

	private bool TryResolveValidExternalFile(out string resolvedPath, out long resolvedLength) {
		resolvedPath = string.Empty;
		resolvedLength = 0;

		Func<string?>? resolver;
		bool skip;
		lock (stateLock) {
			resolver = localFileResolver;
			skip = skipExternalLocalFile;
		}

		if (skip || resolver == null) {
			return false;
		}

		try {
			string? candidate = resolver();
			if (candidate.IsBlank()) {
				return false;
			}

			FileInfo info = new(candidate);
			if (!info.Exists || info.Length <= 0) {
				return false;
			}

			if (FileSize > 0 && info.Length != FileSize) {
				return false;
			}

			resolvedPath = info.FullName;
			resolvedLength = info.Length;
			return true;
		} catch {
			return false;
		}
	}

	private async Task LoadAsync(Uri uri, int startedGeneration, MediaDownloadPriority priority, CancellationToken token) {
		try {
			token.ThrowIfCancellationRequested();

			// 0. Direct file:// URI fast-path for local downloads library (zero RAM copy, zero network).
			if (uri.IsFile) {
				FileInfo localInfo = new(uri.LocalPath);
				if (!localInfo.Exists || localInfo.Length <= 0) {
					throw new FileNotFoundException("Local video file was not found.", uri.LocalPath);
				}
				if (Volatile.Read(ref generation) != startedGeneration) {
					return;
				}

				long localBytes = localInfo.Length;
				NetworkTrafficService.Instance.RecordCacheHit(localBytes);
				bool localCompleted;
				lock (stateLock) {
					localCompleted = startedGeneration == generation;
					if (localCompleted) {
						LocalPath = localInfo.FullName;
						IsExternalLocalFile = true;
						IsLoading = false;
						HasError = false;
						HasCompleted = true;
						lastProgress = 100;
						lastBytesReceived = localBytes;
						lastTotalBytes = localBytes;
						lastStage = CacheLoadingStage.Completed;
						loadCts?.Dispose();
						loadCts = null;
					}
				}
				if (localCompleted) {
					Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, localBytes, localBytes));
				}
				return;
			}

			// 1. Prefer an already-downloaded file in the user's Downloads folder (zero network traffic, zero cache duplication).
			if (TryResolveValidExternalFile(out string externalPath, out long externalLength)) {
				if (Volatile.Read(ref generation) != startedGeneration) {
					return;
				}

				NetworkTrafficService.Instance.RecordCacheHit(externalLength);
				bool completed;
				lock (stateLock) {
					completed = startedGeneration == generation;
					if (completed) {
						LocalPath = externalPath;
						IsExternalLocalFile = true;
						IsLoading = false;
						HasError = false;
						HasCompleted = true;
						lastProgress = 100;
						lastBytesReceived = externalLength;
						lastTotalBytes = externalLength;
						lastStage = CacheLoadingStage.Completed;
						loadCts?.Dispose();
						loadCts = null;
					}
				}
				if (completed) {
					Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, externalLength, externalLength));
				}
				return;
			}

			// 2. Next check MediaDiskCache off the UI thread.
			if (cacheKey != null && MediaDiskCache.TryGetExistingFile(cacheKey, FileSize, out string existing)) {
				if (Volatile.Read(ref generation) != startedGeneration) {
					return;
				}

				long cachedBytes = FileSize;
				if (cachedBytes <= 0) {
					try {
						cachedBytes = new FileInfo(existing).Length;
					} catch {
					}
				}
				NetworkTrafficService.Instance.RecordCacheHit(cachedBytes);
				bool completed;
				lock (stateLock) {
					completed = startedGeneration == generation;
					if (completed) {
						LocalPath = existing;
						IsExternalLocalFile = false;
						IsLoading = false;
						HasError = false;
						HasCompleted = true;
						lastProgress = 100;
						lastBytesReceived = cachedBytes;
						lastTotalBytes = cachedBytes;
						lastStage = CacheLoadingStage.Completed;
						loadCts?.Dispose();
						loadCts = null;
					}
				}
				if (completed) {
					Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, cachedBytes, cachedBytes));
				}
				return;
			}

			// 3. Stream to MediaDiskCache when enabled, or into RAM otherwise, reporting stage + byte progress.
			if (cacheKey != null && MediaDiskCache.IsEnabled) {
				string? path = await MediaDiskCache.DownloadToFileDetailedAsync(
					cacheKey,
					uri,
					FileSize,
					p => OnDetailedProgress(startedGeneration, p),
					token,
					priority,
					TrafficCategory.Videos).ConfigureAwait(false);
				if (Volatile.Read(ref generation) != startedGeneration) {
					return;
				}

				if (path != null) {
					long finalSize = FileSize;
					if (finalSize <= 0) {
						try {
							finalSize = new FileInfo(path).Length;
						} catch {
						}
					}
					bool completed;
					lock (stateLock) {
						completed = startedGeneration == generation;
						if (completed) {
							LocalPath = path;
							IsExternalLocalFile = false;
							IsLoading = false;
							HasError = false;
							HasCompleted = true;
							lastProgress = 100;
							lastBytesReceived = finalSize;
							lastTotalBytes = finalSize;
							lastStage = CacheLoadingStage.Completed;
							loadCts?.Dispose();
							loadCts = null;
						}
					}
					if (completed) {
						Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, finalSize, finalSize));
					}
					return;
				}
			}

			byte[] data = await MediaDownloadService.DownloadDetailedAsync(
				uri,
				priority,
				p => OnDetailedProgress(startedGeneration, p),
				token,
				TrafficCategory.Videos).ConfigureAwait(false);
			bool memoryCompleted;
			lock (stateLock) {
				memoryCompleted = startedGeneration == generation;
				if (memoryCompleted) {
					memoryBytes = data;
					IsExternalLocalFile = false;
					IsLoading = false;
					HasError = false;
					HasCompleted = true;
					lastProgress = 100;
					lastBytesReceived = data.Length;
					lastTotalBytes = data.Length;
					lastStage = CacheLoadingStage.Completed;
					loadCts?.Dispose();
					loadCts = null;
				}
			}
			if (memoryCompleted) {
				if (UrlString != null) {
					MediaMemoryCache.NotifyVideoDecoded(UrlString, data.Length);
				}
				Raise(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, data.Length, data.Length));
			}
		} catch (OperationCanceledException) when (token.IsCancellationRequested) {
			lock (stateLock) {
				if (startedGeneration == generation) {
					IsLoading = false;
					lastStage = CacheLoadingStage.Pending;
					loadCts?.Dispose();
					loadCts = null;
				}
			}
		} catch (Exception ex) {
			VideoCacheService.Log?.Warn(ex, "Video cache load failed: {Url}", UrlString ?? "");
			bool shouldFail;
			lock (stateLock) {
				shouldFail = startedGeneration == generation;
				if (shouldFail) {
					IsLoading = false;
					HasError = true;
					lastStage = CacheLoadingStage.Error;
					loadCts?.Dispose();
					loadCts = null;
				}
			}
			if (shouldFail) {
				Raise(new CacheLoadingModel(true, true, false, 0, ex, CacheLoadingStage.Error, lastBytesReceived, lastTotalBytes));
			}
		}
	}

	private void OnDetailedProgress(int startedGeneration, MediaDownloadProgress p) {
		long effectiveTotal = p.TotalBytes > 0 ? p.TotalBytes : FileSize;
		int effectivePercent = effectiveTotal > 0
			? Math.Clamp((int)(p.BytesReceived * 100 / effectiveTotal), 0, 100)
			: p.Percent;

		long nowTick = Environment.TickCount64;
		lock (stateLock) {
			if (startedGeneration != generation) {
				return;
			}

			bool stageChanged = p.Stage != lastStage || (effectiveTotal > 0 && lastTotalBytes <= 0);
			if (!stageChanged && p.Stage == CacheLoadingStage.Downloading) {
				bool timeElapsed = lastProgressReportTick == 0 || (nowTick - lastProgressReportTick) >= 100;
				bool percentAdvanced = effectiveTotal > 0 && effectivePercent > lastProgress;
				bool bytesAdvanced = effectiveTotal <= 0 && (p.BytesReceived - lastBytesReceived) >= 64 * 1024;
				if (!timeElapsed && !percentAdvanced && !bytesAdvanced && effectivePercent < 100) {
					return;
				}
			}

			lastStage = p.Stage;
			lastBytesReceived = p.BytesReceived;
			lastTotalBytes = effectiveTotal;
			lastProgress = effectivePercent;
			lastProgressReportTick = nowTick;
		}

		bool hasStarted = p.Stage == CacheLoadingStage.Downloading;
		Raise(new CacheLoadingModel(hasStarted, false, false, effectivePercent, null, p.Stage, p.BytesReceived, effectiveTotal));
	}

	private void Raise(CacheLoadingModel model) {
		TypedEventHandler<VideoCacheItem, CacheLoadingModel>? handlers;
		lock (stateLock) {
			handlers = updated;
		}
		handlers?.Invoke(this, model);
	}

	/// <summary>
	/// Drops the cached disk copy so the next <see cref="Initialize"/> downloads it again.
	/// Never deletes files owned by the user's Downloads folder; instead bypasses the external
	/// local file for subsequent retries on this item.
	/// </summary>
	public void DiscardDisk() {
		bool wasExternal;
		lock (stateLock) {
			wasExternal = IsExternalLocalFile;
		}

		if (!wasExternal && cacheKey != null) {
			MediaDiskCache.Delete(cacheKey);
		}

		Clear();
		if (wasExternal) {
			lock (stateLock) {
				skipExternalLocalFile = true;
			}
		}
	}

	public void BackfillDisk() {
		if (IsExternalLocalFile || cacheKey == null || Uri == null || IsNull || !MediaDiskCache.IsEnabled) {
			return;
		}

		if (MediaDiskCache.TryGetExistingFile(cacheKey, FileSize, out _)) {
			return;
		}

		byte[]? snapshot = memoryBytes;
		MediaCacheKey key = cacheKey;
		if (snapshot != null) {
			_ = Task.Run(() => {
				try {
					MediaDiskCache.TryStore(key, snapshot);
				} catch (Exception ex) {
					VideoCacheService.Log?.Warn(ex, "Video disk backfill from memory failed: {Url}", UrlString ?? "");
				}
			});
			return;
		}

		if (!HasCompleted) {
			return;
		}

		Uri uri = Uri;
		long size = FileSize;
		_ = Task.Run(async () => {
			try {
				await MediaDiskCache.DownloadToFileAsync(key, uri, size, null).ConfigureAwait(false);
			} catch (Exception ex) {
				VideoCacheService.Log?.Warn(ex, "Video disk backfill failed: {Url}", uri);
			}
		});
	}

	private int pinCount;

	/// <summary>
	/// Keeps the in-memory payload alive while a player reads from it. Dispose the lease when the
	/// player stops using the video.
	/// </summary>
	public IDisposable Pin() {
		Interlocked.Increment(ref pinCount);
		return new PinLease(this);
	}

	private sealed class PinLease(VideoCacheItem item) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				if (Interlocked.Decrement(ref item.pinCount) == 0 && item.CanEvict) {
					MediaMemoryCache.ScheduleTrim();
				}
			}
		}
	}

	private bool IsInUse_NoLock => Volatile.Read(ref pinCount) > 0 || subscriberCount > 0 || IsLoading;
	private bool CanEvict_NoLock => !IsNull && HasCompleted && !IsInUse_NoLock && memoryBytes != null;

	internal bool IsInUse {
		get {
			lock (stateLock) {
				return IsInUse_NoLock;
			}
		}
	}

	/// <summary>Only RAM copies count; disk-cached videos are played from their file.</summary>
	internal bool CanEvict {
		get {
			lock (stateLock) {
				return CanEvict_NoLock;
			}
		}
	}

	/// <summary>
	/// Cancels an in-flight load only when no player is subscribed and no pin lease is held.
	/// Completed cache entries and active player loads are left untouched.
	/// </summary>
	public void CancelIfUnreferenced() {
		CancellationTokenSource? ctsToCancel;
		lock (stateLock) {
			if (!IsLoading || HasCompleted || subscriberCount > 0 || Volatile.Read(ref pinCount) > 0) {
				return;
			}

			generation++;
			IsLoading = false;
			lastProgress = 0;
			ctsToCancel = loadCts;
			loadCts = null;
		}

		if (ctsToCancel != null) {
			try {
				ctsToCancel.Cancel();
			} catch (ObjectDisposedException) {
			}
			ctsToCancel.Dispose();
		}
	}

	/// <summary>
	/// Called when a view that used this video goes away for good. Drops the RAM copy, or stops an
	/// unfinished download, unless another player still uses it. Disk-cached videos hold no RAM.
	/// </summary>
	public void ReleaseIfUnused() {
		bool shouldClear;
		lock (stateLock) {
			shouldClear = !IsNull && Volatile.Read(ref pinCount) == 0 && subscriberCount == 0 && (IsLoading || memoryBytes != null);
		}
		if (shouldClear) {
			Clear();
		}
	}

	public void Clear() {
		CancellationTokenSource? ctsToCancel;
		lock (stateLock) {
			ctsToCancel = Clear_NoLock();
		}
		if (ctsToCancel != null) {
			try {
				ctsToCancel.Cancel();
			} catch (ObjectDisposedException) {
			}
			ctsToCancel.Dispose();
		}
		MediaMemoryCache.RemoveVideo(UrlString);
	}

	private CancellationTokenSource? Clear_NoLock() {
		generation++;
		CancellationTokenSource? oldCts = loadCts;
		loadCts = null;
		memoryBytes = null;
		LocalPath = null;
		IsExternalLocalFile = false;
		HasCompleted = false;
		HasError = false;
		IsLoading = false;
		lastProgress = 0;
		lastBytesReceived = 0;
		lastTotalBytes = 0;
		lastStage = CacheLoadingStage.Pending;
		lastProgressReportTick = 0;
		return oldCts;
	}

	public static VideoCacheItem Null => new(null, 0);
}
