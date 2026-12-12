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
			if (item.IsNull || item.IsInUse || (item.MemoryStream == null && item.LocalPath == null)) {
				continue;
			}

			item.Clear();
			count++;
		}

		return count;
	}

}

public class VideoCacheItem(string? url, long fileSize) {
	public event TypedEventHandler<VideoCacheItem, CacheLoadingModel>? Updated;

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

	/// <summary>Set when the bytes live in the disk cache. Prefer this over <see cref="MemoryStream"/>.</summary>
	public string? LocalPath { get; private set; }
	public MemoryStream? MemoryStream { get; private set; }

	private MediaCacheKey? cacheKey;
	private int generation;
	private CancellationTokenSource? loadCts;
	public long FileSize { get; } = fileSize;

	public void AttachKey(MediaCacheKey? key) {
		if (key != null && cacheKey == null) {
			cacheKey = key;
		}
	}

	public void Initialize(MediaDownloadPriority priority = MediaDownloadPriority.Background) {
		if (Uri is null) {
			return;
		}

		if (HasCompleted) {
			Raise(new CacheLoadingModel(true, false, true, 100));
			return;
		}

		if (IsLoading) {
			if (Uri != null) {
				MediaDownloadService.RaisePriority(Uri, priority);
			}
			Raise(new CacheLoadingModel(true, false, false, 0));
			return;
		}

		if (HasError) {
			Clear();
		}

		if (cacheKey != null && MediaDiskCache.TryGetExistingFile(cacheKey, FileSize, out string existing)) {
			LocalPath = existing;
			Complete();
			return;
		}

		IsLoading = true;
		loadCts = new CancellationTokenSource();
		Raise(new CacheLoadingModel(false, false, false, 0));
		_ = LoadAsync(Uri, generation, priority, loadCts.Token);
	}

	private async Task LoadAsync(Uri uri, int startedGeneration, MediaDownloadPriority priority, CancellationToken token) {
		try {
			if (cacheKey != null && MediaDiskCache.IsEnabled) {
				string? path = await MediaDiskCache.DownloadToFileAsync(cacheKey, uri, FileSize, OnProgress, token, priority).ConfigureAwait(false);
				if (startedGeneration != generation) {
					return;
				}

				if (path != null) {
					LocalPath = path;
					Complete();
					return;
				}
			}

			byte[] data = await MediaDownloadService.DownloadAsync(uri, priority, OnProgress, token).ConfigureAwait(false);
			if (startedGeneration != generation) {
				return;
			}

			MemoryStream = new MemoryStream(data, writable: false);
			Complete();
		} catch (OperationCanceledException) when (token.IsCancellationRequested) {
		} catch (Exception ex) {
			VideoCacheService.Log?.Warn(ex, "Video cache load failed: {Url}", UrlString ?? "");
			if (startedGeneration == generation) {
				Fail(ex);
			}
		}
	}

	private void OnProgress(int progress) => Raise(new CacheLoadingModel(true, false, false, progress));

	private void Fail(Exception ex) {
		IsLoading = false;
		HasError = true;
		Raise(new CacheLoadingModel(true, true, false, 0, ex));
	}

	private void Complete() {
		IsLoading = false;
		HasError = false;
		HasCompleted = true;
		if (UrlString != null && MemoryStream != null) {
			MediaMemoryCache.NotifyVideoDecoded(UrlString, MemoryStream.Length);
		}

		Raise(new CacheLoadingModel(true, false, true, 100));
	}

	private void Raise(CacheLoadingModel model) => Updated?.Invoke(this, model);

	/// <summary>Drops the file so the next <see cref="Initialize"/> downloads it again.</summary>
	public void DiscardDisk() {
		if (cacheKey != null) {
			MediaDiskCache.Delete(cacheKey);
		}
		Clear();
	}

	public void BackfillDisk() {
		if (cacheKey == null || Uri == null || IsNull || !MediaDiskCache.IsEnabled) {
			return;
		}

		if (MediaDiskCache.TryGetExistingFile(cacheKey, FileSize, out _)) {
			return;
		}

		if (MemoryStream != null) {
			MediaDiskCache.TryStore(cacheKey, MemoryStream.ToArray());
			return;
		}

		if (!HasCompleted) {
			return;
		}

		Uri uri = Uri;
		MediaCacheKey key = cacheKey;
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
	/// Keeps the in-memory stream alive while a player reads from it. Dispose the lease when the
	/// player stops using <see cref="MemoryStream"/>.
	/// </summary>
	public IDisposable Pin() {
		Interlocked.Increment(ref pinCount);
		return new PinLease(this);
	}

	private sealed class PinLease(VideoCacheItem item) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				Interlocked.Decrement(ref item.pinCount);
			}
		}
	}

	internal bool IsInUse => Volatile.Read(ref pinCount) > 0 || Updated != null || IsLoading;

	/// <summary>Only RAM copies count; disk-cached videos are played from their file.</summary>
	internal bool CanEvict => !IsNull && HasCompleted && !IsInUse && MemoryStream != null;

	/// <summary>
	/// Called when a view that used this video goes away for good. Drops the RAM copy, or stops an
	/// unfinished download, unless another player still uses it. Disk-cached videos hold no RAM.
	/// </summary>
	public void ReleaseIfUnused() {
		if (IsNull || Volatile.Read(ref pinCount) > 0 || Updated != null) {
			return;
		}

		if (IsLoading || MemoryStream != null) {
			Clear();
		}
	}

	public void Clear() {
		generation++;
		try {
			loadCts?.Cancel();
		} catch (ObjectDisposedException) {
		}
		loadCts = null;
		MemoryStream?.Dispose();
		MemoryStream = null;
		LocalPath = null;
		HasCompleted = false;
		HasError = false;
		IsLoading = false;
		MediaMemoryCache.RemoveVideo(UrlString);
	}

	public static VideoCacheItem Null => new(null, 0);
}
