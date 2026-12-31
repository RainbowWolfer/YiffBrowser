using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public enum ReverseImageSearchEngine {
	SauceNao = 0,
	E621Iqdb = 1,
	GoogleLens = 2,
	Yandex = 3,
}

public static class ReverseImageSearchHelper {
	public const long MaxDirectOriginalBytes = 8L * 1024L * 1024L;

	private static readonly string[] NonImageExtensions = [
		".webm",
		".mp4",
		".swf",
		".zip",
		".mkv",
		".mov",
	];

	public static bool HasSearchableImageUrl(E621Post? post) =>
		!string.IsNullOrWhiteSpace(SelectSearchableImageUrl(post));

	public static string? SelectSearchableImageUrl(E621Post? post) {
		if (post == null) {
			return null;
		}

		E621FileType fileType = post.GetFileType();
		string ext = (post.File?.Ext ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
		bool isVideoOrArchive = fileType.IsVideo() || ext is "webm" or "mp4" or "swf" or "zip" or "mkv" or "mov";
		bool isGif = fileType.IsGif() || ext == "gif";
		bool isHeavyOriginal = (post.File?.Size ?? 0) > MaxDirectOriginalBytes;

		if (isVideoOrArchive || isGif || isHeavyOriginal) {
			if (IsStaticRasterUrl(post.Sample?.URL)) {
				return post.Sample!.URL;
			}
			if (IsStaticRasterUrl(post.Preview?.URL)) {
				return post.Preview!.URL;
			}
			if (IsSearchableImageOrGifUrl(post.Sample?.URL)) {
				return post.Sample!.URL;
			}
			if (!isVideoOrArchive && IsSearchableImageOrGifUrl(post.File?.URL)) {
				return post.File!.URL;
			}
			if (IsStaticRasterUrl(post.RemoteFallbackImageUrl) || IsSearchableImageOrGifUrl(post.RemoteFallbackImageUrl)) {
				return post.RemoteFallbackImageUrl;
			}
			return null;
		}

		if (IsStaticRasterUrl(post.File?.URL)) {
			return post.File!.URL;
		}
		if (IsStaticRasterUrl(post.Sample?.URL)) {
			return post.Sample!.URL;
		}
		if (IsStaticRasterUrl(post.Preview?.URL)) {
			return post.Preview!.URL;
		}
		if (IsSearchableImageOrGifUrl(post.File?.URL)) {
			return post.File!.URL;
		}
		if (IsStaticRasterUrl(post.RemoteFallbackImageUrl) || IsSearchableImageOrGifUrl(post.RemoteFallbackImageUrl)) {
			return post.RemoteFallbackImageUrl;
		}
		return null;
	}

	public static string? BuildSearchUrl(ReverseImageSearchEngine engine, E621Post? post) {
		string? imageUrl = SelectSearchableImageUrl(post);
		if (string.IsNullOrWhiteSpace(imageUrl)) {
			return null;
		}

		string encoded = Uri.EscapeDataString(imageUrl);
		return engine switch {
			ReverseImageSearchEngine.SauceNao => $"https://saucenao.com/search.php?db=999&url={encoded}",
			ReverseImageSearchEngine.E621Iqdb => $"https://e621.net/iqdb_queries?url={encoded}",
			ReverseImageSearchEngine.GoogleLens => $"https://lens.google.com/uploadbyurl?url={encoded}",
			ReverseImageSearchEngine.Yandex => $"https://yandex.com/images/search?rpt=imageview&url={encoded}",
			_ => null,
		};
	}

	public static bool OpenInBrowser(ReverseImageSearchEngine engine, E621Post? post, Action<string>? showToast = null) {
		string? url = BuildSearchUrl(engine, post);
		if (string.IsNullOrWhiteSpace(url)) {
			showToast?.Invoke(LocalizationService.Instance.GetString(LocKeys.E621_Posts_ReverseSearchUnavailableToast));
			return false;
		}

		url.OpenInBrowser();
		return true;
	}

	private static bool IsStaticRasterUrl(string? url) {
		if (!TryGetHttpPath(url, out string path)) {
			return false;
		}

		if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		foreach (string blocked in NonImageExtensions) {
			if (path.EndsWith(blocked, StringComparison.OrdinalIgnoreCase)) {
				return false;
			}
		}

		return true;
	}

	private static bool IsSearchableImageOrGifUrl(string? url) {
		if (!TryGetHttpPath(url, out string path)) {
			return false;
		}

		foreach (string blocked in NonImageExtensions) {
			if (path.EndsWith(blocked, StringComparison.OrdinalIgnoreCase)) {
				return false;
			}
		}

		return true;
	}

	private static bool TryGetHttpPath(string? url, out string path) {
		path = string.Empty;
		if (string.IsNullOrWhiteSpace(url)) {
			return false;
		}

		if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)) {
			return false;
		}

		if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		path = uri.AbsolutePath;
		return true;
	}
}
