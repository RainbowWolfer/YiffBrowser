using System.Text.RegularExpressions;

namespace YiffBrowser.E621.DText;

public static partial class DTextUrlClassifier {
	private static readonly HashSet<string> SupportedSiteHosts = new(StringComparer.OrdinalIgnoreCase) {
		"e621.net",
		"e926.net",
		"e6ai.net",
		"floofgens.net",
		"blep.art",
	};

	[GeneratedRegex(@"^/(?:posts|post/show)/(?<id>\d+)(?:[/?#].*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex PostPathRegex();

	[GeneratedRegex(@"^/pools/(?<id>\d+)(?:[/?#].*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex PoolPathRegex();

	[GeneratedRegex(@"^/post_sets/(?<id>\d+)(?:[/?#].*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex SetPathRegex();

	[GeneratedRegex(@"^/wiki_pages/(?<slug>[^/?#]+)(?:[/?#].*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex WikiPathRegex();

	public static DTextLinkTarget ClassifyUrl(string urlOrPath) {
		if (string.IsNullOrWhiteSpace(urlOrPath)) {
			return new DTextLinkTarget(DTextLinkKind.ExternalUrl, string.Empty);
		}

		string trimmed = urlOrPath.Trim();

		if (trimmed.StartsWith('/')) {
			return ClassifySiteRelativePath(trimmed, originalUrl: trimmed, isExternalHost: false);
		}

		if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
			&& (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))) {
			string host = uri.Host;
			if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) {
				host = host[4..];
			}

			if (SupportedSiteHosts.Contains(host)) {
				string pathAndQuery = uri.PathAndQuery;
				return ClassifySiteRelativePath(pathAndQuery, originalUrl: trimmed, isExternalHost: true);
			}
		}

		return new DTextLinkTarget(DTextLinkKind.ExternalUrl, trimmed);
	}

	private static DTextLinkTarget ClassifySiteRelativePath(string pathAndQuery, string originalUrl, bool isExternalHost) {
		string path = pathAndQuery;
		string query = string.Empty;
		int hashIdx = path.IndexOf('#');
		if (hashIdx >= 0) {
			path = path[..hashIdx];
		}
		int queryIdx = path.IndexOf('?');
		if (queryIdx >= 0) {
			query = path[(queryIdx + 1)..];
			path = path[..queryIdx];
		}

		Match postMatch = PostPathRegex().Match(path);
		if (postMatch.Success && int.TryParse(postMatch.Groups["id"].Value, out int postId) && postId > 0) {
			return new DTextLinkTarget(DTextLinkKind.Post, originalUrl, TargetId: postId, RelativePath: pathAndQuery);
		}

		Match poolMatch = PoolPathRegex().Match(path);
		if (poolMatch.Success && int.TryParse(poolMatch.Groups["id"].Value, out int poolId) && poolId > 0) {
			return new DTextLinkTarget(DTextLinkKind.Pool, originalUrl, TargetId: poolId, RelativePath: pathAndQuery);
		}

		Match setMatch = SetPathRegex().Match(path);
		if (setMatch.Success && int.TryParse(setMatch.Groups["id"].Value, out int setId) && setId > 0) {
			return new DTextLinkTarget(DTextLinkKind.Set, originalUrl, TargetId: setId, RelativePath: pathAndQuery);
		}

		if (string.Equals(path, "/wiki_pages/show_or_new", StringComparison.OrdinalIgnoreCase)) {
			string? title = TryGetQueryParameter(query, "title");
			if (!string.IsNullOrWhiteSpace(title)) {
				string normalizedTag = NormalizeTag(title);
				if (normalizedTag.Length > 0) {
					return new DTextLinkTarget(DTextLinkKind.Wiki, originalUrl, Tags: [normalizedTag], RelativePath: pathAndQuery);
				}
			}
		}

		Match wikiMatch = WikiPathRegex().Match(path);
		if (wikiMatch.Success) {
			string rawSlug = wikiMatch.Groups["slug"].Value;
			if (!string.Equals(rawSlug, "show_or_new", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(rawSlug, "search", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(rawSlug, "new", StringComparison.OrdinalIgnoreCase)
				&& !int.TryParse(rawSlug, out _)) {
				string normalizedTag = NormalizeTag(rawSlug);
				if (normalizedTag.Length > 0) {
					return new DTextLinkTarget(DTextLinkKind.Wiki, originalUrl, Tags: [normalizedTag], RelativePath: pathAndQuery);
				}
			}
		}

		if (string.Equals(path, "/posts", StringComparison.OrdinalIgnoreCase)) {
			string? tagsParam = TryGetQueryParameter(query, "tags");
			if (!string.IsNullOrWhiteSpace(tagsParam)) {
				string[] tags = tagsParam.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				if (tags.Length > 0) {
					return new DTextLinkTarget(DTextLinkKind.TagSearch, originalUrl, Tags: tags, RelativePath: pathAndQuery);
				}
			}
		}

		return isExternalHost
			? new DTextLinkTarget(DTextLinkKind.ExternalUrl, originalUrl, RelativePath: pathAndQuery)
			: new DTextLinkTarget(DTextLinkKind.SiteRelativeWeb, originalUrl, RelativePath: pathAndQuery);
	}

	private static string? TryGetQueryParameter(string query, string key) {
		if (string.IsNullOrEmpty(query)) {
			return null;
		}

		string[] pairs = query.Split('&', StringSplitOptions.RemoveEmptyEntries);
		foreach (string pair in pairs) {
			int eqIdx = pair.IndexOf('=');
			string k = eqIdx >= 0 ? pair[..eqIdx] : pair;
			if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) {
				string v = eqIdx >= 0 ? pair[(eqIdx + 1)..] : string.Empty;
				return Uri.UnescapeDataString(v.Replace('+', ' '));
			}
		}
		return null;
	}

	public static string NormalizeTag(string rawTag) {
		string decoded = Uri.UnescapeDataString(rawTag.Replace('+', ' ')).Trim();
		int hashIdx = decoded.IndexOf('#');
		if (hashIdx >= 0) {
			decoded = decoded[..hashIdx].Trim();
		}
		return decoded.ToLowerInvariant().Replace(' ', '_');
	}
}
