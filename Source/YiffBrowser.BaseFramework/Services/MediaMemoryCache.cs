using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Logging;

namespace YiffBrowser.BaseFramework.Services;

/// <summary>
/// Shared RAM budget for decoded images and in-memory videos. Only media nothing uses any more
/// (no view listening, no player pinned, not loading) is ever dropped, so what is on screen stays
/// even when it alone exceeds the limit. Disk cache size is separate.
/// </summary>
public static class MediaMemoryCache {
	public const int DefaultLimitMegabytes = 500;
	public const int MaxLimitMegabytes = 65536;
	public const double MaxLimitMegabytesDouble = MaxLimitMegabytes;

	internal const string BitmapPrefix = "b:";
	internal const string VideoPrefix = "v:";

	private static readonly Lock trimLock = new();

	internal static MediaMemoryLru Budget { get; } = new(ToBytes(DefaultLimitMegabytes));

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
		ScheduleTrim();
	}

	public static void NotifyVideoDecoded(string url, long bytes) {
		Budget.Upsert(VideoKey(url), bytes);
		ScheduleTrim();
	}

	private static int trimScheduled;

	/// <summary>
	/// Views subscribe and read cache items on the UI thread, so eviction runs there too; checking
	/// "unused" and dropping the payload can then never interleave with a view picking it up.
	/// </summary>
	internal static void ScheduleTrim() {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null) {
			Trim();
			return;
		}

		if (Interlocked.Exchange(ref trimScheduled, 1) == 1) {
			return;
		}

		dispatcher.BeginInvoke(DispatcherPriority.Background, () => {
			Volatile.Write(ref trimScheduled, 0);
			Trim();
		});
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

	/// <summary>Reads the limit from settings (0 = unlimited) and evicts unused media above it.</summary>
	public static void Trim() {
		lock (trimLock) {
			Budget.MaxBytes = ResolveLimitBytes();
			List<string> keys = Budget.ChooseEvictions(CanEvict);
			if (keys.Count == 0) {
				return;
			}

			foreach (string key in keys) {
				ReleaseOne(key);
			}

			TryLog()?.Info("Evicted {Count} unused media item(s); memory cache now {Bytes} bytes", keys.Count, Budget.CurrentBytes);
		}
	}

	/// <summary>Drops every decoded RAM copy nothing uses, regardless of the limit.</summary>
	public static void ReleaseUnused() {
		lock (trimLock) {
			int bitmaps = BitmapCacheService.ReleaseUnused();
			int videos = VideoCacheService.ReleaseUnused();
			TryLog()?.Info("Released unused media from memory ({Bitmaps} images, {Videos} videos)", bitmaps, videos);
		}
	}

	private static long ResolveLimitBytes() {
		int? megabytes = AppSettingsService.Instance?.Model?.MediaMemoryLimitMegabytes;
		return megabytes switch {
			null => ToBytes(DefaultLimitMegabytes),
			<= 0 => 0,
			int mb => ToBytes(Math.Min(mb, MaxLimitMegabytes)),
		};
	}

	private static long ToBytes(int megabytes) => megabytes * 1024L * 1024L;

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
