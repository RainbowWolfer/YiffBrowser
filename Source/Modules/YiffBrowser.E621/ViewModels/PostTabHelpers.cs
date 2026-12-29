using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

/// <summary>Contract for tab content hosts so session/refresh work across Search/Pool/Relations.</summary>
internal interface IPostTabContent : IDisposable {
	int CurrentPage { get; }
	void RefreshPosts();
	TabSessionState CaptureSessionState(PostTabItem tabItem);
	string? TryGetPageCursor(int page) => null;
}

internal static class PostTabTitleHelper {
	public static string FromTags(string[]? tags) {
		if (tags is null || tags.Length == 0) {
			return LocalizationService.Instance.GetString(LocKeys.E621_Tabs_NewTabTitle);
		}
		if (tags.Length == 1 && string.IsNullOrWhiteSpace(tags[0])) {
			return LocalizationService.Instance.GetString(LocKeys.E621_Tabs_NewTabTitle);
		}
		return string.Join(" ", tags);
	}

	public static string ForPool(int poolId, string? poolName = null) {
		if (!string.IsNullOrWhiteSpace(poolName)) {
			return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePoolNamed, poolName.Replace('_', ' '));
		}
		return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePoolId, poolId);
	}

	public static string ForRelations(int rootPostId) =>
		LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitleRelations, rootPostId);

	public static string ForSet(int setId, string? setName = null) {
		if (!string.IsNullOrWhiteSpace(setName)) {
			return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitleSetNamed, setName.Replace('_', ' '));
		}

		return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitleSetId, setId);
	}

	public static string ForSinglePost(int postId, string? artist = null) {
		if (!string.IsNullOrWhiteSpace(artist)) {
			return $"#{postId} · {artist}";
		}

		return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePostId, postId);
	}

	public static string ForCollection(string? name, IReadOnlyCollection<int>? pinnedPostIds = null) {
		if (!string.IsNullOrWhiteSpace(name)) {
			return name.Trim();
		}

		if (pinnedPostIds is { Count: 1 }) {
			return ForSinglePost(pinnedPostIds.First());
		}

		if (pinnedPostIds is { Count: > 1 }) {
			return LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePinnedCount, pinnedPostIds.Count);
		}

		return LocalizationService.Instance.GetString(LocKeys.E621_Tabs_TitleCollectionFallback);
	}
}
