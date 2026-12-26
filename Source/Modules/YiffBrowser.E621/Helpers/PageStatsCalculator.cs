using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Helpers;

internal sealed record PageHighlightHitItem(HighlightBadge Badge, int Count);

internal sealed record PageRuleHitItem(string Rule, int Count);

internal sealed record PageStatsSnapshot(
	int FetchedCount,
	int VisibleCount,
	int BlacklistedCount,
	int BlacklistedHiddenCount,
	int BlacklistedCoveredCount,
	int ManuallyHiddenCount,
	int ExemptCount,
	int HighlightedCount,
	int DownloadedCount,
	int SafeCount,
	int QuestionableCount,
	int ExplicitCount,
	int ImageCount,
	int GifCount,
	int VideoCount,
	IReadOnlyList<PageHighlightHitItem> MatchedHighlights,
	IReadOnlyList<PageRuleHitItem> MatchedBlacklistRules
) {
	public static PageStatsSnapshot Empty { get; } = new(
		0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], []);
}

internal static class PageStatsCalculator {
	public static PageStatsSnapshot Compute(
		IReadOnlyList<E621Post>? fetchedPosts,
		ModuleTagListsState? tagListsState,
		BlacklistDisplayMode blacklistMode,
		bool bypassHiddenFilter,
		Func<int, bool>? isManuallyHidden = null,
		Func<int, bool>? isExempt = null,
		Func<E621Post, bool>? isDownloaded = null
	) {
		if (fetchedPosts is not { Count: > 0 }) {
			return PageStatsSnapshot.Empty;
		}

		int fetched = fetchedPosts.Count;
		int visible = 0;
		int blacklisted = 0;
		int blacklistedHidden = 0;
		int blacklistedCovered = 0;
		int manuallyHidden = 0;
		int exempt = 0;
		int highlighted = 0;
		int downloaded = 0;
		int safe = 0;
		int questionable = 0;
		int @explicit = 0;
		int images = 0;
		int gifs = 0;
		int videos = 0;

		Dictionary<string, (HighlightBadge Badge, int Count)> highlightMap = new(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> ruleMap = new(StringComparer.OrdinalIgnoreCase);

		foreach (E621Post post in fetchedPosts) {
			switch (post.Rating) {
				case E621Rating.Safe:
					safe++;
					break;
				case E621Rating.Questionable:
					questionable++;
					break;
				case E621Rating.Explicit:
					@explicit++;
					break;
			}

			E621FileType fileType = post.GetFileType();
			if (fileType.IsVideo()) {
				videos++;
			} else if (fileType.IsGif()) {
				gifs++;
			} else if (fileType.IsImage()) {
				images++;
			}

			if (isDownloaded?.Invoke(post) == true) {
				downloaded++;
			}

			bool postExempt = post.ID > 0 && isExempt?.Invoke(post.ID) == true;
			if (postExempt) {
				exempt++;
			}

			bool postHidden = !bypassHiddenFilter && post.ID > 0 && isManuallyHidden?.Invoke(post.ID) == true;
			if (postHidden) {
				manuallyHidden++;
			}

			PostTagAppearance eval = tagListsState != null
				? TagListsEvaluator.Evaluate(tagListsState, post, isExempt: postExempt)
				: PostTagAppearance.Empty;

			if (eval.Highlights.Count > 0) {
				highlighted++;
				HashSet<string> seenRulesOnPost = new(StringComparer.OrdinalIgnoreCase);
				foreach (HighlightBadge badge in eval.Highlights) {
					string key = !string.IsNullOrEmpty(badge.RuleId)
						? $"{badge.GroupId}:{badge.RuleId}"
						: $"{badge.GroupName}:{badge.Name}:{badge.TagsSummary}";
					if (!seenRulesOnPost.Add(key)) {
						continue;
					}
					if (highlightMap.TryGetValue(key, out (HighlightBadge Badge, int Count) existing)) {
						highlightMap[key] = (existing.Badge, existing.Count + 1);
					} else {
						highlightMap[key] = (badge, 1);
					}
				}
			}

			if (eval.IsBlacklisted) {
				blacklisted++;
				foreach (string line in eval.MatchedBlockLines) {
					if (string.IsNullOrWhiteSpace(line)) {
						continue;
					}
					ruleMap[line] = ruleMap.TryGetValue(line, out int c) ? c + 1 : 1;
				}

				if (!postHidden) {
					if (blacklistMode == BlacklistDisplayMode.Hide) {
						blacklistedHidden++;
					} else {
						blacklistedCovered++;
					}
				}
			}

			if (!postHidden && !(eval.IsBlacklisted && blacklistMode == BlacklistDisplayMode.Hide)) {
				visible++;
			}
		}

		List<PageHighlightHitItem> matchedHighlights = highlightMap.Values
			.OrderByDescending(x => x.Count)
			.ThenBy(x => x.Badge.Name, StringComparer.OrdinalIgnoreCase)
			.Select(x => new PageHighlightHitItem(x.Badge, x.Count))
			.ToList();

		List<PageRuleHitItem> matchedRules = ruleMap
			.OrderByDescending(kv => kv.Value)
			.ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
			.Select(kv => new PageRuleHitItem(kv.Key, kv.Value))
			.ToList();

		return new PageStatsSnapshot(
			FetchedCount: fetched,
			VisibleCount: visible,
			BlacklistedCount: blacklisted,
			BlacklistedHiddenCount: blacklistedHidden,
			BlacklistedCoveredCount: blacklistedCovered,
			ManuallyHiddenCount: manuallyHidden,
			ExemptCount: exempt,
			HighlightedCount: highlighted,
			DownloadedCount: downloaded,
			SafeCount: safe,
			QuestionableCount: questionable,
			ExplicitCount: @explicit,
			ImageCount: images,
			GifCount: gifs,
			VideoCount: videos,
			MatchedHighlights: matchedHighlights,
			MatchedBlacklistRules: matchedRules);
	}
}

internal enum PageRequestGateDecision {
	ExecuteImmediately,
	ScheduleAfterCooldown,
	RejectedByCooldown,
}

internal sealed class PageRequestCooldownGate {
	public const int DefaultCooldownMs = 500;

