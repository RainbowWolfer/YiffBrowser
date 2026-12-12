using YiffBrowser.BaseFramework.Logging;

namespace YiffBrowser.BaseFramework.Services;

/// <summary>
/// Decoded images and in-memory videos stay cached for the whole session; nothing is evicted
/// automatically. Only an explicit cache clear drops what no view is using.
/// </summary>
public static class MediaMemoryCache {
	public static void ReleaseUnused() {
		int bitmaps = BitmapCacheService.ReleaseUnused();
		int videos = VideoCacheService.ReleaseUnused();
		TryLog()?.Info("Released unused media from memory ({Bitmaps} images, {Videos} videos)", bitmaps, videos);
	}

	private static IAppLog? TryLog() {
		try {
			return AppLogService.Instance.For(nameof(MediaMemoryCache));
		} catch (InvalidOperationException) {
			return null;
		}
	}
}
