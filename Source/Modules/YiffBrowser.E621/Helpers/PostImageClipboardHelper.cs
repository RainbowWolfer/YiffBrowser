using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Helpers;

internal static class PostImageClipboardHelper {
	private const int ClipboardRetryCount = 5;

	public static bool CopyBitmapToClipboard(BitmapSource? bitmap) {
		if (bitmap == null) {
			return false;
		}

		for (int attempt = 0; attempt < ClipboardRetryCount; attempt++) {
			try {
				Clipboard.SetImage(bitmap);
				return true;
			} catch (COMException) when (attempt < ClipboardRetryCount - 1) {
				Thread.Sleep(20);
			} catch {
				return false;
			}
		}

		return false;
	}

	public static async Task<bool> CopyPostImageAsync(E621Post? post, Action<string>? showToast = null, CancellationToken cancellationToken = default) {
		if (post == null) {
			return false;
		}

		(string? url, string variant, bool isVideo) = ResolveBestCopySource(post);
		if (string.IsNullOrWhiteSpace(url)) {
			showToast?.Invoke("No image available to copy");
			return false;
		}

		BitmapCacheItem cacheItem = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, variant, url));
		using IDisposable pin = cacheItem.Pin();

		BitmapSource? immediate = ExtractBitmap(cacheItem);
		if (immediate != null) {
			bool copied = await CopyOnUiThreadAsync(immediate);
			showToast?.Invoke(copied
				? (isVideo ? "Copied video preview to clipboard" : "Copied image to clipboard")
				: "Failed to copy image to clipboard");
			return copied;
		}

		showToast?.Invoke(isVideo ? "Loading video preview..." : "Copying image...");

		TaskCompletionSource<BitmapSource?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

		void OnUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
			if (args.HasCompleted) {
				tcs.TrySetResult(ExtractBitmap(sender));
			} else if (args.HasError) {
				tcs.TrySetResult(null);
			}
		}

		cacheItem.Updated += OnUpdated;
		try {
			// Check again after subscribing in case loading finished in between.
			BitmapSource? alreadyReady = ExtractBitmap(cacheItem);
			if (alreadyReady != null) {
				tcs.TrySetResult(alreadyReady);
			} else {
				cacheItem.Initialize(MediaDownloadPriority.Critical);
			}

			using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutCts.CancelAfter(TimeSpan.FromSeconds(30));
			using CancellationTokenRegistration reg = timeoutCts.Token.Register(() => tcs.TrySetResult(null));

			BitmapSource? loaded = await tcs.Task;
			if (loaded == null) {
				showToast?.Invoke("Failed to copy image");
				return false;
			}

			bool copied = await CopyOnUiThreadAsync(loaded);
			showToast?.Invoke(copied
				? (isVideo ? "Copied video preview to clipboard" : "Copied image to clipboard")
				: "Failed to copy image to clipboard");
			return copied;
		} finally {
			cacheItem.Updated -= OnUpdated;
		}
	}

	internal static (string? Url, string Variant, bool IsVideo) ResolveBestCopySource(E621Post post) {
		bool isVideo = post.GetFileType().IsVideo();
		if (isVideo) {
			if (!string.IsNullOrWhiteSpace(post.Sample?.URL)) {
				return (post.Sample.URL, E621MediaCacheKeys.Sample, true);
			}
			if (!string.IsNullOrWhiteSpace(post.Preview?.URL)) {
				return (post.Preview.URL, E621MediaCacheKeys.Preview, true);
			}
			return (null, E621MediaCacheKeys.Preview, true);
		}

		if (!string.IsNullOrWhiteSpace(post.File?.URL)) {
			return (post.File.URL, E621MediaCacheKeys.File, false);
		}
		if (!string.IsNullOrWhiteSpace(post.Sample?.URL)) {
			return (post.Sample.URL, E621MediaCacheKeys.Sample, false);
		}
		if (!string.IsNullOrWhiteSpace(post.Preview?.URL)) {
			return (post.Preview.URL, E621MediaCacheKeys.Preview, false);
		}
		return (null, E621MediaCacheKeys.File, false);
	}

	private static BitmapSource? ExtractBitmap(BitmapCacheItem item) =>
		(BitmapSource?)item.Image ?? item.GifImage?.GetPreviewBitmap();

	private static async Task<bool> CopyOnUiThreadAsync(BitmapSource bitmap) {
		if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) {
			return await dispatcher.InvokeAsync(() => CopyBitmapToClipboard(bitmap));
		}
		return CopyBitmapToClipboard(bitmap);
	}
}
