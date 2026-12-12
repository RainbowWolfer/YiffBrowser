using RW.Common;
using RW.Common.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public static class BitmapCacheService {
	private static ConcurrentDictionary<string, BitmapCacheItem> Pool { get; } = [];

	public static BitmapCacheItem Get(string? url, MediaCacheKey? cacheKey = null) {
		if (url.IsBlank() || !Uri.TryCreate(url, UriKind.Absolute, out _)) {
			return BitmapCacheItem.Null;
		}
		// GetOrAdd keeps every view on the same item; two items for one url would download twice
		// and each would only notify its own subscribers.
		BitmapCacheItem item = Pool.GetOrAdd(url, static key => new BitmapCacheItem(key));
		item.AttachKey(cacheKey);
		return item;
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

}

public class BitmapCacheItem(string? url) {
	public event TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? Updated;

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

	public bool IsGif { get; } = url != null && url.EndsWith(".gif");

	public BitmapImage? Image { get; private set; }
	public GifImage? GifImage { get; private set; }

	public bool HasError { get; private set; } = false;
	public bool HasCompleted { get; private set; } = false;
	public bool IsLoading { get; private set; } = false;

	public Exception? Error { get; private set; }

	private int lastProgress = 0;

	/// <summary>Bumped by <see cref="Clear"/> so a download started before it is discarded.</summary>
	private int generation = 0;

	private MediaCacheKey? cacheKey;
	private CancellationTokenSource? loadCts;

	public void AttachKey(MediaCacheKey? key) {
		if (key != null && cacheKey == null) {
			cacheKey = key;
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
				byte[] data = await MediaDownloadService.DownloadAsync(uri, MediaDownloadPriority.Background).ConfigureAwait(false);
				MediaDiskCache.TryStore(key, data);
			} catch (Exception ex) {
				Debug.WriteLine(ex);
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

		if (HasCompleted) {
			RaiseUpdated(new CacheLoadingModel(true, false, true, 100));
			return;
		}

		if (IsLoading) {
			MediaDownloadService.RaisePriority(Uri, priority);
			RaiseUpdated(new CacheLoadingModel(true, false, false, lastProgress));
			return;
		}

		// A failed item is reset here so that reopening a post retries it.
		if (HasError) {
			Clear();
		}

		IsLoading = true;
		lastProgress = 0;
		loadCts = new CancellationTokenSource();
		RaiseUpdated(new CacheLoadingModel(false, false, false, 0));

		_ = LoadAsync(Uri, generation, priority, loadCts.Token);
	}

	/// <summary>
	/// Abandons an in-flight download so a higher-priority request can take the slot.
	/// Completed cache entries are left alone.
	/// </summary>
	public void CancelIfLoading() {
		if (!IsLoading || HasCompleted) {
			return;
		}

		generation++;
		IsLoading = false;
		try {
			loadCts?.Cancel();
		} catch (ObjectDisposedException) {
		}
	}

	private async Task LoadAsync(Uri uri, int startedGeneration, MediaDownloadPriority priority, CancellationToken token) {
		bool retriedDisk = false;

		while (true) {
			bool fromDisk = false;
			try {
				byte[] data;
				if (!retriedDisk && cacheKey != null && MediaDiskCache.TryRead(cacheKey, out byte[] cached)) {
					data = cached;
					fromDisk = true;
				} else {
					data = await MediaDownloadService.DownloadAsync(uri, priority, OnProgress, token).ConfigureAwait(false);
					if (cacheKey != null) {
						MediaDiskCache.TryStore(cacheKey, data);
					}
				}

				if (startedGeneration != generation) {
					return;
				}

				if (IsGif) {
					GifImage gifImage = new(uri);
					gifImage.Load(data);
					GifImage = gifImage;
				} else {
					Image = CreateFrozenImage(data);
				}

				Complete();
				return;
			} catch (OperationCanceledException) {
				if (startedGeneration == generation) {
					IsLoading = false;
				}
				return;
			} catch (Exception ex) {
				Debug.WriteLine(ex);
				if (fromDisk && cacheKey != null && !retriedDisk) {
					MediaDiskCache.Delete(cacheKey);
					retriedDisk = true;
					continue;
				}

				if (startedGeneration == generation) {
					Fail(ex);
				}
				return;
			}
		}
	}

	/// <summary>
	/// Decoded on the calling (background) thread and frozen, so it can be handed to the UI
	/// thread afterwards.
	/// </summary>
	private static BitmapImage CreateFrozenImage(byte[] data) {
		using MemoryStream stream = new(data, writable: false);

		BitmapImage image = new();
		image.BeginInit();
		// OnLoad decodes right here so the stream can be released and the image frozen.
		image.CacheOption = BitmapCacheOption.OnLoad;
		image.StreamSource = stream;
		image.EndInit();
		image.Freeze();

		return image;
	}

	private void OnProgress(int percent) {
		// Every report crosses to the UI thread, so only forward meaningful steps.
		if (percent < 100 && percent - lastProgress < 5) {
			return;
		}

		lastProgress = percent;
		RaiseUpdated(new CacheLoadingModel(true, false, false, percent));
	}

	private void Complete() {
		IsLoading = false;
		HasError = false;
		Error = null;
		HasCompleted = true;
		lastProgress = 100;

		RaiseUpdated(new CacheLoadingModel(true, false, true, 100));
	}

	private void Fail(Exception exception) {
		IsLoading = false;
		HasError = true;
		Error = exception;

		RaiseUpdated(new CacheLoadingModel(true, true, false, 0, exception));
	}

	/// <summary>
	/// Downloads run on background threads while every consumer updates WPF state, so events are
	/// always delivered on the UI thread. State is set before raising, so handlers see it either
	/// way.
	/// </summary>
	private void RaiseUpdated(CacheLoadingModel model) {
		if (Updated is null) {
			return;
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher is null || dispatcher.CheckAccess()) {
			Updated?.Invoke(this, model);
		} else {
			_ = dispatcher.BeginInvoke(() => Updated?.Invoke(this, model));
		}
	}

	// Clear 可能会有很多的问题，二次载入相关的问题。
	public void Clear() {
		generation++;
		try {
			loadCts?.Cancel();
		} catch (ObjectDisposedException) {
		}
		Image = null;
		GifImage = null;
		HasCompleted = false;
		HasError = false;
		IsLoading = false;
		Error = null;
		lastProgress = 0;
	}

	public static BitmapCacheItem Null => new(null);
}
