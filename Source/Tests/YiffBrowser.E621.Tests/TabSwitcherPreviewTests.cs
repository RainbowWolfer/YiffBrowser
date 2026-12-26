using RW.Icons;
using System.Runtime.CompilerServices;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;
using E621File = YiffBrowser.E621.Models.E621.File;

namespace YiffBrowser.E621.Tests;

public sealed class TabSwitcherPreviewTests {
	private static PostTabItem CreateLightweightTab() =>
		(PostTabItem)RuntimeHelpers.GetUninitializedObject(typeof(PostTabItem));

	[Fact]
	public void UpdateDetailIndicator_TracksDetailPostAndMediaFlags() {
		PostTabItem tab = CreateLightweightTab();
		Assert.Null(tab.DetailPost);
		Assert.False(tab.IsViewingDetail);

		E621Post imagePost = new() {
			ID = 481205,
			Rating = E621Rating.Safe,
			File = new E621File {
				Ext = "png",
				Width = 1920,
				Height = 1080,
				URL = "https://static1.e926.net/data/aa/bb/test_full.png",
			},
			Sample = new Sample {
				Has = true,
				Width = 850,
				Height = 478,
				URL = "https://static1.e926.net/data/sample/aa/bb/test_sample.jpg",
			},
		};

		tab.UpdateDetailIndicator(imagePost, videoPlaying: false);
		Assert.Same(imagePost, tab.DetailPost);
		Assert.True(tab.IsViewingDetail);
		Assert.True(tab.IsViewingImageDetail);
		Assert.False(tab.IsViewingVideoDetail);
		Assert.False(tab.IsVideoPlaying);

		E621Post videoPost = new() {
			ID = 591200,
			Rating = E621Rating.Questionable,
			Duration = "32.4",
			File = new E621File {
				Ext = "webm",
				Width = 1280,
				Height = 720,
				URL = "https://static1.e926.net/data/cc/dd/test_clip.webm",
			},
		};

		tab.UpdateDetailIndicator(videoPost, videoPlaying: true);
		Assert.Same(videoPost, tab.DetailPost);
		Assert.True(tab.IsViewingDetail);
		Assert.False(tab.IsViewingImageDetail);
		Assert.False(tab.IsViewingVideoDetail);
		Assert.True(tab.IsVideoPlaying);

		tab.UpdateDetailIndicator(null, videoPlaying: false);
		Assert.Null(tab.DetailPost);
		Assert.False(tab.IsViewingDetail);
		Assert.False(tab.IsViewingImageDetail);
		Assert.False(tab.IsViewingVideoDetail);
		Assert.False(tab.IsVideoPlaying);
	}

	[Fact]
	public void TabSwitcherEntry_ExposesDetailMetadata_AndSwitchesCleanlyBetweenDetailAndGrid() {
		PostTabItem detailTab = CreateLightweightTab();
		E621Post post = new() {
			ID = 612345,
			Rating = E621Rating.Safe,
			File = new E621File {
				Ext = "jpg",
				Width = 2400,
				Height = 3200,
				URL = "https://static1.e926.net/data/11/22/612345_full.jpg",
			},
			Sample = new Sample {
				Has = true,
				Width = 850,
				Height = 1133,
				URL = "https://static1.e926.net/data/sample/11/22/612345_sample.jpg",
			},
			Tags = new Tags {
				Artist = ["conditional_dnp", "vilkas00"],
			},
		};
		detailTab.UpdateDetailIndicator(post, videoPlaying: false);

		TabSwitcherEntry detailEntry = new(detailTab, tabNumber: 2, isCurrent: false);
		Assert.True(detailEntry.IsViewingDetail);
		Assert.False(detailEntry.IsGridMode);
		Assert.Equal("#612345", detailEntry.DetailPostIdText);
		Assert.Equal("S", detailEntry.DetailRatingShortText);
		Assert.Equal("JPG · 2400×3200", detailEntry.DetailFormatResolutionText);
		Assert.True(detailEntry.HasDetailFormatInfo);
		Assert.Equal("vilkas00", detailEntry.DetailArtistText);
		Assert.True(detailEntry.HasDetailArtist);
		Assert.False(detailEntry.IsDetailVideo);
		Assert.Equal(IconNameEnum.Image_Regular, detailEntry.Icon);
		Assert.Equal(4, detailEntry.GridPreviewTiles.Count);
		detailEntry.ActivatePreview();
		detailEntry.DeactivatePreview();
		Assert.False(detailEntry.ShowDetailLoadingSpinner);

		PostTabItem gridTab = CreateLightweightTab();
		TabSwitcherEntry gridEntry = new(gridTab, tabNumber: 1, isCurrent: true);
		Assert.False(gridEntry.IsViewingDetail);
		Assert.True(gridEntry.IsGridMode);
		gridEntry.ActivatePreview();
		Assert.False(gridEntry.HasAnyGridPreview);
		gridEntry.DeactivatePreview();
	}

