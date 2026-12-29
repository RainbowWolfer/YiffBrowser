using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public class PageStatsAndCursorTests {
	private static E621Post CreatePost(int id, E621Rating rating, string ext, params string[] tags) => new() {
		ID = id,
		Rating = rating,
		File = new File { Ext = ext, URL = $"https://static1.e621.net/{id}.{ext}" },
		Preview = new Preview { URL = $"https://static1.e621.net/p{id}.jpg" },
		Sample = new Sample { URL = $"https://static1.e621.net/s{id}.jpg" },
		Tags = new Tags { General = [.. tags] },
	};

	[Fact]
	public void PageStatsCalculator_ComputesCountsBreakdownsAndRuleHitsAccurately() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = true,
					Rules = ["gore", " arachnid   spider "],
				},
			],
			HighlightGroups = [
				new HighlightGroupState {
					Id = "g1",
					Name = "Favorites",
					IsEnabled = true,
					Rules = [
						new HighlightRuleState {
							Id = "r_wolf",
							Name = "Wolf",
							Tags = ["wolf"],
							Color = "#3B82F6",
							Glyph = "Star_Regular",
						},
						new HighlightRuleState {
							Id = "r_snow",
							Name = "Snow",
							Tags = ["snow"],
							Color = "#06B6D4",
							Glyph = "Sparkle_Regular",
						},
					],
				},
			],
		};

		E621Post[] posts = [
			CreatePost(1, E621Rating.Safe, "png", "wolf", "snow"),
			CreatePost(2, E621Rating.Safe, "gif", "wolf"),
			CreatePost(3, E621Rating.Explicit, "webm", "gore"),
			CreatePost(4, E621Rating.Questionable, "jpg", "arachnid", "spider"),
			CreatePost(5, E621Rating.Explicit, "png", "gore", "wolf"), // exempted below
			CreatePost(6, E621Rating.Safe, "jpg", "cat"), // manually hidden below
		];

		PageStatsSnapshot hideModeStats = PageStatsCalculator.Compute(
			fetchedPosts: posts,
			tagListsState: state,
			blacklistMode: BlacklistDisplayMode.Hide,
			bypassHiddenFilter: false,
			isManuallyHidden: id => id == 6,
			isExempt: id => id == 5,
			isDownloaded: p => p.ID is 1 or 2);

		Assert.Equal(6, hideModeStats.FetchedCount);
		// Visible: #1, #2, #5 (#3 & #4 hidden by blacklist Hide mode; #6 hidden manually)
		Assert.Equal(3, hideModeStats.VisibleCount);
		Assert.Equal(2, hideModeStats.BlacklistedCount);
		Assert.Equal(2, hideModeStats.BlacklistedHiddenCount);
		Assert.Equal(0, hideModeStats.BlacklistedCoveredCount);
		Assert.Equal(1, hideModeStats.ManuallyHiddenCount);
		Assert.Equal(1, hideModeStats.ExemptCount);
		// Highlighted: #1 (Wolf + Snow), #2 (Wolf), #5 (Wolf — exempt keeps highlights!)
		Assert.Equal(3, hideModeStats.HighlightedCount);
		Assert.Equal(2, hideModeStats.DownloadedCount);

		Assert.Equal(3, hideModeStats.SafeCount);
		Assert.Equal(1, hideModeStats.QuestionableCount);
		Assert.Equal(2, hideModeStats.ExplicitCount);
		Assert.Equal(4, hideModeStats.ImageCount);
		Assert.Equal(1, hideModeStats.GifCount);
		Assert.Equal(1, hideModeStats.VideoCount);

		Assert.Equal(2, hideModeStats.MatchedHighlights.Count);
		Assert.Equal("Wolf", hideModeStats.MatchedHighlights[0].Badge.Name);
		Assert.Equal(3, hideModeStats.MatchedHighlights[0].Count);
		Assert.Equal("Snow", hideModeStats.MatchedHighlights[1].Badge.Name);
		Assert.Equal(1, hideModeStats.MatchedHighlights[1].Count);

		Assert.Equal(2, hideModeStats.MatchedBlacklistRules.Count);
		Assert.Contains(hideModeStats.MatchedBlacklistRules, r => r.Rule == "gore" && r.Count == 1);
		Assert.Contains(hideModeStats.MatchedBlacklistRules, r => r.Rule == "arachnid   spider" && r.Count == 1);

		PageStatsSnapshot coverModeStats = PageStatsCalculator.Compute(
			fetchedPosts: posts,
			tagListsState: state,
			blacklistMode: BlacklistDisplayMode.Overlay,
			bypassHiddenFilter: false,
			isManuallyHidden: id => id == 6,
			isExempt: id => id == 5);

		// In Cover mode, blacklisted posts #3 and #4 remain visible in grid (covered), only #6 is manually hidden.
		Assert.Equal(5, coverModeStats.VisibleCount);
		Assert.Equal(0, coverModeStats.BlacklistedHiddenCount);
		Assert.Equal(2, coverModeStats.BlacklistedCoveredCount);
	}

	[Fact]
	public void PageRequestCooldownGate_BlocksRefreshSpamAndCoalescesPageChangesWithin500Ms() {
		long fakeClockMs = 1000;
		PageRequestCooldownGate gate = new(cooldownMs: 500, clockMs: () => fakeClockMs);

		// Initial dispatch fires immediately.
		PageRequestGateDecision first = gate.TryAcquire(isSamePageRefresh: true, out TimeSpan rem1);
		Assert.Equal(PageRequestGateDecision.ExecuteImmediately, first);
		Assert.Equal(500, rem1.TotalMilliseconds);

		// Same-page refresh 150ms later is rejected by 0.5s cooldown.
		fakeClockMs = 1150;
		PageRequestGateDecision spamRefresh = gate.TryAcquire(isSamePageRefresh: true, out TimeSpan rem2);
		Assert.Equal(PageRequestGateDecision.RejectedByCooldown, spamRefresh);
		Assert.Equal(350, rem2.TotalMilliseconds);

		// Page change 200ms after first dispatch schedules a coalesced trailing request instead of dropping user's page flip.
		fakeClockMs = 1200;
		PageRequestGateDecision rapidPageTurn = gate.TryAcquire(isSamePageRefresh: false, out TimeSpan rem3);
		Assert.Equal(PageRequestGateDecision.ScheduleAfterCooldown, rapidPageTurn);
		Assert.Equal(300, rem3.TotalMilliseconds);

		// Once 500ms has elapsed, the next request executes immediately again.
		fakeClockMs = 1500;
		PageRequestGateDecision afterCooldown = gate.TryAcquire(isSamePageRefresh: true, out _);
		Assert.Equal(PageRequestGateDecision.ExecuteImmediately, afterCooldown);
	}

	[Fact]
	public void ShouldHideCursorAfterIdle_EnforcesAllSafetyGuards() {
		Assert.True(PostDetailView.ShouldHideCursorAfterIdle(
			idleElapsedMs: 2000,
			isWindowActive: true,
			isPointerInViewport: true,
			isAnyMouseButtonPressed: false,
			isCoveredByBlacklist: false,
			hasOpenOverlayOrMenu: false,
			isOverInteractiveControl: false));

		// Not yet idle for 2000ms
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(
			idleElapsedMs: 1999,
			isWindowActive: true,
			isPointerInViewport: true,
			isAnyMouseButtonPressed: false,
			isCoveredByBlacklist: false,
			hasOpenOverlayOrMenu: false,
			isOverInteractiveControl: false));

		// Inactive window, outside viewport, dragging, blacklist-covered, open menu, or hovering controls must NOT hide cursor
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, isWindowActive: false, true, false, false, false, false));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, true, isPointerInViewport: false, false, false, false, false));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, true, true, isAnyMouseButtonPressed: true, false, false, false));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, true, true, false, isCoveredByBlacklist: true, false, false));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, true, true, false, false, hasOpenOverlayOrMenu: true, false));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(2500, true, true, false, false, false, isOverInteractiveControl: true));
	}

	[Fact]
	public void MediaCursorAutoHideMode_RespectsOffFullscreenOnlyAndAlways() {
		Assert.False(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.Off, isFullScreen: false));
		Assert.False(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.Off, isFullScreen: true));

		Assert.False(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.FullscreenOnly, isFullScreen: false));
		Assert.True(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.FullscreenOnly, isFullScreen: true));

		Assert.True(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.Always, isFullScreen: false));
		Assert.True(PostDetailView.IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode.Always, isFullScreen: true));

		// End-to-end ShouldHideCursorAfterIdle gating with mode + fullscreen state
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(
			idleElapsedMs: 2500,
			isWindowActive: true,
			isPointerInViewport: true,
			isAnyMouseButtonPressed: false,
			isCoveredByBlacklist: false,
			hasOpenOverlayOrMenu: false,
			isOverInteractiveControl: false,
			mode: MediaCursorAutoHideMode.FullscreenOnly,
			isFullScreen: false));
		Assert.True(PostDetailView.ShouldHideCursorAfterIdle(
			idleElapsedMs: 2500,
			isWindowActive: true,
			isPointerInViewport: true,
			isAnyMouseButtonPressed: false,
			isCoveredByBlacklist: false,
			hasOpenOverlayOrMenu: false,
			isOverInteractiveControl: false,
			mode: MediaCursorAutoHideMode.FullscreenOnly,
			isFullScreen: true));
		Assert.False(PostDetailView.ShouldHideCursorAfterIdle(
			idleElapsedMs: 2500,
			isWindowActive: true,
			isPointerInViewport: true,
			isAnyMouseButtonPressed: false,
			isCoveredByBlacklist: false,
			hasOpenOverlayOrMenu: false,
			isOverInteractiveControl: false,
			mode: MediaCursorAutoHideMode.Off,
			isFullScreen: true));
	}
}
