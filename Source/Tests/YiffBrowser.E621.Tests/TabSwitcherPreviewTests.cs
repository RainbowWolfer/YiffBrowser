using DevExpress.Mvvm;
using RW.Base.WPF.ViewModelServices;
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

	[Fact]
	public void ComputeMosaicSlot_AdaptsCleanlyFor1To4Posts() {
		// Newly constructed tile never exposes invalid 0 RowSpan/ColumnSpan before Bind runs
		TabSwitcherGridTile freshTile = new();
		Assert.Equal(1, freshTile.GridRowSpan);
		Assert.Equal(1, freshTile.GridColumnSpan);

		// 1 post: tile 0 spans entire 2x2 frame; tiles 1..3 hidden
		Assert.Equal((0, 0, 2, 2, true), TabSwitcherEntry.ComputeMosaicSlot(0, 1));
		Assert.False(TabSwitcherEntry.ComputeMosaicSlot(1, 1).Visible);
		Assert.False(TabSwitcherEntry.ComputeMosaicSlot(2, 1).Visible);
		Assert.False(TabSwitcherEntry.ComputeMosaicSlot(3, 1).Visible);

		// 2 posts: left and right 2x1 columns
		Assert.Equal((0, 0, 2, 1, true), TabSwitcherEntry.ComputeMosaicSlot(0, 2));
		Assert.Equal((0, 1, 2, 1, true), TabSwitcherEntry.ComputeMosaicSlot(1, 2));
		Assert.False(TabSwitcherEntry.ComputeMosaicSlot(2, 2).Visible);

		// 3 posts: left 2x1 hero + right 2x 1x1 stack
		Assert.Equal((0, 0, 2, 1, true), TabSwitcherEntry.ComputeMosaicSlot(0, 3));
		Assert.Equal((0, 1, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(1, 3));
		Assert.Equal((1, 1, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(2, 3));
		Assert.False(TabSwitcherEntry.ComputeMosaicSlot(3, 3).Visible);

		// 4 posts: classic 2x2 quadrants
		Assert.Equal((0, 0, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(0, 4));
		Assert.Equal((0, 1, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(1, 4));
		Assert.Equal((1, 0, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(2, 4));
		Assert.Equal((1, 1, 1, 1, true), TabSwitcherEntry.ComputeMosaicSlot(3, 4));
	}

	[Fact]
	public void CloseTabSwitcherEntry_ClosesInPlace_PreservesOrAdvancesSelection_AndAutoClosesAtOneTab() {
		Exception? failure = null;
		Thread sta = new(() => {
			try {
				E621MainViewModel vm = new(null!, null!, null!, null!, null!, null!, null!, null!);
				((ISupportServices)vm).ServiceContainer.RegisterService(
					nameof(E621MainViewModel.SearchPopupService),
					new TypedUIObjectService());

				PostTabItem tab1 = CreateLightweightTab();
				PostTabItem tab2 = CreateLightweightTab();
				PostTabItem tab3 = CreateLightweightTab();
				PostTabItem tab4 = CreateLightweightTab();
				vm.Tabs.Add(tab1);
				vm.Tabs.Add(tab2);
				vm.Tabs.Add(tab3);
				vm.Tabs.Add(tab4);
				vm.TabSelectedIndex = 0;

				Assert.True(vm.StepTabSwitcher(+1));
				Assert.True(vm.IsTabSwitcherVisible);
				Assert.Equal(4, vm.TabSwitcherItems.Count);

				// Initially index 1 is selected; closing a non-selected entry (index 3) preserves selection on index 1's tab
				PostTabItem selectedBefore = vm.SelectedTabSwitcherItem!.Tab;
				TabSwitcherEntry nonSelected = vm.TabSwitcherItems[3];
				Assert.True(vm.CloseTabSwitcherEntry(nonSelected));
				Assert.True(vm.IsTabSwitcherVisible);
				Assert.Equal(3, vm.TabSwitcherItems.Count);
				Assert.Same(selectedBefore, vm.SelectedTabSwitcherItem!.Tab);

				// Closing the currently selected entry advances selection to the item that moved into slot 1
				PostTabItem expectedNext = vm.TabSwitcherItems[2].Tab;
				Assert.True(vm.CloseTabSwitcherEntry());
				Assert.True(vm.IsTabSwitcherVisible);
				Assert.Equal(2, vm.TabSwitcherItems.Count);
				Assert.Same(expectedNext, vm.SelectedTabSwitcherItem!.Tab);

				// Closing once more leaves only 1 tab, which automatically dismisses the switcher overlay
				Assert.True(vm.CloseTabSwitcherEntry());
				Assert.Single(vm.Tabs);
				Assert.False(vm.IsTabSwitcherVisible);
			} catch (Exception ex) {
				failure = ex;
			}
		});
		sta.SetApartmentState(ApartmentState.STA);
		sta.Start();
		sta.Join();
		if (failure != null) {
			throw new AggregateException(failure);
		}
	}
}
