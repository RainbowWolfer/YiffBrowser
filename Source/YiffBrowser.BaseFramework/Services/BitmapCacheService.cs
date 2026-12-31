using RW.Common;
using RW.Common.Helpers;
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public static class BitmapCacheService {
	private static ConcurrentDictionary<string, BitmapCacheItem> Pool { get; } = [];

	private static IAppLog? log;

	internal static IAppLog? Log {
		get {
			if (log != null) {
				return log;
			}

			try {
				return log = AppLogService.Instance.For(nameof(BitmapCacheService));
			} catch (InvalidOperationException) {
				return null;
			}
		}
	}

	public static BitmapCacheItem Get(string? url, MediaCacheKey? cacheKey = null) {
		if (url.IsBlank() || !Uri.TryCreate(url, UriKind.Absolute, out _)) {
			return BitmapCacheItem.Null;
		}
		// GetOrAdd keeps every view on the same item; two items for one url would download twice
		// and each would only notify its own subscribers.
		BitmapCacheItem item = Pool.GetOrAdd(url, static key => new BitmapCacheItem(key));
		item.AttachKey(cacheKey);
		MediaMemoryCache.TouchBitmap(url);
		return item;
	}

	/// <summary>
	/// Returns an already-decoded frozen bitmap from the in-memory pool without allocating
	/// a new cache entry or triggering any download.
	/// </summary>
	public static BitmapSource? TryGetDecodedBitmap(string? url) {
		if (url.IsBlank() || !Pool.TryGetValue(url, out BitmapCacheItem? item)) {
			return null;
		}

		return (BitmapSource?)item.Image ?? item.GifImage?.GetPreviewBitmap();
	}

	/// <summary>Downloads again, to disk only, for images already decoded while the cache was off.</summary>
	public static void BackfillDisk() {
		if (!MediaDiskCache.IsEnabled) {
			return;
		}

		foreach (BitmapCacheItem item in Pool.Values) {
			item.BackfillDisk();
		}
	}

	internal static bool CanEvict(string url) =>
		Pool.TryGetValue(url, out BitmapCacheItem? item) && item.IsUnused;

	internal static void ReleaseDecoded(string url) {
		if (Pool.TryGetValue(url, out BitmapCacheItem? item)) {
			item.ReleaseDecoded();
		}
	}

	/// <summary>Drops decoded pixels of every item no view is listening to.</summary>
	internal static int ReleaseUnused() {
		int count = 0;
		foreach (BitmapCacheItem item in Pool.Values) {
			if (item.IsUnused) {
				item.ReleaseDecoded();
				count++;
			}
		}

		return count;
	}

}

public class BitmapCacheItem(string? url) {
	private TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? updated;
	private int subscriberCount;
	private int pinCount;
	private readonly object stateLock = new();

