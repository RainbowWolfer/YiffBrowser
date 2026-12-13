using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class LittleFeaturesTests {

	[Fact]
	public void WelcomeInLanguages_returns_e621_day_greeting_on_june_21() {
		WelcomeGreeting? special = WelcomeInLanguages.GetSpecialGreeting(new DateTime(2026, 6, 21));

		Assert.NotNull(special);
		Assert.True(special.Value.IsSpecial);
		Assert.Contains("e621", special.Value.Text, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void WelcomeInLanguages_detects_account_anniversary_and_leap_day() {
		DateTime created = new(2021, 12, 13);
		WelcomeGreeting? special = WelcomeInLanguages.GetSpecialGreeting(new DateTime(2026, 12, 13), created);

		Assert.NotNull(special);
		Assert.Equal("Happy 5th Anniversary!", special.Value.Text);

		Assert.True(WelcomeInLanguages.IsAccountAnniversary(new DateTime(2026, 2, 28), new DateTime(2024, 2, 29), out int leapYears));
		Assert.Equal(2, leapYears);
	}

	[Fact]
	public void WelcomeInLanguages_force_flags_and_holiday_themes_work_for_all_five_holidays() {
		DateTime normalDay = new(2026, 4, 10);

		WelcomeGreeting? e621 = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, forceE621Day: true, false, false, false, false);
		WelcomeGreeting? anniv = WelcomeInLanguages.GetSpecialGreeting(normalDay, new DateTime(2023, 1, 1), false, forceAnniversary: true, false, false, false);
		WelcomeGreeting? newYear = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, forceNewYear: true, false, false);
		WelcomeGreeting? halloween = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, forceHalloween: true, false);
		WelcomeGreeting? christmas = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, false, forceChristmas: true);

		Assert.Equal(HolidayKind.E621Day, e621?.Holiday);
		Assert.Equal("Happy 3rd Anniversary!", anniv?.Text);
		Assert.Equal(HolidayKind.AccountAnniversary, anniv?.Holiday);
		Assert.Equal(HolidayKind.NewYear, newYear?.Holiday);
		Assert.Equal(HolidayKind.Halloween, halloween?.Holiday);
		Assert.Equal(HolidayKind.Christmas, christmas?.Holiday);

		HolidayKind[] allHolidays = [
			HolidayKind.E621Day,
			HolidayKind.AccountAnniversary,
			HolidayKind.NewYear,
			HolidayKind.Halloween,
			HolidayKind.Christmas,
		];
		foreach (HolidayKind kind in allHolidays) {
			HolidayTheme? theme = HolidayTheme.ForKind(kind);
			Assert.NotNull(theme);
			Assert.NotEmpty(theme!.ConfettiColors);
		}
	}

	[Fact]
	public void WelcomeInLanguages_random_avoids_excluded_greeting() {
		WelcomeGreeting first = WelcomeInLanguages.GetRandom();
		WelcomeGreeting next = WelcomeInLanguages.GetRandom(exclude: first);

		Assert.NotEqual(first, next);
		Assert.False(string.IsNullOrWhiteSpace(next.Text));
		Assert.False(string.IsNullOrWhiteSpace(next.Language));
	}

	[Fact]
	public void CommonTagsHelper_computes_categorized_intersection_in_priority_order() {
		E621Post post1 = new() {
			ID = 1,
			Tags = new Tags {
				Artist = ["alpha_artist", "only_one"],
				Species = ["wolf", "canine"],
				General = ["solo", "night", "blue_eyes"],
			},
		};
		E621Post post2 = new() {
			ID = 2,
			Tags = new Tags {
				Artist = ["alpha_artist"],
				Species = ["wolf", "fox"],
				General = ["night", "solo", "day"],
			},
		};

		List<CommonTagItem> common = CommonTagsHelper.ComputeCommonTags([post1, post2]);

		Assert.Equal(
			[
				("alpha_artist", E621TagCategory.Artists),
				("wolf", E621TagCategory.Species),
				("night", E621TagCategory.General),
				("solo", E621TagCategory.General),
			],
			common.Select(c => (c.Name, c.Category)).ToArray());
	}

	[Fact]
	public void ColorPaletteHelper_extracts_distinct_dominant_swatches() {
		// Build a small BGRA32 buffer with 3 clearly distinct colors: red, green, blue.
		byte[] pixels = new byte[30 * 4];
		for (int i = 0; i < 10; i++) {
			int o = i * 4;
			pixels[o + 0] = 20;  // B
			pixels[o + 1] = 20;  // G
			pixels[o + 2] = 230; // R
			pixels[o + 3] = 255; // A
		}
		for (int i = 10; i < 20; i++) {
			int o = i * 4;
			pixels[o + 0] = 30;
			pixels[o + 1] = 210;
			pixels[o + 2] = 30;
			pixels[o + 3] = 255;
		}
		for (int i = 20; i < 30; i++) {
			int o = i * 4;
			pixels[o + 0] = 220;
			pixels[o + 1] = 40;
			pixels[o + 2] = 40;
			pixels[o + 3] = 255;
		}

		List<PaletteSwatch> swatches = ColorPaletteHelper.ExtractFromBgra32(pixels, maxColors: 5);

		Assert.Equal(3, swatches.Count);
		Assert.Contains(swatches, s => s.Color.R > 200 && s.Color.G < 50);
		Assert.Contains(swatches, s => s.Color.G > 190 && s.Color.R < 50);
		Assert.Contains(swatches, s => s.Color.B > 200 && s.Color.R < 60);
	}

	[Fact]
	public void SearchTipsHelper_returns_non_empty_tip_and_varies() {
		EmptyStateTip tip1 = SearchTipsHelper.GetRandom();
		EmptyStateTip tip2 = SearchTipsHelper.GetRandom(exclude: tip1);

		Assert.False(string.IsNullOrWhiteSpace(tip1.Kaomoji));
		Assert.False(string.IsNullOrWhiteSpace(tip1.Syntax));
		Assert.False(string.IsNullOrWhiteSpace(tip1.Description));
		Assert.NotEqual(tip1.Syntax, tip2.Syntax);
	}

	[Fact]
	public void ModuleTypeAccentBrushConverter_assigns_five_distinct_colors() {
		ModuleType[] all = Enum.GetValues<ModuleType>();
		Color[] colors = all.Select(m => ModuleTypeAccentBrushConverter.GetBrush(m).Color).ToArray();

		Assert.Equal(5, all.Length);
		Assert.Equal(5, colors.Distinct().Count());
	}

	[Fact]
	public void SessionStatsService_tracks_unique_posts_ratings_sites_and_top_tags() {
		SessionStatsService stats = SessionStatsService.Instance;
		stats.Reset();

		E621Post p1 = new() {
			ID = 101,
			Rating = E621Rating.Safe,
			Tags = new Tags {
				Artist = ["wolf_artist", "conditional_dnp"],
				Species = ["wolf"],
				General = ["night", "solo"],
			},
		};
		E621Post p2 = new() {
			ID = 102,
			Rating = E621Rating.Questionable,
			Tags = new Tags {
				Artist = ["wolf_artist"],
				Species = ["wolf", "fox"],
				General = ["night"],
			},
		};

		stats.RecordPostViewed(p1, ModuleType.E621);
		stats.RecordPostViewed(p1, ModuleType.E621); // duplicate open
		stats.RecordPostViewed(p2, ModuleType.BlepArt);
		stats.RecordSearch();
		stats.RecordFavorited();
		stats.RecordVoted(1);
		stats.RecordVoted(-1);
		stats.RecordDownloaded(3);

		SessionStatsSnapshot snap = stats.GetSnapshot();
		Assert.Equal(2, snap.UniquePostsViewed);
		Assert.Equal(3, snap.TotalPostViews);
		Assert.Equal(1, snap.SafeViewed);
		Assert.Equal(1, snap.QuestionableViewed);
		Assert.Equal(0, snap.ExplicitViewed);
		Assert.Equal(1, snap.SearchesSubmitted);
		Assert.Equal(1, snap.PostsFavorited);
		Assert.Equal(1, snap.UpvotesCast);
		Assert.Equal(1, snap.DownvotesCast);
		Assert.Equal(3, snap.PostsDownloaded);
		Assert.Equal(2, snap.SiteBreakdown.Count);
		Assert.Single(snap.TopArtists);
		Assert.Equal("wolf_artist", snap.TopArtists[0].Name);
		Assert.Equal(2, snap.TopArtists[0].Count);
		Assert.Contains(snap.TopTags, t => t.Name == "night" && t.Count == 2);

		stats.Reset();
		Assert.Equal(0, stats.PostsViewed);
	}

	[Fact]
	public void AppProfileSessionPersistence_RoundTripsDetailLayoutVideoAndImageViewport() {
		AppProfileModel original = new() {
			TabDock = 0, // Left
			PostDetailLayout = new PostDetailLayoutState {
				LeftSideExpanded = false,
				LeftSideWidth = 260,
				RightSideExpanded = true,
				RightSideWidth = 380,
				ShowSlidePanel = true,
				RightDockTabIndex = 2,
				SlideshowIntervalSeconds = 8,
				SlideshowShuffle = true,
			},
			VideoControls = new VideoControlsState {
				ScrubberBarHeight = BaseFramework.Enums.ScrubberBarHeight.Px4,
				Volume = 65,
				IsMuted = true,
				LoopPlayback = false,
			},
			ModuleDockLayouts = [
				new ModuleDockLayoutState {
					Module = "E621",
					OpenPanelIds = ["TagsManagement"],
					SelectedPanelId = "TagsManagement",
					IsCollapsed = false,
					Height = 420,
				},
			],
			Modules = [
				new ModuleSessionState {
					Module = "E621",
					SelectedTabIndex = 1,
					IsTabOverviewVisible = false,
					Tabs = [
						new TabSessionState {
							Tags = ["wolf", "rating:s"],
							CurrentPage = 3,
							ListScrollOffset = 512.5,
							OpenPostDetail = new PostDetailSessionState {
								PostId = 179063,
								VideoPositionMs = 2450,
								ImageViewport = new ImageViewportState {
									RelativeScale = 2.25,
									NormalizedX = 0.35,
									NormalizedY = 0.65,
									Rotation = 90,
								},
								Layout = new PostDetailLayoutState {
									LeftSideExpanded = true,
									LeftSideWidth = 240,
									RightSideExpanded = true,
									RightSideWidth = 340,
									ShowSlidePanel = true,
									RightDockTabIndex = 1,
									SlideshowIntervalSeconds = 3,
									SlideshowShuffle = false,
								},
							},
						},
					],
				},
			],
		};

		string json = Newtonsoft.Json.JsonConvert.SerializeObject(original);
		AppProfileModel? restored = Newtonsoft.Json.JsonConvert.DeserializeObject<AppProfileModel>(json);
		Assert.NotNull(restored);
		Assert.Equal(0, restored!.TabDock);
		Assert.False(restored.PostDetailLayout.LeftSideExpanded);
		Assert.Equal(260, restored.PostDetailLayout.LeftSideWidth);
		Assert.True(restored.PostDetailLayout.RightSideExpanded);
		Assert.Equal(380, restored.PostDetailLayout.RightSideWidth);
		Assert.True(restored.PostDetailLayout.ShowSlidePanel);
		Assert.Equal(2, restored.PostDetailLayout.RightDockTabIndex);
		Assert.Equal(8, restored.PostDetailLayout.SlideshowIntervalSeconds);
		Assert.True(restored.PostDetailLayout.SlideshowShuffle);

		Assert.Equal(BaseFramework.Enums.ScrubberBarHeight.Px4, restored.VideoControls.ScrubberBarHeight);
		Assert.Equal(65, restored.VideoControls.Volume);
		Assert.True(restored.VideoControls.IsMuted);
		Assert.False(restored.VideoControls.LoopPlayback);
		Assert.Equal(420, restored.ModuleDockLayouts[0].Height);

		ModuleSessionState session = Assert.Single(restored.Modules);
		Assert.False(session.IsTabOverviewVisible);
		TabSessionState tab = Assert.Single(session.Tabs);
		Assert.Equal(512.5, tab.ListScrollOffset);
		Assert.NotNull(tab.OpenPostDetail);
		Assert.Equal(179063, tab.OpenPostDetail!.PostId);
		Assert.Equal(2450, tab.OpenPostDetail.VideoPositionMs);
		Assert.NotNull(tab.OpenPostDetail.ImageViewport);
		Assert.Equal(2.25, tab.OpenPostDetail.ImageViewport!.RelativeScale);
		Assert.Equal(0.35, tab.OpenPostDetail.ImageViewport.NormalizedX);
		Assert.Equal(0.65, tab.OpenPostDetail.ImageViewport.NormalizedY);
		Assert.Equal(90, tab.OpenPostDetail.ImageViewport.Rotation);
		Assert.Equal(1, tab.OpenPostDetail.Layout!.RightDockTabIndex);
	}

	[Fact]
	public void VideoControlsParameters_ClampsVolumeAndNormalizesScrubberHeight() {
		VideoControlsParameters p = new();
		p.Apply(new VideoControlsState {
			Volume = 250,
			IsMuted = true,
			LoopPlayback = false,
			ScrubberBarHeight = (BaseFramework.Enums.ScrubberBarHeight)99,
		});

		Assert.Equal(100, p.Volume);
		Assert.True(p.IsMuted);
		Assert.False(p.LoopPlayback);
		Assert.Equal(BaseFramework.Enums.ScrubberBarHeight.Px1, p.ScrubberBarHeight);
		Assert.Equal(1d, p.ScrubberBarPixelHeight);

		p.Volume = -10;
		Assert.Equal(0, p.Volume);

		p.ScrubberBarHeight = BaseFramework.Enums.ScrubberBarHeight.Px6;
		Assert.Equal(6d, p.ScrubberBarPixelHeight);
	}
}
