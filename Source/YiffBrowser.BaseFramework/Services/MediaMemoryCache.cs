using YiffBrowser.BaseFramework.Logging;

namespace YiffBrowser.BaseFramework.Services;

/// <summary>
/// Shared RAM budget for decoded images and in-memory videos.
/// Disk cache size is separate; this only drops decoded payloads.
/// </summary>
public static class MediaMemoryCache {
	public const long DefaultLimitBytes = 384L * 1024 * 1024;

	internal const string BitmapPrefix = "b:";
	internal const string VideoPrefix = "v:";

	private static readonly Lock trimLock = new();

	internal static MediaMemoryLru Budget { get; } = new(DefaultLimitBytes);

	internal static string BitmapKey(string url) => BitmapPrefix + url;

	internal static string VideoKey(string url) => VideoPrefix + url;

	public static void TouchBitmap(string? url) {
		if (!string.IsNullOrEmpty(url)) {
			Budget.Touch(BitmapKey(url));
		}
	}

	public static void TouchVideo(string? url) {
		if (!string.IsNullOrEmpty(url)) {
			Budget.Touch(VideoKey(url));
		}
	}

	public static void NotifyBitmapDecoded(string url, long bytes) {
		Budget.Upsert(BitmapKey(url), bytes);
		Trim();
	}

	public static void NotifyVideoDecoded(string url, long bytes) {
		Budget.Upsert(VideoKey(url), bytes);
		Trim();
	}

	public static void RemoveBitmap(string? url) {
		if (!string.IsNullOrEmpty(url)) {
			Budget.Remove(BitmapKey(url));
		}
	}

	public static void RemoveVideo(string? url) {
		if (!string.IsNullOrEmpty(url)) {
			Budget.Remove(VideoKey(url));
		}
	}

	public static void Trim() {
		lock (trimLock) {
			List<string> keys = Budget.ChooseEvictions(CanEvict);
			if (keys.Count == 0) {
				return;
			}

			foreach (string key in keys) {
				ReleaseOne(key);
			}

			TryLog()?.Info("Evicted {Count} decoded media item(s); budget now {Bytes} bytes", keys.Count, Budget.CurrentBytes);
		}
	}

	/// <summary>
	/// Drops decoded RAM copies. Disk files are left alone unless the caller also cleared them.
	/// Views that still hold a frozen <c>BitmapImage</c> keep showing it until they rebind.
	/// </summary>
	public static void ReleaseAllDecoded() {
		lock (trimLock) {
			int bitmaps = BitmapCacheService.ReleaseAllDecoded();
			int videos = VideoCacheService.ReleaseAllDecoded();
			Budget.Clear();
			TryLog()?.Info("Released decoded media from memory ({Bitmaps} images, {Videos} videos)", bitmaps, videos);
		}
	}

	private static bool CanEvict(string key) {
		if (key.StartsWith(BitmapPrefix, StringComparison.Ordinal)) {
			return BitmapCacheService.CanEvict(key[BitmapPrefix.Length..]);
		}

		if (key.StartsWith(VideoPrefix, StringComparison.Ordinal)) {
			return VideoCacheService.CanEvict(key[VideoPrefix.Length..]);
		}

		return false;
	}

	private static void ReleaseOne(string key) {
		if (key.StartsWith(BitmapPrefix, StringComparison.Ordinal)) {
			BitmapCacheService.ReleaseDecoded(key[BitmapPrefix.Length..]);
			return;
		}

		if (key.StartsWith(VideoPrefix, StringComparison.Ordinal)) {
			VideoCacheService.ReleaseDecoded(key[VideoPrefix.Length..]);
		}
	}

	private static IAppLog? TryLog() {
		try {
			return AppLogService.Instance.For(nameof(MediaMemoryCache));
		} catch (InvalidOperationException) {
			return null;
		}
	}
}