	public event TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? Updated {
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
			bool becameUnused;
			lock (stateLock) {
				updated -= value;
				subscriberCount = Math.Max(0, subscriberCount - 1);
				becameUnused = IsUnused_NoLock;
			}
			if (becameUnused) {
				MediaMemoryCache.ScheduleTrim();
			}
		}
	}

	/// <summary>
	/// Keeps the decoded bitmap/gif pinned in memory even if the caller unsubscribes from <see cref="Updated"/>.
	/// Dispose the lease when the view stops displaying the image.
	/// </summary>
	public IDisposable Pin() {
		Interlocked.Increment(ref pinCount);
		return new PinLease(this);
	}

	private sealed class PinLease(BitmapCacheItem item) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				if (Interlocked.Decrement(ref item.pinCount) == 0 && item.IsUnused) {
					MediaMemoryCache.ScheduleTrim();
				}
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

	public bool IsGif { get; } = IsGifUrl(url);

	private static bool IsGifUrl(string? url) {
		if (url.IsBlank()) {
			return false;
		}
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) {
			return uri.AbsolutePath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
		}
		int queryIndex = url.IndexOf('?');
		ReadOnlySpan<char> path = queryIndex >= 0 ? url.AsSpan(0, queryIndex) : url.AsSpan();
		return path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
	}

	public BitmapImage? Image { get; private set; }
	public GifImage? GifImage { get; private set; }

	public bool HasError { get; private set; } = false;
	public bool HasCompleted { get; private set; } = false;
	public bool IsLoading { get; private set; } = false;

	public Exception? Error { get; private set; }

	private int lastProgress = 0;
	private long lastBytesReceived = 0;
	private long lastTotalBytes = 0;
	private CacheLoadingStage lastStage = CacheLoadingStage.Pending;

	/// <summary>Bumped by <see cref="Clear"/> so a download started before it is discarded.</summary>
	private int generation = 0;

	private MediaCacheKey? cacheKey;
	private Func<string?>? localFileResolver;
	private long expectedLocalFileSize;
	private bool skipExternalLocalFile;
	private CancellationTokenSource? loadCts;

	public void AttachKey(MediaCacheKey? key) {
		if (key != null && cacheKey == null) {
			cacheKey = key;
		}
	}

	public void AttachLocalFileResolver(Func<string?>? resolver, long expectedFileSize = 0) {
		if (resolver != null) {
			lock (stateLock) {
				localFileResolver = resolver;
				if (expectedFileSize > 0) {
					expectedLocalFileSize = expectedFileSize;
				}
			}
		}
	}

	public void BackfillDisk() {
		if (!HasCompleted || cacheKey == null || Uri == null || IsNull || !MediaDiskCache.IsEnabled) {
			return;
		}

		if (MediaDiskCache.TryGetExistingFile(cacheKey, 0, out _)) {
			return;
		}

		Uri uri = Uri;
		MediaCacheKey key = cacheKey;
		_ = Task.Run(async () => {
			try {
				TrafficCategory cat = NetworkTrafficService.ResolveMediaCategory(key.Variant, uri);
				byte[] data = await MediaDownloadService.DownloadAsync(uri, MediaDownloadPriority.Background, category: cat).ConfigureAwait(false);
				MediaDiskCache.TryStore(key, data);
			} catch (Exception ex) {
				BitmapCacheService.Log?.Warn(ex, "Image disk backfill failed: {Url}", uri);
			}
		});
	}

	/// <summary>
	/// Items are shared per url, so this can be called by any number of views at any point of the
	/// download. Every call reports the current state back, otherwise late callers keep waiting
	/// for an event that already happened.
	/// </summary>
	public void Initialize(MediaDownloadPriority priority = MediaDownloadPriority.Background) {
		if (Uri is null) {
			return;
		}

		int startedGeneration;
		CancellationToken token;
		lock (stateLock) {
			if (HasCompleted) {
				RaiseUpdated(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, lastTotalBytes, lastTotalBytes));
				return;
			}

			if (IsLoading) {
				MediaDownloadService.RaisePriority(Uri, priority);
				bool started = lastStage is CacheLoadingStage.Downloading or CacheLoadingStage.Decoding or CacheLoadingStage.ReadingCache;
				RaiseUpdated(new CacheLoadingModel(started, false, false, lastProgress, null, lastStage, lastBytesReceived, lastTotalBytes));
				return;
			}

			// A failed item is reset here so that reopening a post retries it.
			if (HasError) {
				Clear_NoLock();
			}

			IsLoading = true;
			lastProgress = 0;
			lastBytesReceived = 0;
			lastTotalBytes = 0;
			lastStage = CacheLoadingStage.Connecting;
			DisposeLoadCts_NoLock();
			loadCts = new CancellationTokenSource();
			token = loadCts.Token;
			startedGeneration = generation;
		}

		RaiseUpdated(new CacheLoadingModel(false, false, false, 0, null, CacheLoadingStage.Connecting, 0, 0));
		_ = Task.Run(() => LoadAsync(Uri, startedGeneration, priority, token));
	}

	/// <summary>
	/// Abandons an in-flight download so a higher-priority request can take the slot.
	/// Completed cache entries are left alone.
	/// </summary>
	public void CancelIfLoading(bool onlyIfSingleSubscriber = false) {
		CancellationTokenSource? ctsToCancel;
		lock (stateLock) {
			if (!IsLoading || HasCompleted) {
				return;
			}
			if (onlyIfSingleSubscriber && (subscriberCount > 1 || Volatile.Read(ref pinCount) > 0)) {
				return;
			}

			generation++;
			IsLoading = false;
			lastProgress = 0;
			lastBytesReceived = 0;
			lastTotalBytes = 0;
			lastStage = CacheLoadingStage.Pending;
			ctsToCancel = loadCts;
			loadCts = null;
		}

		CancelAndDisposeCts(ctsToCancel);
	}

	/// <summary>
	/// Cancels an in-flight load only when no view is subscribed and no pin lease is held.
	/// Completed entries and active view loads are left untouched.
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
			lastBytesReceived = 0;
			lastTotalBytes = 0;
			lastStage = CacheLoadingStage.Pending;
			ctsToCancel = loadCts;
			loadCts = null;
		}

		CancelAndDisposeCts(ctsToCancel);
	}

	private bool TryResolveValidExternalFile(out string resolvedPath) {
		resolvedPath = string.Empty;

		Func<string?>? resolver;
		long expectedSize;
		bool skip;
		lock (stateLock) {
			resolver = localFileResolver;
			expectedSize = expectedLocalFileSize;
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

			if (expectedSize > 0 && info.Length != expectedSize) {
				return false;
			}

			resolvedPath = info.FullName;
			return true;
		} catch {
			return false;
		}
	}

	private async Task LoadAsync(Uri uri, int startedGeneration, MediaDownloadPriority priority, CancellationToken token) {
		bool retriedExternal = false;
		bool retriedDisk = false;

		while (true) {
			bool fromExternal = false;
			bool fromDisk = false;
			try {
				byte[] data;
				if (uri.IsFile) {
					string localFilePath = uri.LocalPath;
					if (!File.Exists(localFilePath)) {
						throw new FileNotFoundException("Local media file was not found.", localFilePath);
					}
					ReportStage(startedGeneration, CacheLoadingStage.ReadingCache, 0, 0, 0, hasStarted: true);
					data = await File.ReadAllBytesAsync(localFilePath, token).ConfigureAwait(false);
					NetworkTrafficService.Instance.RecordCacheHit(data.Length);
					ReportStage(startedGeneration, CacheLoadingStage.ReadingCache, data.Length, data.Length, 100, hasStarted: true);
				} else if (!retriedExternal && TryResolveValidExternalFile(out string externalPath)) {
					ReportStage(startedGeneration, CacheLoadingStage.ReadingCache, 0, expectedLocalFileSize, 0, hasStarted: true);
					data = await File.ReadAllBytesAsync(externalPath, token).ConfigureAwait(false);
					fromExternal = true;
					NetworkTrafficService.Instance.RecordCacheHit(data.Length);
					ReportStage(startedGeneration, CacheLoadingStage.ReadingCache, data.Length, data.Length, 100, hasStarted: true);
				} else if (!retriedDisk && cacheKey != null && MediaDiskCache.TryRead(cacheKey, out byte[] cached)) {
					data = cached;
					fromDisk = true;
					NetworkTrafficService.Instance.RecordCacheHit(cached.Length);
					ReportStage(startedGeneration, CacheLoadingStage.ReadingCache, data.Length, data.Length, 100, hasStarted: true);
				} else {
					TrafficCategory cat = NetworkTrafficService.ResolveMediaCategory(cacheKey?.Variant, uri);
					data = await MediaDownloadService.DownloadDetailedAsync(
						uri,
						priority,
						p => OnDetailedProgress(startedGeneration, p),
						token,
						cat).ConfigureAwait(false);
					if (cacheKey != null) {
						MediaDiskCache.TryStore(cacheKey, data);
					}
				}

				if (Volatile.Read(ref generation) != startedGeneration) {
					return;
				}

				ReportStage(startedGeneration, CacheLoadingStage.Decoding, data.Length, data.Length, 100, hasStarted: true);

				BitmapImage? decodedImage = null;
				GifImage? decodedGif = null;
				bool downscaleThumb = uri.IsFile && string.Equals(uri.Fragment, "#thumb", StringComparison.OrdinalIgnoreCase);
				if (IsGif && !downscaleThumb) {
					decodedGif = new GifImage(uri);
					decodedGif.Load(data);
				} else {
					decodedImage = CreateFrozenImage(data, downscaleThumb ? 360 : 0);
				}

				lock (stateLock) {
					if (startedGeneration != generation) {
						if (decodedGif is IDisposable d) {
							d.Dispose();
						}
						return;
					}

					Image = decodedImage;
					GifImage = decodedGif;
					IsLoading = false;
					HasError = false;
					Error = null;
					HasCompleted = true;
					lastProgress = 100;
					lastBytesReceived = data.Length;
					lastTotalBytes = data.Length;
					lastStage = CacheLoadingStage.Completed;
					DisposeLoadCts_NoLock();
				}

				if (UrlString != null) {
					MediaMemoryCache.NotifyBitmapDecoded(UrlString, EstimatedBytes);
				}

				RaiseUpdated(new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed, data.Length, data.Length));
				return;
			} catch (OperationCanceledException) when (token.IsCancellationRequested) {
				lock (stateLock) {
					if (startedGeneration == generation) {
						IsLoading = false;
						lastStage = CacheLoadingStage.Pending;
						DisposeLoadCts_NoLock();
					}
				}
				return;
			} catch (Exception ex) {
				BitmapCacheService.Log?.Warn(ex, "Image cache load failed: {Url}", UrlString ?? "");
				if (fromExternal && !retriedExternal) {
					retriedExternal = true;
					continue;
				}
				if (fromDisk && cacheKey != null && !retriedDisk) {
					MediaDiskCache.Delete(cacheKey);
					retriedDisk = true;
					continue;
				}

				bool shouldNotify;
				lock (stateLock) {
					shouldNotify = startedGeneration == generation;
					if (shouldNotify) {
						IsLoading = false;
						HasError = true;
						Error = ex;
						lastStage = CacheLoadingStage.Error;
						DisposeLoadCts_NoLock();
					}
				}
				if (shouldNotify) {
					RaiseUpdated(new CacheLoadingModel(true, true, false, 0, ex, CacheLoadingStage.Error, lastBytesReceived, lastTotalBytes));
				}
				return;
			}
		}
	}

	/// <summary>
	/// Decoded on the calling (background) thread and frozen, so it can be handed to the UI
	/// thread afterwards.
	/// </summary>
	private static BitmapImage CreateFrozenImage(byte[] data, int decodePixelWidth = 0) {
		using MemoryStream stream = new(data, writable: false);

		BitmapImage image = new();
		image.BeginInit();
		// OnLoad decodes right here so the stream can be released and the image frozen.
		image.CacheOption = BitmapCacheOption.OnLoad;
		image.StreamSource = stream;
		if (decodePixelWidth > 0) {
			image.DecodePixelWidth = decodePixelWidth;
		}
		image.EndInit();
		image.Freeze();

		return image;
	}

	private void ReportStage(int startedGeneration, CacheLoadingStage stage, long bytesReceived, long totalBytes, int percent, bool hasStarted) {
		lock (stateLock) {
			if (startedGeneration != generation) {
				return;
			}
			lastStage = stage;
			lastBytesReceived = bytesReceived;
			lastTotalBytes = totalBytes;
			lastProgress = percent;
		}
		RaiseUpdated(new CacheLoadingModel(hasStarted, false, false, percent, null, stage, bytesReceived, totalBytes));
	}

	private void OnDetailedProgress(int startedGeneration, MediaDownloadProgress p) {
		bool stageChanged;
		lock (stateLock) {
			if (startedGeneration != generation) {
				return;
			}
			stageChanged = p.Stage != lastStage || (p.TotalBytes > 0 && lastTotalBytes == 0);
			if (!stageChanged && p.Stage == CacheLoadingStage.Downloading) {
				if (p.TotalBytes > 0) {
					if (p.Percent < 100 && p.Percent - lastProgress < 4) {
						return;
					}
				} else if (p.BytesReceived - lastBytesReceived < 32 * 1024) {
					return;
				}
			}
			lastStage = p.Stage;
			lastBytesReceived = p.BytesReceived;
			lastTotalBytes = p.TotalBytes;
			lastProgress = p.Percent;
		}

		bool hasStarted = p.Stage == CacheLoadingStage.Downloading && p.TotalBytes > 0;
		RaiseUpdated(new CacheLoadingModel(hasStarted, false, false, p.Percent, null, p.Stage, p.BytesReceived, p.TotalBytes));
	}

	/// <summary>
	/// Downloads run on background threads while every consumer updates WPF state, so events are
	/// always delivered on the UI thread. State is set before raising, so handlers see it either
	/// way.
	/// </summary>
	private void RaiseUpdated(CacheLoadingModel model) {
		TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? handlers;
		lock (stateLock) {
			handlers = updated;
		}
		if (handlers is null) {
			return;
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher is null || dispatcher.CheckAccess()) {
			handlers.Invoke(this, model);
		} else {
			_ = dispatcher.BeginInvoke(() => {
				TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? current;
				lock (stateLock) {
					current = updated;
				}
				current?.Invoke(this, model);
			});
		}
	}

	private bool IsUnused_NoLock => !IsNull && HasCompleted && !IsLoading && updated == null && Volatile.Read(ref pinCount) == 0;

	/// <summary>Views stay subscribed or hold a pin lease while displaying the item.</summary>
	internal bool IsUnused {
		get {
			lock (stateLock) {
				return IsUnused_NoLock;
			}
		}
	}

	internal long EstimatedBytes {
		get {
			if (GifImage != null) {
				long frameEstimate = (long)GifImage.Width * GifImage.Height * 4;
				return Math.Max(GifImage.ByteLength, GifImage.ByteLength + frameEstimate);
			}

			if (Image != null) {
				return (long)Image.PixelWidth * Image.PixelHeight * 4;
			}

			return 0;
		}
	}

	/// <summary>
	/// Drops decoded pixels while keeping the pool entry so later <see cref="Initialize"/> can
	/// reload from disk.
	/// </summary>
	internal void ReleaseDecoded() {
		lock (stateLock) {
			if (!IsUnused_NoLock) {
				return;
			}
			DropDecodedPayload_NoLock();
		}
		MediaMemoryCache.RemoveBitmap(UrlString);
	}

	public void Clear(bool bypassExternalLocalFile = false) {
		CancellationTokenSource? ctsToCancel;
		lock (stateLock) {
			ctsToCancel = Clear_NoLock();
			skipExternalLocalFile = bypassExternalLocalFile;
		}
		CancelAndDisposeCts(ctsToCancel);
		MediaMemoryCache.RemoveBitmap(UrlString);
	}

	private CancellationTokenSource? Clear_NoLock() {
		generation++;
		CancellationTokenSource? oldCts = loadCts;
		loadCts = null;
		DropDecodedPayload_NoLock();
		HasError = false;
		IsLoading = false;
		Error = null;
		return oldCts;
	}

	private void DisposeLoadCts_NoLock() {
		loadCts?.Dispose();
		loadCts = null;
	}

	private static void CancelAndDisposeCts(CancellationTokenSource? cts) {
		if (cts == null) {
			return;
		}
		try {
			cts.Cancel();
		} catch (ObjectDisposedException) {
		}
		cts.Dispose();
	}

	private void DropDecodedPayload_NoLock() {
		Image = null;
		if (GifImage is IDisposable gif) {
			gif.Dispose();
		}

		GifImage = null;
		HasCompleted = false;
		lastProgress = 0;
		lastBytesReceived = 0;
		lastTotalBytes = 0;
		lastStage = CacheLoadingStage.Pending;
	}

	public static BitmapCacheItem Null => new(null);
}