	[Fact]
	public void FormatHelpers_HandleVideoDuration_AndArtistFiltering() {
		E621Post videoPost = new() {
			ID = 777001,
			Rating = E621Rating.Explicit,
			Duration = "65",
			File = new E621File {
				Ext = "webm",
				Width = 1920,
				Height = 1080,
			},
			Tags = new Tags {
				Artist = ["avoid_posting", "artist_alpha", "artist_beta", "artist_gamma"],
			},
		};

		Assert.Equal("WEBM · 1920×1080 · 1m:5s", TabSwitcherEntry.FormatDetailMediaSummary(videoPost));
		Assert.Equal("WEBM · 1m:5s", TabSwitcherEntry.FormatVideoOverlayBadge(videoPost));
		Assert.Equal("artist_alpha, artist_beta +1", TabSwitcherEntry.FormatPrimaryArtists(videoPost));

		E621Post metaOnlyArtistPost = new() {
			ID = 777002,
			Tags = new Tags {
				Artist = ["conditional_dnp"],
			},
		};
		Assert.Equal("conditional_dnp", TabSwitcherEntry.FormatPrimaryArtists(metaOnlyArtistPost));
	}

	[Fact]
	public void ResolveDetailCachePlan_PrefersSampleUrl_AndFallsBackToFileOrPreview() {
		E621Post withSample = new() {
			ID = 880001,
			File = new E621File {
				Ext = "png",
				URL = "https://static1.e926.net/data/f1/880001_full.png",
			},
			Sample = new Sample {
				Has = true,
				URL = "https://static1.e926.net/data/sample/f1/880001_sample.jpg",
			},
			Preview = new Preview {
				URL = "https://static1.e926.net/data/preview/f1/880001_preview.jpg",
			},
		};

		(BitmapCacheItem? target, BitmapCacheItem? immediate, BitmapCacheItem? fallback) = TabSwitcherEntry.ResolveDetailCachePlan(withSample);
		Assert.NotNull(target);
		Assert.Equal(withSample.Sample.URL, target!.UrlString);
		Assert.Null(immediate);
		Assert.NotNull(fallback);
		Assert.Equal(withSample.Preview.URL, fallback!.UrlString);

		E621Post gifWithoutSample = new() {
			ID = 880002,
			File = new E621File {
				Ext = "gif",
				URL = "https://static1.e926.net/data/f2/880002_anim.gif",
			},
			Preview = new Preview {
				URL = "https://static1.e926.net/data/preview/f2/880002_preview.jpg",
			},
		};

		(BitmapCacheItem? gifTarget, _, BitmapCacheItem? gifFallback) = TabSwitcherEntry.ResolveDetailCachePlan(gifWithoutSample);
		Assert.NotNull(gifTarget);
		Assert.Equal(gifWithoutSample.File.URL, gifTarget!.UrlString);
		Assert.NotNull(gifFallback);
		Assert.Equal(gifWithoutSample.Preview.URL, gifFallback!.UrlString);
	}
}
