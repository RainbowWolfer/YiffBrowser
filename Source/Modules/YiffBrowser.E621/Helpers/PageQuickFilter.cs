using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Helpers;

public readonly record struct PageQuickFilterState(
	string Query,
	PageMediaFilter MediaFilter,
	PageDownloadFilter DownloadFilter,
	bool HighlightedOnly,
	PageQuickSort Sort
) {
	public static PageQuickFilterState Empty { get; } = new(
		string.Empty,
		PageMediaFilter.All,
		PageDownloadFilter.All,
		false,
		PageQuickSort.Default);

	public bool HasFilterCriteria =>
		!string.IsNullOrWhiteSpace(Query)
		|| MediaFilter != PageMediaFilter.All
		|| DownloadFilter != PageDownloadFilter.All
		|| HighlightedOnly;

	public bool IsActive => HasFilterCriteria || Sort != PageQuickSort.Default;

	public int ActiveCriteriaCount {
		get {
			int count = 0;
			if (!string.IsNullOrWhiteSpace(Query)) {
				count++;
			}
			if (MediaFilter != PageMediaFilter.All) {
				count++;
			}
			if (DownloadFilter != PageDownloadFilter.All) {
				count++;
			}
			if (HighlightedOnly) {
				count++;
			}
			if (Sort != PageQuickSort.Default) {
				count++;
			}
			return count;
		}
	}
}

public static class PageQuickFilter {
	public static List<T> Apply<T>(
		IReadOnlyList<T> source,
		Func<T, E621Post> postSelector,
		Func<T, bool> isDownloadedSelector,
		Func<T, bool> isHighlightedSelector,
		PageQuickFilterState state
	) {
		if (source.Count == 0) {
			return [];
		}

		if (!state.IsActive) {
			return [.. source];
		}

		string[] queryTokens = string.IsNullOrWhiteSpace(state.Query)
			? []
			: state.Query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

		List<T> filtered = new(source.Count);
		foreach (T item in source) {
			E621Post post = postSelector(item);
			if (!MatchesMedia(post, state.MediaFilter)) {
				continue;
			}
			if (state.DownloadFilter == PageDownloadFilter.NotDownloaded && isDownloadedSelector(item)) {
				continue;
			}
			if (state.DownloadFilter == PageDownloadFilter.Downloaded && !isDownloadedSelector(item)) {
				continue;
			}
			if (state.HighlightedOnly && !isHighlightedSelector(item)) {
				continue;
			}
			if (queryTokens.Length > 0 && !MatchesQueryTokens(post, queryTokens)) {
				continue;
			}

			filtered.Add(item);
		}

		return ApplySort(filtered, postSelector, state.Sort);
	}

	internal static bool MatchesMedia(E621Post post, PageMediaFilter mediaFilter) {
		if (mediaFilter == PageMediaFilter.All) {
			return true;
		}

		E621FileType fileType = post.GetFileType();
		return mediaFilter switch {
			PageMediaFilter.StaticImages => fileType.IsImage() && fileType != E621FileType.GIF,
			PageMediaFilter.Animated => fileType == E621FileType.GIF || fileType.IsVideo(),
			PageMediaFilter.VideosOnly => fileType.IsVideo(),
			PageMediaFilter.GifsOnly => fileType == E621FileType.GIF,
			_ => true,
		};
	}

	internal static bool MatchesQueryTokens(E621Post post, string[] tokens) {
		HashSet<string>? allTags = null;
		string? idText = null;

		foreach (string rawToken in tokens) {
			bool negate = rawToken.StartsWith('-') && rawToken.Length > 1;
			string token = negate ? rawToken[1..] : rawToken;
			if (token.Length == 0) {
				continue;
			}

			allTags ??= post.Tags?.GetAllTags() ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			bool matched = MatchesSingleToken(post, allTags, ref idText, token);
			if (negate ? matched : !matched) {
				return false;
			}
		}

		return true;
	}

	private static bool MatchesSingleToken(E621Post post, ISet<string> allTags, ref string? idText, string token) {
		// Meta tags (rating:s, score:>50, favcount:>=20, type:webm, etc.) or wildcards go through TagMatcher.
		if (token.Contains(':') || token.Contains('*')) {
			return TagMatcher.MatchesExpression(allTags, token, post, post.Rating);
		}

		string normalizedIdToken = token.StartsWith('#') ? token[1..] : token;
		if (normalizedIdToken.Length > 0 && int.TryParse(normalizedIdToken, out int targetId) && post.ID == targetId) {
			return true;
		}

		idText ??= post.ID.ToString();
		if (normalizedIdToken.Length > 0 && idText.Contains(normalizedIdToken, StringComparison.Ordinal)) {
			return true;
		}

		if (allTags.Contains(token)) {
			return true;
		}

		foreach (string tag in allTags) {
			if (tag.Contains(token, StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}

		if (!string.IsNullOrWhiteSpace(post.UploaderName)
			&& post.UploaderName.Contains(token, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}

		return false;
	}

	private static List<T> ApplySort<T>(List<T> items, Func<T, E621Post> postSelector, PageQuickSort sort) {
		if (items.Count <= 1 || sort == PageQuickSort.Default) {
			return items;
		}

		return sort switch {
			PageQuickSort.ScoreDesc => [.. items.OrderByDescending(i => postSelector(i).Score?.Total ?? int.MinValue)],
			PageQuickSort.FavoritesDesc => [.. items.OrderByDescending(i => postSelector(i).FavCount)],
			PageQuickSort.ResolutionDesc => [.. items.OrderByDescending(i => ComputeResolutionArea(postSelector(i)))],
			PageQuickSort.FileSizeDesc => [.. items.OrderByDescending(i => postSelector(i).File?.Size ?? 0L)],
			PageQuickSort.NewestFirst => [.. items.OrderByDescending(i => postSelector(i).ID)],
			_ => items,
		};
	}

	private static long ComputeResolutionArea(E621Post post) {
		long w = post.File?.Width ?? 0;
		long h = post.File?.Height ?? 0;
		return w > 0 && h > 0 ? w * h : 0;
	}
}
