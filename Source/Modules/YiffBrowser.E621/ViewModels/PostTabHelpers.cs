using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.ViewModels;

/// <summary>Contract for tab content hosts so session/refresh work across Search/Pool/Relations.</summary>
internal interface IPostTabContent : IDisposable {
	int CurrentPage { get; }
	void RefreshPosts();
	TabSessionState CaptureSessionState(PostTabItem tabItem);
}

internal static class PostTabTitleHelper {
	public static string FromTags(string[]? tags) {
		if (tags is null || tags.Length == 0) {
			return "New Tab";
		}
		if (tags.Length == 1 && string.IsNullOrWhiteSpace(tags[0])) {
			return "New Tab";
		}
		return string.Join(" ", tags);
	}

	public static string ForPool(int poolId, string? poolName = null) {
		if (!string.IsNullOrWhiteSpace(poolName)) {
			return $"Pool: {poolName.Replace('_', ' ')}";
		}
		return $"Pool #{poolId}";
	}

	public static string ForRelations(int rootPostId) => $"Relations · #{rootPostId}";

	public static string ForSet(int setId, string? setName = null) {
		if (!string.IsNullOrWhiteSpace(setName)) {
			return $"Set: {setName.Replace('_', ' ')}";
		}

		return $"Set #{setId}";
	}

	public static string ForSinglePost(int postId, string? artist = null) {
		if (!string.IsNullOrWhiteSpace(artist)) {
			return $"#{postId} · {artist}";
		}

		return $"Post #{postId}";
	}

	public static string ForCollection(string? name, IReadOnlyCollection<int>? pinnedPostIds = null) {
		if (!string.IsNullOrWhiteSpace(name)) {
			return name.Trim();
		}

		if (pinnedPostIds is { Count: 1 }) {
			return ForSinglePost(pinnedPostIds.First());
		}

		if (pinnedPostIds is { Count: > 1 }) {
			return $"Pinned ({pinnedPostIds.Count})";
		}

		return "Collection";
	}
}
