using RW.Common.Helpers;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Helpers;

public static class E621MediaCacheKeys {
	public const string Preview = "preview";
	public const string Sample = "sample";
	public const string File = "file";

	public static MediaCacheKey? For(E621Post? post, string variant, string? url) {
		if (post == null || post.ID <= 0 || url.IsBlank()) {
			return null;
		}

		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) {
			return null;
		}

		return new MediaCacheKey(
			SiteFromHost(uri.Host),
			post.ID,
			variant,
			string.IsNullOrWhiteSpace(post.File?.Md5) ? HashUrl(url) : post.File!.Md5,
			ExtensionFromUrl(uri));
	}

	/// <summary>
	/// Builds a background-safe resolver that looks up an already-downloaded original file
	/// in <see cref="DownloadIndexService"/> for the given site and post ID.
	/// </summary>
	public static Func<string?>? CreateDownloadedFileResolver(ModuleType? moduleType, int postId, IDownloadIndexService? downloadIndex = null) {
		if (moduleType is not { } siteModule || postId <= 0) {
			return null;
		}

		string primarySite = E621API.GetHost(siteModule);
		string? sisterSite = siteModule switch {
			ModuleType.E621 => E621API.GetHost(ModuleType.E926),
			ModuleType.E926 => E621API.GetHost(ModuleType.E621),
			_ => null,
		};
		string itemId = postId.ToString(CultureInfo.InvariantCulture);

		return () => {
			IDownloadIndexService? index = downloadIndex ?? DownloadIndexService.Instance;
			if (index == null) {
				return null;
			}
			if (index.IsDownloaded(primarySite, itemId, out string? path) && !string.IsNullOrWhiteSpace(path)) {
				return path;
			}
			if (sisterSite != null && index.IsDownloaded(sisterSite, itemId, out string? sisterPath) && !string.IsNullOrWhiteSpace(sisterPath)) {
				return sisterPath;
			}
			return null;
		};
	}

	private static string SiteFromHost(string host) {
		host = host.ToLowerInvariant();
		if (host.Contains("e6ai")) {
			return "e6ai";
		}
		if (host.Contains("e926")) {
			return "e926";
		}
		if (host.Contains("e621")) {
			return "e621";
		}
		return "site";
	}

	private static string ExtensionFromUrl(Uri uri) {
		string ext = Path.GetExtension(uri.AbsolutePath);
		return string.IsNullOrEmpty(ext) ? "bin" : ext;
	}

	private static string HashUrl(string url) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16].ToLowerInvariant();
}