	private readonly Func<long> clockMs;
	private readonly int cooldownMs;
	private long lastDispatchMs = -1;

	public PageRequestCooldownGate(int cooldownMs = DefaultCooldownMs, Func<long>? clockMs = null) {
		this.cooldownMs = Math.Max(0, cooldownMs);
		this.clockMs = clockMs ?? (() => Environment.TickCount64);
	}

	public int CooldownMs => cooldownMs;

	public bool IsInCooldown(out TimeSpan remaining) {
		if (lastDispatchMs < 0 || cooldownMs <= 0) {
			remaining = TimeSpan.Zero;
			return false;
		}
		long elapsed = clockMs() - lastDispatchMs;
		if (elapsed >= cooldownMs) {
			remaining = TimeSpan.Zero;
			return false;
		}
		remaining = TimeSpan.FromMilliseconds(Math.Max(16, cooldownMs - elapsed));
		return true;
	}

	public PageRequestGateDecision TryAcquire(bool isSamePageRefresh, out TimeSpan remainingCooldown) {
		long now = clockMs();
		if (lastDispatchMs < 0 || cooldownMs <= 0 || (now - lastDispatchMs) >= cooldownMs) {
			lastDispatchMs = now;
			remainingCooldown = TimeSpan.FromMilliseconds(cooldownMs);
			return PageRequestGateDecision.ExecuteImmediately;
		}

		long leftMs = Math.Max(16, cooldownMs - (now - lastDispatchMs));
		remainingCooldown = TimeSpan.FromMilliseconds(leftMs);
		return isSamePageRefresh
			? PageRequestGateDecision.RejectedByCooldown
			: PageRequestGateDecision.ScheduleAfterCooldown;
	}

	public void MarkDispatchedNow() {
		lastDispatchMs = clockMs();
	}
}
