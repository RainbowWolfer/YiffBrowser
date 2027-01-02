using DevExpress.Mvvm;
using Newtonsoft.Json;
using RW.Base.WPF.ViewModelServices;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;
using YiffBrowser.E621.Views.DockPanels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Tests;

public class RegressionFixesTests {

	[Theory]
	[InlineData((byte)'7', 320, 240)]
	[InlineData((byte)'9', 1920, 1080)]
	public void GifImage_TryReadHeaderDimensions_parses_header_without_decoding_frames(byte versionByte, int width, int height) {
		byte[] header = [
			(byte)'G', (byte)'I', (byte)'F', (byte)'8', versionByte, (byte)'a',
			(byte)(width & 0xFF), (byte)((width >> 8) & 0xFF),
			(byte)(height & 0xFF), (byte)((height >> 8) & 0xFF),
		];

		Assert.True(GifImage.TryReadHeaderDimensions(header, out int parsedWidth, out int parsedHeight));
		Assert.Equal(width, parsedWidth);
		Assert.Equal(height, parsedHeight);
	}

	[Fact]
	public void GifImage_TryReadHeaderDimensions_rejects_invalid_data() {
		byte[] invalid = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
		Assert.False(GifImage.TryReadHeaderDimensions(invalid, out int w, out int h));
		Assert.Equal(0, w);
		Assert.Equal(0, h);
	}

	[Theory]
	[InlineData("https://static1.e621.net/data/ab/cd/test.GIF", true)]
	[InlineData("https://static1.e621.net/data/ab/cd/test.gif?v=123", true)]
	[InlineData("https://static1.e621.net/data/ab/cd/test.png", false)]
	public void BitmapCacheItem_IsGif_is_case_insensitive_and_ignores_query(string url, bool expected) {
		BitmapCacheItem item = new(url);
		Assert.Equal(expected, item.IsGif);
	}

	[Fact]
	public void E621Post_CommentCount_raises_PropertyChanged() {
		E621Post post = new() { CommentCount = 2 };
		List<string?> raised = [];
		post.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

		post.CommentCount = 3;
		post.CommentCount = 3;

		Assert.Equal([nameof(E621Post.CommentCount)], raised);
	}

	[Fact]
	public void NameTemplateHandler_validates_and_generates_sanitized_filename() {
		Assert.True(NameTemplateHandler.ValidateTemplate("<id>_<authors>", out _));
		Assert.False(NameTemplateHandler.ValidateTemplate("<id>_<unknown>", out _));
		Assert.False(NameTemplateHandler.ValidateTemplate("   ", out _));

		TestTemplateItem item = new("e621.net", "42", "abcdef", ["art:ist/1"], "png");
		string name = NameTemplateHandler.GenerateFilename(item, "<id>_<authors>");
		Assert.EndsWith(".png", name);
		Assert.Contains("42", name);
		Assert.DoesNotContain("/", name);
		Assert.DoesNotContain(":", name);
	}

	[Fact]
	public void WindowBoundsHelper_clamps_offscreen_window_into_work_area() {
		Rect result = WindowBoundsHelper.ClampToVirtualScreen(-99999, -99999, 800, 600);
		Assert.True(result.Width > 0);
		Assert.True(result.Height > 0);
		Assert.True(result.Left >= SystemParameters.VirtualScreenLeft);
		Assert.True(result.Top >= SystemParameters.VirtualScreenTop);
	}

	[Fact]
	public void QuickSearchPresets_defaults_and_merge_avoid_duplicates_and_replace_exclusive_meta() {
		List<QuickSearchPresetState> defaults = QuickSearchPresetsService.CreateDefaults();
		Assert.NotEmpty(defaults);
		Assert.Contains(defaults, p => p.Tags == "order:rank");
		Assert.Contains(defaults, p => p.Tags == "type:webm");

		Assert.Equal("wolf type:webm ", QuickSearchPresetsService.MergeIntoSearchText("wolf", "type:webm"));
		Assert.Equal("wolf type:webm ", QuickSearchPresetsService.MergeIntoSearchText("wolf type:webm", "type:webm"));
		Assert.Equal("wolf order:score ", QuickSearchPresetsService.MergeIntoSearchText("wolf order:rank", "order:score"));
		Assert.Equal("wolf rating:s ", QuickSearchPresetsService.MergeIntoSearchText("wolf rating:e", "rating:s"));
	}

	[Fact]
	public void E621API_E926_uses_e621_api_host_and_enforces_safe_rating_tag() {
		Assert.Equal("e926.net", E621API.GetHost(ModuleType.E926));
		Assert.Equal("e621.net", E621API.GetApiHost(ModuleType.E926));
		Assert.Equal("e621.net", E621API.GetApiHost(ModuleType.E621));
		Assert.Equal("e6ai.net", E621API.GetApiHost(ModuleType.E6AI));
		Assert.Equal("floofgens.net", E621API.GetHost(ModuleType.Floofgens));
		Assert.Equal("floofgens.net", E621API.GetApiHost(ModuleType.Floofgens));
		Assert.Equal("blep.art", E621API.GetHost(ModuleType.BlepArt));
		Assert.Equal("blep.art", E621API.GetApiHost(ModuleType.BlepArt));

		Assert.Equal("Floofgens", ModuleType.Floofgens.GetDisplayName());
		Assert.Equal("Blep.art", ModuleType.BlepArt.GetDisplayName());

		Assert.Equal("rating:s", E621API.BuildSearchTags(ModuleType.E926, []));
		Assert.Equal("wallpaper rating:s", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper"]));
		Assert.Equal("wallpaper rating:safe", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper", "rating:safe"]));
		Assert.Equal("wallpaper rating:s", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper", "rating:s"]));
		Assert.Equal("wallpaper", E621API.BuildSearchTags(ModuleType.E621, ["wallpaper"]));
		Assert.Equal("fox", E621API.BuildSearchTags(ModuleType.Floofgens, ["fox"]));
		Assert.Equal("fox", E621API.BuildSearchTags(ModuleType.BlepArt, ["fox"]));
	}

	[Fact]
	public void WindowBase_ToggleFullScreen_PreservesResizeMode_AndDoesNotUnloadContent() {
		Exception? failure = null;
		Thread sta = new(() => {
			WindowBase? window = null;
			try {
				Border child = new();
				int unloadCount = 0;
				child.Unloaded += (_, _) => unloadCount++;

				window = WpfTestApplicationHost.CloakWindow(new WindowBase {
					WindowStartupLocation = WindowStartupLocation.Manual,
					Left = -10000,
					Top = -10000,
					Width = 640,
					Height = 480,
					ResizeMode = ResizeMode.CanResizeWithGrip,
					ShowActivated = false,
					ShowInTaskbar = false,
					Opacity = 0,
					Content = child,
				});

				List<bool> events = [];
				window.FullScreenChanged += (_, state) => {
					Assert.False(window.IsTransitioningFullScreen);
					events.Add(state);
				};

				window.Show();
				Assert.NotEqual(0, window.WindowHandle);
				Assert.False(window.IsFullScreen);

				window.ToggleFullScreen();
				Assert.True(window.IsFullScreen);
				Assert.Equal(ResizeMode.CanResizeWithGrip, window.ResizeMode);
				Assert.Equal(0, unloadCount);

				window.ToggleFullScreen();
				Assert.False(window.IsFullScreen);
				Assert.Equal(ResizeMode.CanResizeWithGrip, window.ResizeMode);
				Assert.Equal(0, unloadCount);
				Assert.Equal([true, false], events);
			} catch (Exception ex) {
				failure = ex;
			} finally {
				window?.Close();
			}
		});
		sta.SetApartmentState(ApartmentState.STA);
		sta.Start();
		sta.Join();

		if (failure != null) {
			throw new AggregateException(failure);
		}
	}

	[Fact]
	public void WindowBase_FullScreenFromNormal_PreservesPreFullScreenBoundsAndState() {
		RunOnSta(() => {
			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = 120,
				Top = 140,
				Width = 840,
				Height = 620,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0,
			});
			try {
				window.Show();
				window.ToggleFullScreen();

				Assert.True(window.IsFullScreen);
				Assert.Equal(WindowState.Normal, window.GetPersistedWindowState());
				Rect persisted = window.GetPersistedNormalBounds();
				Assert.Equal(120, persisted.Left, 1.0);
				Assert.Equal(140, persisted.Top, 1.0);
				Assert.Equal(840, persisted.Width, 1.0);
				Assert.Equal(620, persisted.Height, 1.0);

				window.ToggleFullScreen();
				Assert.False(window.IsFullScreen);
				Assert.Equal(WindowState.Normal, window.GetPersistedWindowState());
				Rect afterExit = window.GetPersistedNormalBounds();
				Assert.Equal(840, afterExit.Width, 1.0);
				Assert.Equal(620, afterExit.Height, 1.0);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void WindowBase_FullScreenFromMaximized_AndMinimized_PreservesMaximizedAndNormalBounds() {
		RunOnSta(() => {
			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = 150,
				Top = 160,
				Width = 860,
				Height = 640,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0,
			});
			try {
				window.Show();
				window.WindowState = WindowState.Maximized;
				Assert.Equal(WindowState.Maximized, window.GetPersistedWindowState());

				window.SetFullScreen(true);
				Assert.True(window.IsFullScreen);
				Assert.Equal(WindowState.Maximized, window.GetPersistedWindowState());
				Rect duringFs = window.GetPersistedNormalBounds();
				Assert.Equal(150, duringFs.Left, 1.0);
				Assert.Equal(160, duringFs.Top, 1.0);
				Assert.Equal(860, duringFs.Width, 1.0);
				Assert.Equal(640, duringFs.Height, 1.0);

				window.SetFullScreen(false);
				Assert.False(window.IsFullScreen);
				Assert.Equal(WindowState.Maximized, window.WindowState);

				window.WindowState = WindowState.Minimized;
				Assert.Equal(WindowState.Maximized, window.GetPersistedWindowState());
				Rect duringMin = window.GetPersistedNormalBounds();
				Assert.Equal(860, duringMin.Width, 1.0);
				Assert.Equal(640, duringMin.Height, 1.0);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void WindowBase_RestoredDirectlyIntoMaximizedAndFullScreen_ExitsBackToMaximized() {
		RunOnSta(() => {
			Rect seeded = new(180, 130, 880, 660);
			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = seeded.Left,
				Top = seeded.Top,
				Width = seeded.Width,
				Height = seeded.Height,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0,
			});
			try {
				window.SeedPersistedGeometry(seeded, WindowState.Maximized);
				window.Show();
				window.WindowState = WindowState.Maximized;
				window.SetFullScreen(true);

				Assert.True(window.IsFullScreen);
				Assert.Equal(WindowState.Maximized, window.GetPersistedWindowState());
				Rect persisted = window.GetPersistedNormalBounds();
				Assert.Equal(180, persisted.Left, 1.0);
				Assert.Equal(130, persisted.Top, 1.0);
				Assert.Equal(880, persisted.Width, 1.0);
				Assert.Equal(660, persisted.Height, 1.0);

				window.SetFullScreen(false);
				Assert.False(window.IsFullScreen);
				Assert.Equal(WindowState.Maximized, window.WindowState);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void WindowBoundsHelper_ClampToWorkAreas_PreservesNegativeMonitor_AndRescuesDeadZoneWindow() {
		List<Rect> workAreas = [
			new Rect(0, 0, 2048, 1112),
			new Rect(-1152, -470, 1152, 2008),
		];
		Rect virtualBounds = new(-1152, -470, 3200, 2048);

		Rect secondary = WindowBoundsHelper.ClampToWorkAreas(-950, -300, 900, 1200, workAreas, virtualBounds);
		Assert.Equal(-950, secondary.Left);
		Assert.Equal(-300, secondary.Top);
		Assert.Equal(900, secondary.Width);
		Assert.Equal(1200, secondary.Height);

		Rect deadZone = WindowBoundsHelper.ClampToWorkAreas(400, -300, 1200, 800, workAreas, virtualBounds);
		Rect deadZoneTitle = new(deadZone.Left, deadZone.Top, deadZone.Width, 40);
		Assert.Contains(workAreas, a => {
			Rect inter = Rect.Intersect(deadZoneTitle, a);
			return !inter.IsEmpty && inter.Width >= 80 && inter.Height >= 12;
		});
	}

	[Fact]
	public void ModuleWindowState_JsonRoundTrip_DefaultsIsFullScreenFalse_AndPersistsTrue() {
		const string legacyJson = """{"Module":"Floofgens","IsOpen":true,"WindowState":"Maximized","RestoreWidth":1200,"RestoreHeight":750}""";
		ModuleWindowState legacy = JsonConvert.DeserializeObject<ModuleWindowState>(legacyJson)!;
		Assert.False(legacy.IsFullScreen);
		Assert.False(legacy.IsImmersiveFullScreen);
		Assert.Equal("Maximized", legacy.WindowState);

		legacy.IsFullScreen = true;
		legacy.IsImmersiveFullScreen = true;
		string serialized = JsonConvert.SerializeObject(legacy);
		ModuleWindowState reloaded = JsonConvert.DeserializeObject<ModuleWindowState>(serialized)!;
		Assert.True(reloaded.IsFullScreen);
		Assert.True(reloaded.IsImmersiveFullScreen);
		Assert.Equal(1200, reloaded.RestoreWidth);
		Assert.Equal(750, reloaded.RestoreHeight);
	}

	[Fact]
	public void WindowBase_ImmersiveFullScreen_CrossSwitchesWithStandardFullScreen_AndRestoresBounds() {
		RunOnSta(() => {
			Border child = new();
			int unloadCount = 0;
			child.Unloaded += (_, _) => unloadCount++;

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = 140,
				Top = 150,
				Width = 860,
				Height = 640,
				ResizeMode = ResizeMode.CanResizeWithGrip,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0,
				Content = child,
			});
			try {
				List<bool> fsEvents = [];
				List<bool> immersiveEvents = [];
				window.FullScreenChanged += (_, v) => fsEvents.Add(v);
				window.ImmersiveFullScreenChanged += (_, v) => immersiveEvents.Add(v);

				window.Show();
				Assert.False(window.IsFullScreen);
				Assert.False(window.IsImmersiveFullScreen);

				// Normal -> F12 Immersive
				window.ToggleImmersiveFullScreen();
				Assert.True(window.IsFullScreen);
				Assert.True(window.IsImmersiveFullScreen);
				Assert.Equal(0, unloadCount);

				// F12 -> F11 Standard in-place (no fullscreen exit/re-enter!)
				window.ToggleFullScreen();
				Assert.True(window.IsFullScreen);
				Assert.False(window.IsImmersiveFullScreen);
				Assert.Equal([true], fsEvents);
				Assert.Equal([true, false], immersiveEvents);

				// F11 -> F12 Immersive in-place
				window.ToggleImmersiveFullScreen();
				Assert.True(window.IsFullScreen);
				Assert.True(window.IsImmersiveFullScreen);
				Assert.Equal([true], fsEvents);
				Assert.Equal([true, false, true], immersiveEvents);

				// Original pre-fullscreen normal bounds remain preserved across F11 <-> F12 switches
				Rect persisted = window.GetPersistedNormalBounds();
				Assert.Equal(140, persisted.Left, 1.0);
				Assert.Equal(150, persisted.Top, 1.0);
				Assert.Equal(860, persisted.Width, 1.0);
				Assert.Equal(640, persisted.Height, 1.0);

				// F12 -> F12 exits back to Normal window
				window.ToggleImmersiveFullScreen();
				Assert.False(window.IsFullScreen);
				Assert.False(window.IsImmersiveFullScreen);
				Assert.Equal([true, false], fsEvents);
				Assert.Equal([true, false, true, false], immersiveEvents);
				Assert.Equal(0, unloadCount);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void GridDefinitionExtension_ExpandedOverride_CollapsesAndTemporarilyRevealsWithoutMutatingModel() {
		RunOnSta(() => {
			YiffBrowser.BaseFramework.ViewModels.GridDefinitionModel model = new(true, 150, new GridLength(240, GridUnitType.Pixel));
			ColumnDefinition col = new();
			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetModel(col, model);

			Assert.Equal(240, col.Width.Value, 0.5);
			Assert.Equal(150, col.MinWidth, 0.5);

			// F12 default suppression: collapses column to 0px without mutating model.IsExpanded or model.LastSize
			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetExpandedOverride(col, false);
			Assert.Equal(0, col.Width.Value, 0.5);
			Assert.Equal(0, col.MinWidth, 0.5);
			Assert.True(model.IsExpanded);
			Assert.Equal(240, model.LastSize.Value, 0.5);

			// F12 temporary reveal on an originally-collapsed model
			YiffBrowser.BaseFramework.ViewModels.GridDefinitionModel rightModel = new(false, 150, new GridLength(310, GridUnitType.Pixel));
			ColumnDefinition rightCol = new();
			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetModel(rightCol, rightModel);
			Assert.Equal(0, rightCol.Width.Value, 0.5);

			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetExpandedOverride(rightCol, true);
			Assert.Equal(310, rightCol.Width.Value, 0.5);
			Assert.Equal(150, rightCol.MinWidth, 0.5);
			Assert.False(rightModel.IsExpanded);

			// Exiting F12 clears ExpandedOverride -> restores exact original states
			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetExpandedOverride(col, null);
			YiffBrowser.BaseFramework.Extensions.GridDefinitionExtension.SetExpandedOverride(rightCol, null);
			Assert.Equal(240, col.Width.Value, 0.5);
			Assert.Equal(0, rightCol.Width.Value, 0.5);
			Assert.True(model.IsExpanded);
			Assert.False(rightModel.IsExpanded);
		});
	}

	[Fact]
	public void ImmersiveTitleBarHotzones_MatchFullTopEdgeAndHysteresisBand() {
		// Mouse reveal triggers anywhere along the top screen edge (left, center, right) within 0..8px
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(16, 2), 1920, isTouch: false));
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(960, 0), 1920, isTouch: false));
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(1918, 8), 1920, isTouch: false));
		Assert.False(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(960, 14), 1920, isTouch: false));
		Assert.False(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(2200, 2), 1920, isTouch: false));

		// Touch reveal allows a wider 24px top edge target
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(640, 20), 1920, isTouch: true));
		Assert.False(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTopTriggerZone(new Point(640, 36), 1920, isTouch: true));

		// Keep-open hysteresis zone covers the 32px title bar plus 12px cushion (<= 44px)
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTitleBarKeepOpenZone(new Point(40, 28), 1920));
		Assert.True(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTitleBarKeepOpenZone(new Point(1895, 42), 1920));
		Assert.False(YiffBrowser.E621.Views.E621MainView.IsPointInImmersiveTitleBarKeepOpenZone(new Point(960, 56), 1920));
	}

	[Fact]
	public void ScrollViewerEx_ScrollToElement_IgnoresCollapsedOrUnparentedTabElement() {
		RunOnSta(() => {
			YiffBrowser.E621.Controls.ScrollViewerEx scrollViewer = new() {
				Visibility = Visibility.Collapsed,
			};
			Border detachedElement = new() { Width = 80, Height = 28 };

			Exception? ex = Record.Exception(() => scrollViewer.ScrollToElement(detachedElement, 10, Dock.Top));
			Assert.Null(ex);
		});
	}

	[Theory]
	[InlineData(false, nameof(DownloadMode.None), false)]
	[InlineData(true, nameof(DownloadMode.None), true)]
	[InlineData(false, nameof(DownloadMode.CustomDownload), true)]
	[InlineData(false, nameof(DownloadMode.DownloadSelected), true)]
	[InlineData(false, nameof(DownloadMode.DownloadCurrentPage), true)]
	[InlineData(true, nameof(DownloadMode.CustomDownload), true)]
	public void VideoDisplayer_ComputeOverlayOcclusion_MatchesExpected(bool hasWindowModal, string downloadModeName, bool expected) {
		DownloadMode downloadMode = Enum.Parse<DownloadMode>(downloadModeName);
		Assert.Equal(expected, VideoDisplayer.ComputeOverlayOcclusion(hasWindowModal, downloadMode));
	}

	[Fact]
	public void E621MainViewModel_HasWindowModalOverlay_TracksModalStates_AndCommitSwitchesTabFirst() {
		RunOnSta(() => {
			E621MainViewModel vm = new(null!, null!, null!, null!, null!, null!, null!, null!);
			((ISupportServices)vm).ServiceContainer.RegisterService(
				nameof(E621MainViewModel.SearchPopupService),
				new TypedUIObjectService());
			List<string?> raised = [];
			vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

			Assert.False(vm.HasWindowModalOverlay);

			vm.IsPanicBlurActive = true;
			Assert.True(vm.HasWindowModalOverlay);
			Assert.Contains(nameof(E621MainViewModel.HasWindowModalOverlay), raised);

			raised.Clear();
			vm.IsPanicBlurActive = false;
			Assert.False(vm.HasWindowModalOverlay);
			Assert.Contains(nameof(E621MainViewModel.HasWindowModalOverlay), raised);

			raised.Clear();
			vm.IsShortcutCheatSheetVisible = true;
			Assert.True(vm.HasWindowModalOverlay);
			Assert.Contains(nameof(E621MainViewModel.HasWindowModalOverlay), raised);

			raised.Clear();
			vm.IsShortcutCheatSheetVisible = false;
			Assert.False(vm.HasWindowModalOverlay);
			Assert.Contains(nameof(E621MainViewModel.HasWindowModalOverlay), raised);

			// Populate two lightweight tabs and verify StepTabSwitcher -> CommitTabSwitcher ordering
			PostTabItem tabA = (PostTabItem)RuntimeHelpers.GetUninitializedObject(typeof(PostTabItem));
			PostTabItem tabB = (PostTabItem)RuntimeHelpers.GetUninitializedObject(typeof(PostTabItem));
			vm.Tabs.Add(tabA);
			vm.Tabs.Add(tabB);
			vm.TabSelectedIndex = 0;

			raised.Clear();
			bool opened = vm.StepTabSwitcher(+1);
			Assert.True(opened);
			Assert.True(vm.IsTabSwitcherVisible);
			Assert.True(vm.HasWindowModalOverlay);
			Assert.Contains(nameof(E621MainViewModel.HasWindowModalOverlay), raised);

			// Cancel closes overlay without changing tab
			vm.CancelTabSwitcher();
			Assert.False(vm.IsTabSwitcherVisible);
			Assert.False(vm.HasWindowModalOverlay);
			Assert.Equal(0, vm.TabSelectedIndex);

			// Re-open and commit: TabSelectedIndex MUST change before IsTabSwitcherVisible flips to false
			Assert.True(vm.StepTabSwitcher(+1));
			List<string?> commitOrder = [];
			vm.PropertyChanged += (_, e) => commitOrder.Add(e.PropertyName);

			vm.CommitTabSwitcher();
			Assert.Equal(1, vm.TabSelectedIndex);
			Assert.False(vm.IsTabSwitcherVisible);
			Assert.False(vm.HasWindowModalOverlay);

			int tabChangedIdx = commitOrder.IndexOf(nameof(E621MainViewModel.TabSelectedIndex));
			int switcherClosedIdx = commitOrder.IndexOf(nameof(E621MainViewModel.IsTabSwitcherVisible));
			Assert.True(tabChangedIdx >= 0, "Expected TabSelectedIndex PropertyChanged");
			Assert.True(switcherClosedIdx >= 0, "Expected IsTabSwitcherVisible PropertyChanged");
			Assert.True(tabChangedIdx < switcherClosedIdx,
				$"Expected TabSelectedIndex ({tabChangedIdx}) before IsTabSwitcherVisible ({switcherClosedIdx})");
		});
	}

	[Fact]
	public void E621CommentViewModel_FormatRelativeTime_CoversAllBuckets() {
		DateTime nowUtc = new(2026, 12, 19, 15, 0, 0, DateTimeKind.Utc);

		Assert.Equal("just now", E621CommentViewModel.FormatRelativeTime(nowUtc.AddSeconds(-25), nowUtc));
		Assert.Equal("12m ago", E621CommentViewModel.FormatRelativeTime(nowUtc.AddMinutes(-12), nowUtc));
		Assert.Equal("5h ago", E621CommentViewModel.FormatRelativeTime(nowUtc.AddHours(-5), nowUtc));
		Assert.Equal("9d ago", E621CommentViewModel.FormatRelativeTime(nowUtc.AddDays(-9), nowUtc));

		DateTime sameYear = new(2026, 2, 14, 12, 0, 0, DateTimeKind.Utc);
		Assert.Equal("Feb 14", E621CommentViewModel.FormatRelativeTime(sameYear, nowUtc));

		DateTime priorYear = new(2024, 2, 14, 12, 0, 0, DateTimeKind.Utc);
		Assert.Equal("Feb 14, 2024", E621CommentViewModel.FormatRelativeTime(priorYear, nowUtc));
	}

	[Fact]
	public void E621CommentViewModel_MetadataBadges_AndFormatDTextQuote() {
		DateTime created = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
		E621Comment comment = new() {
			Id = 101,
			CreatorId = 42,
			CreatorName = "ArtistWolf",
			Body = "  Hello world  ",
			CreatedAt = created,
			UpdatedAt = created.AddMinutes(5),
			IsSticky = true,
		};

		E621CommentViewModel opVm = CreateTestCommentViewModel(comment, ModuleType.E926, postUploaderId: 42);
		Assert.True(opVm.IsPostUploader);
		Assert.True(opVm.IsEdited);
		Assert.True(opVm.IsSticky);
		Assert.Equal("ArtistWolf", opVm.CreatorDisplayName);
		Assert.False(opVm.HasRoleBadge);
		Assert.Null(opVm.RoleBadgeText);

		opVm.User = new E621User { Name = "ArtistWolf", LevelString = "Member" };
		Assert.False(opVm.HasRoleBadge);
		Assert.Null(opVm.RoleBadgeText);

		opVm.User = new E621User { Name = "ArtistWolf", LevelString = "Moderator" };
		Assert.True(opVm.HasRoleBadge);
		Assert.Equal("Moderator", opVm.RoleBadgeText);

		opVm.User = new E621User { Name = "ArtistWolf", LevelString = "Admin", IsBanned = true };
		Assert.True(opVm.HasRoleBadge);
		Assert.Equal("Banned", opVm.RoleBadgeText);

		E621CommentViewModel otherVm = CreateTestCommentViewModel(comment, ModuleType.E926, postUploaderId: 99);
		Assert.False(otherVm.IsPostUploader);

		E621CommentViewModel noUploaderVm = CreateTestCommentViewModel(comment, ModuleType.E926, postUploaderId: 0);
		Assert.False(noUploaderVm.IsPostUploader);

		string quote = E621CommentViewModel.FormatDTextQuote("Bad\"Name", 42, "  Quoted text  ");
		Assert.Equal("[quote]\"Bad'Name\":/users/42 said:\nQuoted text\n[/quote]\n\n", quote);
	}

	private static E621CommentViewModel CreateTestCommentViewModel(E621Comment comment, ModuleType moduleType, int postUploaderId) {
		E621CommentViewModel vm = (E621CommentViewModel)RuntimeHelpers.GetUninitializedObject(typeof(E621CommentViewModel));
		typeof(E621CommentViewModel).GetField("<Comment>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(vm, comment);
		typeof(E621CommentViewModel).GetField("<ModuleType>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(vm, moduleType);
		typeof(E621CommentViewModel).GetField("postUploaderId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(vm, postUploaderId);
		return vm;
	}

	[Theory]
	[InlineData(0, 1, 1)]
	[InlineData(1, 1, 2)]
	[InlineData(2, 1, 0)]
	[InlineData(0, -1, 2)]
	[InlineData(2, -1, 1)]
	[InlineData(1, -1, 0)]
	public void PostDetailDockView_WrapTabIndex_CyclesAcrossAllThreeTabs(int current, int delta, int expected) {
		Assert.Equal(expected, PostDetailDockView.WrapTabIndex(current, delta));
	}

	[Fact]
	public void VideoControls_AllowSimultaneousPlayback_DefaultsFalseAndRoundTripsState() {
		VideoControlsState defaults = new();
		Assert.False(defaults.AllowSimultaneousPlayback);

		VideoControlsParameters parameters = new();
		Assert.False(parameters.AllowSimultaneousPlayback);

		defaults.AllowSimultaneousPlayback = true;
		parameters.Apply(defaults);
		Assert.True(parameters.AllowSimultaneousPlayback);

		VideoControlsState written = new();
		parameters.WriteTo(written);
		Assert.True(written.AllowSimultaneousPlayback);

		string json = JsonConvert.SerializeObject(written);
		VideoControlsState deserialized = JsonConvert.DeserializeObject<VideoControlsState>(json)!;
		Assert.True(deserialized.AllowSimultaneousPlayback);

		VideoControlsState legacy = JsonConvert.DeserializeObject<VideoControlsState>("""{"Volume":75,"IsMuted":true}""")!;
		Assert.False(legacy.AllowSimultaneousPlayback);
		Assert.Equal(75, legacy.Volume);
		Assert.True(legacy.IsMuted);
	}

	[Fact]
	public void VideoControls_PlayerInstanceUpdateScope_TracksNestedScopesAndStillRaisesPropertyChanged() {
		VideoControlsParameters parameters = new();
		List<string?> raised = [];
		bool flagDuringVolumeEvent = false;
		parameters.PropertyChanged += (_, e) => {
			raised.Add(e.PropertyName);
			if (e.PropertyName == nameof(VideoControlsParameters.Volume)) {
				flagDuringVolumeEvent = parameters.IsUpdatingFromPlayerInstance;
			}
		};

		Assert.False(parameters.IsUpdatingFromPlayerInstance);
		using (IDisposable outer = parameters.BeginPlayerInstanceUpdate()) {
			Assert.True(parameters.IsUpdatingFromPlayerInstance);
			using (IDisposable inner = parameters.BeginPlayerInstanceUpdate()) {
				Assert.True(parameters.IsUpdatingFromPlayerInstance);
				parameters.Volume = 55;
			}
			Assert.True(parameters.IsUpdatingFromPlayerInstance);
			// Calling Dispose twice on the same scope must be idempotent.
			outer.Dispose();
			Assert.False(parameters.IsUpdatingFromPlayerInstance);
		}
		Assert.False(parameters.IsUpdatingFromPlayerInstance);
		Assert.True(flagDuringVolumeEvent);
		Assert.Contains(nameof(VideoControlsParameters.Volume), raised);
	}

	[Theory]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	public void VideoDisplayer_ShouldPauseOtherPlayer_RespectsSimultaneousPlaybackAndHostWindow(
		bool allowSimultaneousPlayback,
		bool isSameHostWindow,
		bool expectedPause
	) {
		Assert.Equal(expectedPause, VideoDisplayer.ShouldPauseOtherPlayer(allowSimultaneousPlayback, isSameHostWindow));
	}

	[Fact]
	public void BlockGroupItem_RulesText_AppendsTrailingNewlineAndPreservesRuleCount() {
		TagBlockGroupState state = new() {
			Name = "Account",
			IsAccount = true,
			Rules = [],
		};
		int accountNotifyCount = 0;
		BlockGroupItem item = new(state, uploadAccount => {
			if (uploadAccount) {
				accountNotifyCount++;
			}
		});

		Assert.Equal(string.Empty, item.RulesText);
		Assert.Equal(0, item.RuleCount);

		item.AddRule("scrafty");
		item.AddRule("8989to");
		Assert.Equal(2, item.RuleCount);
		Assert.Equal($"scrafty{Environment.NewLine}8989to{Environment.NewLine}", item.RulesText);
		Assert.Equal(2, accountNotifyCount);

		// Typing a new tag on the trailing line updates Rules without resetting RulesText mid-keystroke.
		string midKeystroke = $"scrafty{Environment.NewLine}8989to{Environment.NewLine}new_tag";
		item.RulesText = midKeystroke;
		Assert.Equal(3, item.RuleCount);
		Assert.Equal(midKeystroke, item.RulesText);

		// Normalizing on blur/switch appends a trailing empty line while keeping RuleCount unchanged.
		item.EnsureTrailingNewline();
		Assert.Equal(3, item.RuleCount);
		Assert.Equal($"{midKeystroke}{Environment.NewLine}", item.RulesText);
	}

	[Fact]
	public void TagListsService_ApplyServerSync_PreservesUnpushedLocalRulesForSameAccount() {
		ModuleTagListsState state = new() {
			Module = nameof(ModuleType.E621),
			SyncedUser = "wolf",
			AccountPendingUpload = true,
			FollowPendingUpload = true,
		};
		E621User serverUser = new() {
			Name = "wolf",
			BlacklistedTags = "server_tag",
			FavoriteTags = "server_fav",
		};
		bool replacedAccount = false;
		bool replacedFollow = false;

		TagListsService.ApplyServerSync(
			state,
			serverUser,
			_ => replacedAccount = true,
			_ => replacedFollow = true
		);

		Assert.False(replacedAccount);
		Assert.False(replacedFollow);
		Assert.True(state.AccountPendingUpload);
		Assert.True(state.FollowPendingUpload);
		Assert.Equal("wolf", state.SyncedUser);

		// Switching accounts clears pending flags and accepts the new account's server state.
		E621User otherUser = new() {
			Name = "other_user",
			BlacklistedTags = "other_tag",
			FavoriteTags = "other_fav",
		};
		TagListsService.ApplyServerSync(
			state,
			otherUser,
			_ => replacedAccount = true,
			_ => replacedFollow = true
		);

		Assert.True(replacedAccount);
		Assert.True(replacedFollow);
		Assert.False(state.AccountPendingUpload);
		Assert.False(state.FollowPendingUpload);
		Assert.Equal("other_user", state.SyncedUser);

		// When there are no pending local edits for the same account, server copy replaces local.
		replacedAccount = false;
		replacedFollow = false;
		TagListsService.ApplyServerSync(
			state,
			otherUser,
			_ => replacedAccount = true,
			_ => replacedFollow = true
		);

		Assert.True(replacedAccount);
		Assert.True(replacedFollow);
	}

	[Fact]
	public void TagsManagement_BlockModeRadioButtons_NeverLoseHighlightAcrossDetachedInstances() {
		RunOnSta(() => {
			static (YiffBrowser.BaseFramework.Controls.ButtonGroup Group, RadioButton ListBtn, RadioButton TextBtn, TagsManagementPanelViewModel Vm) CreatePair() {
				TagsManagementPanelViewModel vm = new();
				RadioButton listBtn = new() { Content = "List", DataContext = vm };
				RadioButton textBtn = new() { Content = "Text", DataContext = vm };
				listBtn.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(TagsManagementPanelViewModel.IsBlockListMode)) {
					Mode = System.Windows.Data.BindingMode.TwoWay,
				});
				textBtn.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(TagsManagementPanelViewModel.IsBlockTextMode)) {
					Mode = System.Windows.Data.BindingMode.TwoWay,
				});
				YiffBrowser.BaseFramework.Controls.ButtonGroup group = new() { DataContext = vm };
				group.Items.Add(listBtn);
				group.Items.Add(textBtn);
				listBtn.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)!.UpdateTarget();
				textBtn.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)!.UpdateTarget();
				return (group, listBtn, textBtn, vm);
			}

			(YiffBrowser.BaseFramework.Controls.ButtonGroup _, RadioButton listA, RadioButton textA, TagsManagementPanelViewModel vmA) = CreatePair();
			(YiffBrowser.BaseFramework.Controls.ButtonGroup _, RadioButton listB, RadioButton textB, TagsManagementPanelViewModel vmB) = CreatePair();

			Assert.True((listA.IsChecked == true) ^ (textA.IsChecked == true));
			Assert.True((listB.IsChecked == true) ^ (textB.IsChecked == true));
			Assert.True(listA.IsChecked);
			Assert.True(listB.IsChecked);

			// Toggling instance A to Text must not uncheck instance B's List button.
			textA.IsChecked = true;
			Assert.True(textA.IsChecked);
			Assert.False(listA.IsChecked);
			Assert.True(listB.IsChecked);
			Assert.False(textB.IsChecked);

			// Toggling instance B to Text must leave instance A in Text.
			vmB.IsBlockTextMode = true;
			Assert.True(textA.IsChecked);
			Assert.False(listA.IsChecked);
			Assert.True(textB.IsChecked);
			Assert.False(listB.IsChecked);

			// Spurious IsBlockListMode = false must never flip IsBlockTextMode to true.
			vmA.IsBlockTextMode = false;
			Assert.True(listA.IsChecked);
			vmA.IsBlockListMode = false;
			Assert.True(listA.IsChecked);
			Assert.False(textA.IsChecked);
		});
	}

	[Fact]
	public void PostHeaderInfoFormatter_FormatsFileSummaryExtensionMd5AndTimestamps() {
		E621Post post = new() {
			ID = 2976753,
			UploaderId = 363322,
			ApproverId = "38571",
			CreatedAt = new DateTime(2021, 10, 16, 8, 26, 25, DateTimeKind.Local),
			UpdatedAt = new DateTime(2026, 12, 19, 21, 12, 47, DateTimeKind.Local),
			File = new YiffBrowser.E621.Models.E621.File {
				Width = 640,
				Height = 640,
				Ext = ".webm",
				Size = 216_474,
				Md5 = "0123456789abcdef0123456789fedcba",
			},
		};

		Assert.Equal("WEBM", PostHeaderInfoFormatter.FormatExtensionBadge(post));
		Assert.Equal("640 × 640 · 211.4 KB", PostHeaderInfoFormatter.FormatFileSummary(post));
		Assert.Contains("1:1", PostHeaderInfoFormatter.FormatFileToolTip(post));
		Assert.Contains("216,474 bytes", PostHeaderInfoFormatter.FormatFileToolTip(post));

		E621Post largeVideo = new() {
			File = new YiffBrowser.E621.Models.E621.File {
				Width = 1920,
				Height = 1080,
				Ext = "mp4",
				Size = 13_107_200,
			},
		};
		Assert.Equal("1920 × 1080 · 12.5 MB", PostHeaderInfoFormatter.FormatFileSummary(largeVideo));
		Assert.Contains("16:9", PostHeaderInfoFormatter.FormatFileToolTip(largeVideo));

		E621Post emptyFile = new() { File = new YiffBrowser.E621.Models.E621.File() };
		Assert.Equal("Unknown", PostHeaderInfoFormatter.FormatFileSummary(emptyFile));
		Assert.Equal(string.Empty, PostHeaderInfoFormatter.FormatExtensionBadge(new E621Post()));

		Assert.Equal("01234567…fedcba", PostHeaderInfoFormatter.TruncateMd5(post.File.Md5));
		Assert.Equal("short_hash", PostHeaderInfoFormatter.TruncateMd5("short_hash"));
		Assert.Equal(string.Empty, PostHeaderInfoFormatter.TruncateMd5("   "));

		Assert.Equal("2021-10-16 08:26", PostHeaderInfoFormatter.FormatTimestamp(post.CreatedAt));
		Assert.Equal("Unknown", PostHeaderInfoFormatter.FormatTimestamp(null));
		Assert.False(PostHeaderInfoFormatter.ShouldShowUpdatedAt(post.CreatedAt, null));
		Assert.False(PostHeaderInfoFormatter.ShouldShowUpdatedAt(post.CreatedAt, post.CreatedAt.Value.AddSeconds(30)));
		Assert.True(PostHeaderInfoFormatter.ShouldShowUpdatedAt(post.CreatedAt, post.UpdatedAt));

		Assert.Equal("#363322", PostHeaderInfoFormatter.FormatUploaderDisplay(post));
		Assert.Equal("user:!363322", PostHeaderInfoFormatter.BuildUploaderSearchTag(post));
		post.UploaderName = "freeedon";
		Assert.Equal("freeedon", PostHeaderInfoFormatter.FormatUploaderDisplay(post));
		Assert.Equal("user:freeedon", PostHeaderInfoFormatter.BuildUploaderSearchTag(post));

		Assert.Null(PostHeaderInfoFormatter.BuildApproverSearchTag(null));
		Assert.Null(PostHeaderInfoFormatter.BuildApproverSearchTag("  "));
		Assert.Equal("approver:!38571", PostHeaderInfoFormatter.BuildApproverSearchTag("38571"));
	}

	[Fact]
	public void CustomButton_ClippingBorder_DoesNotClipDynamicallyGrowingCenteredContent() {
		// 1. Structural check: every <wpf:ClippingBorder> in CustomButton.xaml must wrap a stretched <Grid>
		//    rather than a centered child, otherwise ClippingBorder locks Child.Clip to the initial child size.
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string customButtonXamlPath = System.IO.Path.Combine(
			dir!.FullName,
			"Source",
			"YiffBrowser.BaseFramework",
			"Resources",
			"CustomButton.xaml"
		);
		System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(customButtonXamlPath);
		List<System.Xml.Linq.XElement> clippingBorders = doc
			.Descendants()
			.Where(e => e.Name.LocalName == "ClippingBorder")
			.ToList();
		foreach (System.Xml.Linq.XElement cb in clippingBorders) {
			System.Xml.Linq.XElement child = Assert.Single(cb.Elements(), e => !e.Name.LocalName.Contains('.'));
			Assert.Equal("Grid", child.Name.LocalName);
			Assert.Null(child.Attribute("HorizontalAlignment"));
			Assert.Null(child.Attribute("VerticalAlignment"));
		}

		// 2. Runtime layout check: outer stretched Grid keeps ClippingBorder.Child.Clip at full 30x30 inner bounds
		//    when inner centered content grows from 16x16 (icon) to 20x20 (loading spinner).
		RunOnSta(() => {
			Border iconPlaceholder = new() { Width = 16, Height = 16, Visibility = Visibility.Visible };
			Border spinnerPlaceholder = new() { Width = 20, Height = 20, Visibility = Visibility.Collapsed };
			Grid innerCenteredGrid = new() {
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
			};
			innerCenteredGrid.Children.Add(iconPlaceholder);
			innerCenteredGrid.Children.Add(spinnerPlaceholder);

			Grid outerStretchedGrid = new();
			outerStretchedGrid.Children.Add(innerCenteredGrid);

			RW.Common.WPF.Controls.ClippingBorder clippingBorder = new() {
				Width = 32,
				Height = 32,
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(4),
				Child = outerStretchedGrid,
			};

			clippingBorder.Measure(new Size(32, 32));
			clippingBorder.Arrange(new Rect(0, 0, 32, 32));
			clippingBorder.UpdateLayout();

			iconPlaceholder.Visibility = Visibility.Collapsed;
			spinnerPlaceholder.Visibility = Visibility.Visible;
			clippingBorder.UpdateLayout();

			System.Windows.Media.RectangleGeometry clipRect = Assert.IsType<System.Windows.Media.RectangleGeometry>(clippingBorder.Child.Clip);
			Assert.Equal(30, clipRect.Rect.Width);
			Assert.Equal(30, clipRect.Rect.Height);
		});
	}

	[Fact]
	public void CommentControl_AvatarClippingBorder_WrapsStretchedGrid_AndUsesCircleProgressBar() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string themePath = System.IO.Path.Combine(
			dir!.FullName,
			"Source",
			"Modules",
			"YiffBrowser.E621",
			"Resources",
			"Styles",
			"Comments.xaml"
		);

		System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(themePath);
		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
		System.Xml.Linq.XElement commentStyle = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "Style" && (string?)e.Attribute(xNs + "Key") == "CommentControl"
		);

		List<System.Xml.Linq.XElement> clippingBorders = commentStyle
			.Descendants()
			.Where(e => e.Name.LocalName == "ClippingBorder")
			.ToList();
		Assert.Equal(2, clippingBorders.Count);
		foreach (System.Xml.Linq.XElement cb in clippingBorders) {
			System.Xml.Linq.XElement child = Assert.Single(cb.Elements(), e => !e.Name.LocalName.Contains('.'));
			Assert.Equal("Grid", child.Name.LocalName);
			Assert.Null(child.Attribute("HorizontalAlignment"));
			Assert.Null(child.Attribute("VerticalAlignment"));
		}

		List<System.Xml.Linq.XElement> circleSpinners = commentStyle
			.Descendants()
			.Where(e => e.Name.LocalName == "CircleProgressBar")
			.ToList();
		Assert.True(circleSpinners.Count >= 2);
		foreach (System.Xml.Linq.XElement spinner in circleSpinners) {
			string? isIndeterminate = (string?)spinner.Attribute("IsIndeterminate");
			Assert.NotNull(isIndeterminate);
			Assert.DoesNotContain("True", isIndeterminate);
		}

		Assert.DoesNotContain(commentStyle.Descendants(), e => e.Name.LocalName == "ProgressBar");

		RunOnSta(() => {
			Image avatarImage = new() { Visibility = Visibility.Collapsed };
			Grid outerGrid = new();
			outerGrid.Children.Add(avatarImage);

			RW.Common.WPF.Controls.ClippingBorder border = new() {
				Width = 32,
				Height = 32,
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(5),
				Child = outerGrid,
			};

			border.Measure(new Size(32, 32));
			border.Arrange(new Rect(0, 0, 32, 32));
			border.UpdateLayout();

			avatarImage.Visibility = Visibility.Visible;
			border.UpdateLayout();

			System.Windows.Media.RectangleGeometry clipRect = Assert.IsType<System.Windows.Media.RectangleGeometry>(border.Child.Clip);
			Assert.Equal(30, clipRect.Rect.Width);
			Assert.Equal(30, clipRect.Rect.Height);
		});
	}

	[Fact]
	public void E621CommentViewModel_UserCardProperties_AndCommands() {
		DateTime nowUtc = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
		Assert.Equal(string.Empty, E621CommentViewModel.FormatJoinedSummary(null, nowUtc));
		Assert.Contains("2y ago", E621CommentViewModel.FormatJoinedSummary(nowUtc.AddDays(-800), nowUtc));
		Assert.Contains("today", E621CommentViewModel.FormatJoinedSummary(nowUtc.AddHours(-2), nowUtc));
		Assert.Equal("user:ArtistWolf", PostHeaderInfoFormatter.BuildUserSearchTag("ArtistWolf", 42));
		Assert.Equal("user:!42", PostHeaderInfoFormatter.BuildUserSearchTag("  ", 42));
		Assert.Equal("fav:ArtistWolf", PostHeaderInfoFormatter.BuildUserFavoritesSearchTag("ArtistWolf", 42));
		Assert.Equal("fav:!42", PostHeaderInfoFormatter.BuildUserFavoritesSearchTag(null, 42));
		Assert.Null(PostHeaderInfoFormatter.BuildUserSearchTag(null, 0));

		List<string[]> searches = [];
		List<int> openedPosts = [];
		List<string> toasts = [];
		E621Comment comment = new() {
			Id = 500,
			CreatorId = 42,
			CreatorName = "ArtistWolf",
			Body = "Nice art",
			CreatedAt = nowUtc.AddHours(-3),
			UpdatedAt = nowUtc.AddHours(-3),
		};

		using E621CommentViewModel vm = new(
			comment,
			ModuleType.E926,
			postUploaderId: 99,
			onToast: toasts.Add,
			onSearchTags: tags => searches.Add([.. tags]),
			onOpenPostById: openedPosts.Add,
			subscribeUserService: false
		);

		Assert.Equal("user:ArtistWolf", vm.UserUploadsSearchTag);
		Assert.Equal("fav:ArtistWolf", vm.UserFavoritesSearchTag);
		Assert.Equal("https://e926.net/users/42", vm.UserProfileUrl);
		Assert.Equal("—", vm.UploadCountText);
		Assert.Equal("—", vm.FavoriteCountText);
		Assert.Equal("—", vm.CommentCountText);
		Assert.False(vm.HasAvatarPost);
		Assert.False(vm.OpenAvatarPostCommand.CanExecute(null));

		vm.ApplyUserDetail(new E621User {
			Id = 42,
			Name = "ArtistWolf",
			LevelString = "Contributor",
			AvatarId = 777123,
			CreatedAt = nowUtc.AddDays(-400),
			PostUploadCount = 1234,
			FavoriteCount = 567,
			CommentCount = 89,
			PostUpdateCount = 2450,
			PositiveFeedbackCount = 3,
			NeutralFeedbackCount = 1,
		}, isDetailed: true);

		Assert.True(vm.HasUserDetailLoaded);
		Assert.True(vm.IsElevatedRole);
		Assert.Equal("Contributor", vm.DisplayLevelText);
		Assert.Equal("1,234", vm.UploadCountText);
		Assert.Equal("567", vm.FavoriteCountText);
		Assert.Equal("89", vm.CommentCountText);
		Assert.Equal("2,450", vm.PostUpdateCountText);
		Assert.True(vm.HasUserFeedback);
		Assert.Equal("+3 / 1 / -0", vm.UserFeedbackText);
		Assert.True(vm.HasAvatarPost);
		Assert.Equal("#777123", vm.AvatarPostIdLabel);

		Assert.True(vm.SearchUserUploadsCommand.CanExecute(null));
		vm.SearchUserUploadsCommand.Execute(null);
		Assert.True(vm.SearchUserFavoritesCommand.CanExecute(null));
		vm.SearchUserFavoritesCommand.Execute(null);
		Assert.True(vm.OpenAvatarPostCommand.CanExecute(null));
		vm.OpenAvatarPostCommand.Execute(null);

		Assert.Equal(2, searches.Count);
		Assert.Equal(["user:ArtistWolf"], searches[0]);
		Assert.Equal(["fav:ArtistWolf"], searches[1]);
		Assert.Equal([777123], openedPosts);
	}

	[Fact]
	public void PostDetailDockView_LoadMoreComments_IsInsideListFooter_NotPinnedInBottomRow() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string xamlPath = System.IO.Path.Combine(
			dir!.FullName,
			"Source",
			"Modules",
			"YiffBrowser.E621",
			"Views",
			"PostDetailDockView.xaml"
		);

		System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(xamlPath);
		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

		Assert.DoesNotContain(
			doc.Descendants(),
			e => (string?)e.Attribute(xNs + "Name") == "LoadMoreCommentsButton"
		);

		System.Xml.Linq.XElement commentsListBox = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "ListBox" && (string?)e.Attribute(xNs + "Name") == "CommentsListBox"
		);
		Assert.Equal("{Binding CommentListItems}", (string?)commentsListBox.Attribute("ItemsSource"));

		List<System.Xml.Linq.XElement> dataTemplates = commentsListBox
			.Descendants()
			.Where(e => e.Name.LocalName == "DataTemplate")
			.ToList();
		Assert.Contains(dataTemplates, t => (string?)t.Attribute("DataType") == "{x:Type vm:E621CommentViewModel}");
		System.Xml.Linq.XElement footerTemplate = Assert.Single(
			dataTemplates,
			t => (string?)t.Attribute("DataType") == "{x:Type local:CommentLoadMoreFooterItem}"
		);

		System.Xml.Linq.XElement spinner = Assert.Single(
			footerTemplate.Descendants(),
			e => e.Name.LocalName == "CircleProgressBar"
		);
		string? isIndeterminate = (string?)spinner.Attribute("IsIndeterminate");
		Assert.NotNull(isIndeterminate);
		Assert.DoesNotContain("True", isIndeterminate);
	}

	[Fact]
	public void PostDetailDockView_DescriptionBorder_HasNoLeftAccentFocusLine() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string xamlPath = System.IO.Path.Combine(
			dir!.FullName,
			"Source",
			"Modules",
			"YiffBrowser.E621",
			"Views",
			"PostDetailDockView.xaml"
		);

		System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(xamlPath);
		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

		System.Xml.Linq.XElement descriptionBorder = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "Border" && (string?)e.Attribute(xNs + "Name") == "DescriptionBorder"
		);
		Assert.Null(descriptionBorder.Attribute("BorderThickness"));
		Assert.DoesNotContain(
			descriptionBorder.Descendants(),
			e => e.Name.LocalName == "DataTrigger" && ((string?)e.Attribute("Binding") ?? string.Empty).Contains("IsKeyboardFocusedItem")
		);

		System.Xml.Linq.XElement paletteControl = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "ItemsControl" && (string?)e.Attribute(xNs + "Name") == "PaletteSwatchesControl"
		);
		Assert.Contains(
			paletteControl.Descendants(),
			e => e.Name.LocalName == "DataTrigger" && ((string?)e.Attribute("Binding") ?? string.Empty).Contains("IsKeyboardFocusedItem")
		);

		System.Xml.Linq.XElement sourceList = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "ListBox" && (string?)e.Attribute(xNs + "Name") == "SourceUrlsListBox"
		);
		Assert.Contains(
			sourceList.Descendants(),
			e => e.Name.LocalName == "DataTrigger" && ((string?)e.Attribute("Binding") ?? string.Empty).Contains("IsKeyboardFocusedItem")
		);
	}

	[Fact]
	public void TabControlEx_OrphanedContainerIsSelectedAndMove_ReconcilesToSingleSelectedTab() {
		RunOnSta(() => {
			ObservableCollection<string> items = ["Tab 0", "Tab 1", "Tab 2", "Tab 3", "Tab 4"];
			TabControlEx tabControl = new() {
				ItemsSource = items,
				SelectedIndex = 0,
			};
			Window window = WpfTestApplicationHost.CloakWindow(new Window {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = -10000,
				Top = -10000,
				Width = 600,
				Height = 200,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0,
				Content = tabControl,
			});
			try {
				window.Show();
				window.UpdateLayout();

				TabItemEx container1 = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(1));
				TabItemEx container2 = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(2));

				container1.SetCurrentValue(Selector.IsSelectedProperty, true);
				container2.SetCurrentValue(Selector.IsSelectedProperty, true);
				items.Move(3, 1);
				tabControl.SelectedIndex = 4;

				window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
				window.Dispatcher.Invoke(() => { }, DispatcherPriority.Input);
				window.UpdateLayout();

				List<TabItemEx> selectedContainers = [];
				for (int i = 0; i < items.Count; i++) {
					TabItemEx container = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(i));
					if (container.IsSelected) {
						selectedContainers.Add(container);
					}
				}

				TabItemEx activeContainer = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(4));
				Assert.Single(selectedContainers);
				Assert.Same(activeContainer, selectedContainers[0]);

				TabItemEx multiTarget = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(1));
				tabControl.HandleMultiSelect(multiTarget, MultiSelectMode.Ctrl, willChangeSelection: false);

				window.Dispatcher.Invoke(() => { }, DispatcherPriority.Input);

				List<TabItemEx> isSelectedList = [];
				List<TabItemEx> isSelected2List = [];
				for (int i = 0; i < items.Count; i++) {
					TabItemEx container = Assert.IsType<TabItemEx>(tabControl.ItemContainerGenerator.ContainerFromIndex(i));
					if (container.IsSelected) {
						isSelectedList.Add(container);
					}
					if (container.IsSelected2) {
						isSelected2List.Add(container);
					}
				}

				Assert.Single(isSelectedList);
				Assert.Same(activeContainer, isSelectedList[0]);
				Assert.Equal(2, isSelected2List.Count);
				Assert.Contains(activeContainer, isSelected2List);
				Assert.Contains(multiTarget, isSelected2List);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void PostTabControlView_MainTabControl_SetsTouchFriendlyMinimumDragDistance() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string xamlPath = System.IO.Path.Combine(
			dir!.FullName,
			"Source",
			"Modules",
			"YiffBrowser.E621",
			"Views",
			"Main",
			"PostTabControlView.xaml"
		);

		System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(xamlPath);
		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
		System.Xml.Linq.XNamespace ddNs = "urn:gong-wpf-dragdrop";

		System.Xml.Linq.XElement mainTabControl = Assert.Single(
			doc.Descendants(),
			e => e.Name.LocalName == "TabControlEx" && (string?)e.Attribute(xNs + "Name") == "MainTabControl"
		);
		Assert.Equal("10", (string?)mainTabControl.Attribute(ddNs + "DragDrop.MinimumHorizontalDragDistance"));
		Assert.Equal("10", (string?)mainTabControl.Attribute(ddNs + "DragDrop.MinimumVerticalDragDistance"));
	}

	[Fact]
	public void ProgressBar_IndeterminateSlider_PreservesNonZeroWidthUnderWindowBaseLayoutRounding() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);

		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
		string[] xamlFiles = [
			System.IO.Path.Combine(dir!.FullName, "Source", "YiffBrowser.BaseFramework", "Resources", "FrameworkTheme.xaml"),
			System.IO.Path.Combine(dir!.FullName, "Source", "YiffBrowser.BaseFramework", "Resources", "NativeControls.xaml"),
		];

		int checkedTemplates = 0;
		foreach (string xamlFile in xamlFiles) {
			System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Load(xamlFile);
			foreach (System.Xml.Linq.XElement template in doc.Descendants().Where(e => e.Name.LocalName == "ControlTemplate")) {
				string? targetType = (string?)template.Attribute("TargetType");
				if (targetType == null || !targetType.Contains("ProgressBar", StringComparison.Ordinal)) {
					continue;
				}

				List<System.Xml.Linq.XElement> viewboxes = template
					.Descendants()
					.Where(e => e.Name.LocalName == "Viewbox" && (string?)e.Attribute(xNs + "Name") == "Animation")
					.ToList();
				foreach (System.Xml.Linq.XElement viewbox in viewboxes) {
					checkedTemplates++;
					Assert.Equal("False", (string?)viewbox.Attribute("UseLayoutRounding"));

					System.Xml.Linq.XElement slider = Assert.Single(
						viewbox.Descendants(),
						e => e.Name.LocalName == "Rectangle" && (string?)e.Attribute(xNs + "Name") == "AnimationSlider"
					);
					double sliderWidth = double.Parse((string)slider.Attribute("Width")!, System.Globalization.CultureInfo.InvariantCulture);
					Assert.True(sliderWidth >= 10.0, $"AnimationSlider Width in {System.IO.Path.GetFileName(xamlFile)} must be >= 10, got {sliderWidth}");
				}
			}
		}

		Assert.Equal(3, checkedTemplates);

		WpfTestApplicationHost.Run(() => {
			Style? flatStyle = Application.Current?.TryFindResource("ProgressBarFlat") as Style;
			Assert.NotNull(flatStyle);

			ProgressBar baseBar = new() {
				Height = 6,
				IsIndeterminate = true,
			};
			ProgressBar flatBar = new() {
				Height = 10,
				Style = flatStyle,
				IsIndeterminate = true,
			};

			StackPanel panel = new() { Width = 300 };
			panel.Children.Add(baseBar);
			panel.Children.Add(flatBar);

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = -10000,
				Top = -10000,
				Width = 400,
				Height = 160,
				UseLayoutRounding = true,
				SnapsToDevicePixels = true,
				ShowActivated = false,
				ShowInTaskbar = false,
				Opacity = 0.01,
				Content = panel,
			});

			try {
				window.Show();
				window.UpdateLayout();

				foreach (ProgressBar bar in new[] { baseBar, flatBar }) {
					Viewbox animation = Assert.IsType<Viewbox>(bar.Template.FindName("Animation", bar));
					Assert.False(animation.UseLayoutRounding);
					Assert.Equal(Visibility.Visible, animation.Visibility);

					System.Windows.Shapes.Rectangle slider = Assert.IsType<System.Windows.Shapes.Rectangle>(bar.Template.FindName("AnimationSlider", bar));
					Assert.Equal(25.0, slider.ActualWidth);
					Assert.Equal(10.0, slider.ActualHeight);
				}
			} finally {
				baseBar.IsIndeterminate = false;
				flatBar.IsIndeterminate = false;
				window.Close();
			}
		});
	}

	[Fact]
	public void WindowBase_RestoresFocusAndDeliversKeys_AfterChildHwndHiddenWithWin32Focus() {
		// Verify pure focus-recovery policy without stealing OS foreground focus from user apps/games.
		const nint fakeOwner = 0x1001;
		const nint fakeHiddenChild = 0x2002;
		const nint fakeExternalApp = 0x9009;

		// Hidden WS_CHILD holding Win32 focus while owner is active -> reclaim Win32 focus and restore WPF focus.
		WindowBase.FocusRecoveryDecision hiddenChildDecision = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeHiddenChild,
			activeHwnd: fakeOwner,
			foregroundHwnd: fakeOwner,
			isActive: true,
			focusIsOwnedOrChild: true,
			focusWindowVisible: false,
			activeIsOwnedOrChild: false,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: false,
			hasLiveWpfFocus: false,
			reclaimFromOwnedWindow: false);
		Assert.True(hiddenChildDecision.HasStrandedOwnedOrChildFocus);
		Assert.True(hiddenChildDecision.ShouldReclaimWin32Focus);
		Assert.True(hiddenChildDecision.ShouldRestoreWpfFocus);

		// Another app/game in foreground -> never steal foreground focus.
		WindowBase.FocusRecoveryDecision backgroundDecision = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: 0,
			activeHwnd: 0,
			foregroundHwnd: fakeExternalApp,
			isActive: false,
			focusIsOwnedOrChild: false,
			focusWindowVisible: false,
			activeIsOwnedOrChild: false,
			activeWindowVisible: false,
			foregroundIsOwnedOrChild: false,
			hasLiveWpfFocus: false,
			reclaimFromOwnedWindow: true);
		Assert.False(backgroundDecision.ShouldActivateOwner);
		Assert.False(backgroundDecision.ShouldReclaimWin32Focus);
		Assert.False(backgroundDecision.ShouldRestoreWpfFocus);

		// Verify real Win32 WS_CHILD hierarchy detection and safe no-activate cleanup.
		WpfTestApplicationHost.Run(() => {
			Grid root = new();
			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 300,
				Height = 200,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Content = root,
			});

			Window child = WpfTestApplicationHost.CloakWindow(new Window {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = -10000,
				Top = -10000,
				Width = 100,
				Height = 100,
				WindowStyle = WindowStyle.None,
				ResizeMode = ResizeMode.NoResize,
				ShowInTaskbar = false,
				ShowActivated = false,
			});

			try {
				window.Show();
				PumpFocusDispatcher();

				nint ownerHwnd = window.WindowHandle != 0 ? window.WindowHandle : new WindowInteropHelper(window).Handle;
				nint childHwnd = new WindowInteropHelper(child).EnsureHandle();
				SetWindowLongPtrTest(childHwnd, -16, (nint)(0x00020000L | 0x04000000L | 0x02000000L | 0x10000000L | 0x40000000L));
				child.Owner = window;
				SetParentTest(childHwnd, ownerHwnd);
				child.Show();
				PumpFocusDispatcher();

				Assert.True(WindowBase.IsOwnedByOrChildOf(ownerHwnd, childHwnd));

				child.Hide();
				WindowBase.RestoreWindowKeyboardFocus(window);
				PumpFocusDispatcher();

				Assert.False(child.IsVisible);
				Assert.NotEqual(childHwnd, GetFocusTest());
			} finally {
				child.Close();
				window.Close();
			}
		});
	}

	[Fact]
	public void WindowBase_SelfHealsNullWpfFocus_OnFirstKeyDownAfterClearFocus() {
		const nint fakeOwner = 0x1001;
		const nint fakeSibling = 0x3003;

		// Active WindowBase with null WPF focus (e.g. after Keyboard.ClearFocus or Detail collapse) -> self-heals.
		WindowBase.FocusRecoveryDecision clearedWpfFocus = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeOwner,
			activeHwnd: fakeOwner,
			foregroundHwnd: fakeOwner,
			isActive: true,
			focusIsOwnedOrChild: false,
			focusWindowVisible: true,
			activeIsOwnedOrChild: false,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: false,
			hasLiveWpfFocus: false,
			reclaimFromOwnedWindow: false);
		Assert.True(clearedWpfFocus.WindowIsActiveOnThread);
		Assert.False(clearedWpfFocus.ShouldReclaimWin32Focus);
		Assert.True(clearedWpfFocus.ShouldRestoreWpfFocus);

		// Already has live WPF focus and valid Win32 focus -> no redundant focus churn.
		WindowBase.FocusRecoveryDecision healthyFocus = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeOwner,
			activeHwnd: fakeOwner,
			foregroundHwnd: fakeOwner,
			isActive: true,
			focusIsOwnedOrChild: false,
			focusWindowVisible: true,
			activeIsOwnedOrChild: false,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: false,
			hasLiveWpfFocus: true,
			reclaimFromOwnedWindow: false);
		Assert.False(healthyFocus.ShouldReclaimWin32Focus);
		Assert.False(healthyFocus.ShouldRestoreWpfFocus);

		// Unrelated sibling window active on same thread -> never steal focus from sibling.
		WindowBase.FocusRecoveryDecision siblingActive = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeSibling,
			activeHwnd: fakeSibling,
			foregroundHwnd: fakeSibling,
			isActive: false,
			focusIsOwnedOrChild: false,
			focusWindowVisible: true,
			activeIsOwnedOrChild: false,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: false,
			hasLiveWpfFocus: false,
			reclaimFromOwnedWindow: true);
		Assert.False(siblingActive.WindowIsActiveOnThread);
		Assert.False(siblingActive.ShouldActivateOwner);
		Assert.False(siblingActive.ShouldReclaimWin32Focus);
		Assert.False(siblingActive.ShouldRestoreWpfFocus);
	}

	[Fact]
	public void ShortcutInputGuard_IgnoresCollapsedZeroWidthAndClosedPopupTextBoxes() {
		WpfTestApplicationHost.Run(() => {
			Grid root = new();
			ColumnDefinition zeroCol = new() { Width = new GridLength(200) };
			ColumnDefinition mainCol = new() { Width = new GridLength(1, GridUnitType.Star) };
			root.ColumnDefinitions.Add(zeroCol);
			root.ColumnDefinitions.Add(mainCol);

			TextBox sideTextBox = new() { Height = 28 };
			Border sideHost = new() { Child = sideTextBox };
			Grid.SetColumn(sideHost, 0);
			root.Children.Add(sideHost);

			Grid tabHost = new();
			TextBox tabTextBox = new() { Width = 120, Height = 28 };
			tabHost.Children.Add(tabTextBox);
			Grid.SetColumn(tabHost, 1);
			root.Children.Add(tabHost);

			TextBox popupTextBox = new() { Width = 120, Height = 28 };
			Popup popup = WpfTestApplicationHost.CloakPopup(new Popup {
				AllowsTransparency = true,
				StaysOpen = false,
				PlacementTarget = root,
				Child = new Border { Width = 140, Height = 40, Opacity = 0, Child = popupTextBox },
			});
			root.Children.Add(popup);

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 400,
				Height = 200,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
				Content = root,
			});

			try {
				window.Show();
				window.UpdateLayout();
				PumpFocusDispatcher();

				// (a) Visible TextBox suppresses W shortcut.
				Assert.True(ShortcutInputGuard.ShouldSuppressForTextInput(tabTextBox, Key.W, ModifierKeys.None));

				// (b) TextBox inside Visibility.Collapsed tab panel does NOT suppress W.
				tabHost.Visibility = Visibility.Collapsed;
				window.UpdateLayout();
				Assert.False(ShortcutInputGuard.ShouldSuppressForTextInput(tabTextBox, Key.W, ModifierKeys.None));

				// (c) TextBox inside 0-width ColumnDefinition (GridDefinitionExtension collapsed panel) does NOT suppress W.
				Assert.True(ShortcutInputGuard.ShouldSuppressForTextInput(sideTextBox, Key.W, ModifierKeys.None));
				zeroCol.Width = new GridLength(0, GridUnitType.Pixel);
				window.UpdateLayout();
				Assert.False(ShortcutInputGuard.ShouldSuppressForTextInput(sideTextBox, Key.W, ModifierKeys.None));

				// (d) TextBox inside open Popup suppresses W; immediately after IsOpen = false it does NOT.
				popup.IsOpen = true;
				PumpFocusDispatcher();
				Assert.True(ShortcutInputGuard.ShouldSuppressForTextInput(popupTextBox, Key.W, ModifierKeys.None));
				popup.IsOpen = false;
				Assert.False(ShortcutInputGuard.ShouldSuppressForTextInput(popupTextBox, Key.W, ModifierKeys.None));
			} finally {
				popup.IsOpen = false;
				window.Close();
			}
		});
	}

	[Fact]
	public void PostDetailViewModel_SyncsPreloadedCurrentPost_OnDeferredParentAttachment() {
		RunOnSta(() => {
			PostsViewModel postsVm = (PostsViewModel)RuntimeHelpers.GetUninitializedObject(typeof(PostsViewModel));
			E621Post preloadedPost = new() {
				ID = 5257793,
				Rating = E621Rating.Safe,
				File = new Models.E621.File {
					Ext = "png",
					Width = 1920,
					Height = 1080,
					URL = "https://static1.e926.net/data/aa/bb/5257793.png",
				},
			};

			// Simulate middle-clicking a post card to open a background single-post tab:
			// CurrentPost is populated while PostDetailView is still unmounted in the background tab.
			postsVm.CurrentPost = preloadedPost;
			Assert.Same(preloadedPost, postsVm.CurrentPost);

			PostDetailViewModel detailVm = new(null!, null!);
			Assert.Null(detailVm.Post);
			Assert.Equal(PostDisplayType.Unknown, detailVm.DisplayType);

			// Simulate selecting the background tab for the first time so ViewModelExtensions.ParentViewModel binds.
			((ISupportParentViewModel)detailVm).ParentViewModel = postsVm;

			Assert.Same(postsVm, detailVm.ParentViewModel);
			Assert.Same(preloadedPost, detailVm.Post);
			Assert.Equal(PostDisplayType.Image, detailVm.DisplayType);

			// Detaching clears Post cleanly.
			((ISupportParentViewModel)detailVm).ParentViewModel = null;
			Assert.Null(detailVm.ParentViewModel);
			Assert.Null(detailVm.Post);
			Assert.Equal(PostDisplayType.Unknown, detailVm.DisplayType);
		});
	}

	[Fact]
	public void WindowBase_IsOwnedByOrChildOf_RecognizesOwnedPopupAndReclaimsFocusForKeyDelivery() {
		// Verify owned-popup reclaim policy (Flyleaf Surface/Overlay) without stealing OS foreground focus.
		const nint fakeOwner = 0x1001;
		const nint fakeOwnedSurface = 0x2002;
		WindowBase.FocusRecoveryDecision ownedPopupReclaim = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeOwnedSurface,
			activeHwnd: fakeOwnedSurface,
			foregroundHwnd: fakeOwnedSurface,
			isActive: false,
			focusIsOwnedOrChild: true,
			focusWindowVisible: true,
			activeIsOwnedOrChild: true,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: true,
			hasLiveWpfFocus: true,
			reclaimFromOwnedWindow: true);
		Assert.True(ownedPopupReclaim.HasStrandedOwnedOrChildFocus);
		Assert.True(ownedPopupReclaim.ShouldActivateOwner);
		Assert.True(ownedPopupReclaim.ShouldReclaimWin32Focus);
		Assert.True(ownedPopupReclaim.ShouldRestoreWpfFocus);

		// Without reclaimFromOwnedWindow, a visible owned popup keeps focus naturally.
		WindowBase.FocusRecoveryDecision ownedPopupKeep = WindowBase.EvaluateFocusRecovery(
			hwnd: fakeOwner,
			win32Focus: fakeOwnedSurface,
			activeHwnd: fakeOwnedSurface,
			foregroundHwnd: fakeOwnedSurface,
			isActive: false,
			focusIsOwnedOrChild: true,
			focusWindowVisible: true,
			activeIsOwnedOrChild: true,
			activeWindowVisible: true,
			foregroundIsOwnedOrChild: true,
			hasLiveWpfFocus: true,
			reclaimFromOwnedWindow: false);
		Assert.False(ownedPopupKeep.HasStrandedOwnedOrChildFocus);
		Assert.False(ownedPopupKeep.ShouldActivateOwner);
		Assert.False(ownedPopupKeep.ShouldReclaimWin32Focus);

		WpfTestApplicationHost.Run(() => {
			Border focusTarget = new() { Width = 200, Height = 120, Focusable = true };
			WindowBase ownerWindow = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 320,
				Height = 200,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
				Content = focusTarget,
			});
			Window ownedSurfacePopup = WpfTestApplicationHost.CloakWindow(new Window {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 160,
				Height = 100,
				Left = -10000,
				Top = -10000,
				WindowStyle = WindowStyle.None,
				ResizeMode = ResizeMode.NoResize,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
			});
			WindowBase siblingWindow = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 200,
				Height = 140,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
			});

			try {
				ownerWindow.Show();
				siblingWindow.Show();
				ownedSurfacePopup.Owner = ownerWindow;
				ownedSurfacePopup.Show();
				ownerWindow.UpdateLayout();
				PumpFocusDispatcher();

				nint ownerHwnd = ownerWindow.WindowHandle != 0 ? ownerWindow.WindowHandle : new WindowInteropHelper(ownerWindow).Handle;
				nint ownedHwnd = new WindowInteropHelper(ownedSurfacePopup).Handle;
				nint siblingHwnd = siblingWindow.WindowHandle != 0 ? siblingWindow.WindowHandle : new WindowInteropHelper(siblingWindow).Handle;

				Assert.NotEqual(0, ownerHwnd);
				Assert.NotEqual(0, ownedHwnd);
				Assert.NotEqual(0, siblingHwnd);
				Assert.True(WindowBase.IsOwnedByOrChildOf(ownerHwnd, ownedHwnd));
				Assert.False(WindowBase.IsOwnedByOrChildOf(ownerHwnd, siblingHwnd));
				Assert.False(WindowBase.IsOwnedByOrChildOf(ownerHwnd, ownerHwnd));

				WindowBase.RestoreWindowKeyboardFocus(ownerWindow, reclaimFromOwnedWindow: true);
				ownedSurfacePopup.Hide();
				WindowBase.RestoreWindowKeyboardFocus(ownerWindow, reclaimFromOwnedWindow: true);
				PumpFocusDispatcher();

				Assert.False(ownedSurfacePopup.IsVisible);
				Assert.NotEqual(ownedHwnd, GetFocusTest());
				Assert.NotEqual(siblingHwnd, GetFocusTest());
			} finally {
				ownedSurfacePopup.Close();
				siblingWindow.Close();
				ownerWindow.Close();
			}
		});
	}

	[Fact]
	public void PostCardListBox_DeferredContainerGeneration_RestoresCursorAndWasdNavigationAfterDetailCollapse() {
		WpfTestApplicationHost.Run(() => {
			ControlTemplate itemTemplate = new(typeof(PostCardListBoxItem)) {
				VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)),
			};
			Style itemStyle = new(typeof(PostCardListBoxItem));
			itemStyle.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate));
			itemStyle.Setters.Add(new Setter(UIElement.FocusableProperty, true));

			PostCardListBox listBox = new() {
				Width = 360,
				Height = 240,
				ItemContainerStyle = itemStyle,
			};
			ItemsPanelTemplate horizontalPanel = new(new FrameworkElementFactory(typeof(WrapPanel)));
			listBox.ItemsPanel = horizontalPanel;
			listBox.Items.Add(new Border { Width = 100, Height = 100 });
			listBox.Items.Add(new Border { Width = 100, Height = 100 });
			listBox.Items.Add(new Border { Width = 100, Height = 100 });

			Border gridHost = new() {
				Visibility = Visibility.Collapsed,
				Child = listBox,
			};
			Border detailCenterHost = new() {
				Width = 360,
				Height = 240,
				Focusable = true,
			};
			Border detailHost = new() {
				Visibility = Visibility.Visible,
				Child = detailCenterHost,
			};
			Grid root = new();
			root.Children.Add(gridHost);
			root.Children.Add(detailHost);

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 380,
				Height = 260,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
				Content = root,
			});

			try {
				window.Show();
				window.UpdateLayout();
				PumpFocusDispatcher();

				// Set cursor while gridHost is still Collapsed (containers not generated yet), then collapse detailHost and reveal gridHost (Esc in F12).
				listBox.SetKeyboardCursorIndex(1, bringIntoView: false, focusContainer: true);
				detailHost.Visibility = Visibility.Collapsed;
				gridHost.Visibility = Visibility.Visible;
				window.UpdateLayout();
				PumpFocusDispatcher();

				Assert.Equal(1, listBox.KeyboardCursorIndex);
				PostCardListBoxItem? secondContainer = listBox.ItemContainerGenerator.ContainerFromIndex(1) as PostCardListBoxItem;
				Assert.NotNull(secondContainer);
				Assert.True(secondContainer.IsKeyboardCursor);

				// Immediate WASD / directional navigation moves cursor cleanly without any mouse click.
				bool moved = listBox.MoveKeyboardCursor(NavDirection.Left);
				Assert.True(moved);
				Assert.Equal(0, listBox.KeyboardCursorIndex);
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void ImmersiveTitleBarPopup_CustomPlacement_AnchorsTopLeftRegardlessOfMenuHandedness() {
		CustomPopupPlacement[] placements = E621MainView.PlaceImmersiveTitleBarPopup(
			new Size(2880, 68),
			new Size(2880, 1920),
			new Point(0, 0));
		CustomPopupPlacement single = Assert.Single(placements);
		Assert.Equal(new Point(0, 0), single.Point);
		Assert.Equal(PopupPrimaryAxis.None, single.PrimaryAxis);
	}

	[Fact]
	public void TagsListView_FocusKeyboardCursor_DisablesImeAndTextSearch_WhilePreservingSearchBarIme() {
		WpfTestApplicationHost.Run(() => {
			TagsListView tagsView = new() {
				Width = 240,
				Height = 360,
				Tags = new Tags {
					Artist = ["falconfeather"],
					Character = ["professor_softpaw"],
					Species = ["canid", "fox"],
				},
			};

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 280,
				Height = 400,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
				Content = tagsView,
			});

			try {
				window.Show();
				window.UpdateLayout();
				PumpFocusDispatcher();

				Assert.False(InputMethod.GetIsInputMethodEnabled(tagsView.TagsListBox));
				Assert.False(tagsView.TagsListBox.IsTextSearchEnabled);
				Assert.True(InputMethod.GetIsInputMethodEnabled(tagsView.TagsSearchBar));

				tagsView.FocusKeyboardCursor(resetIfNone: true);
				window.UpdateLayout();
				PumpFocusDispatcher();

				Assert.False(InputMethod.GetIsInputMethodEnabled(tagsView.TagsListBox));
				Assert.True(tagsView.HandleKeyboardNavigation(id => id == ShortcutActions.NavDown, Key.S));
				Assert.True(tagsView.HandleKeyboardNavigation(id => id == ShortcutActions.NavDown, Key.S));
				Assert.True(tagsView.HandleKeyboardNavigation(id => id == ShortcutActions.NavLeft, Key.A));
				Assert.True(tagsView.HandleKeyboardNavigation(id => id == ShortcutActions.NavRight, Key.D));
			} finally {
				window.Close();
			}
		});
	}

	[Fact]
	public void PostDetailDockView_ActivateFromMouseClick_ReclaimsHostFocusWhenNonFocusableControlClicked() {
		WpfTestApplicationHost.Run(() => {
			Border centerMediaHost = new() {
				Width = 300,
				Height = 300,
				Focusable = true,
			};
			InputMethod.SetIsInputMethodEnabled(centerMediaHost, false);

			Button nonFocusableDockButton = new() {
				Width = 80,
				Height = 28,
				Focusable = false,
				Content = "Load More",
			};
			PostDetailDockView dockView = new() {
				Width = 280,
				Height = 300,
			};
			StackPanel rightStack = new();
			rightStack.Children.Add(nonFocusableDockButton);
			rightStack.Children.Add(dockView);
			Border rightRegionHost = new() {
				Width = 280,
				Height = 340,
				Child = rightStack,
			};
			InputMethod.SetIsInputMethodEnabled(rightRegionHost, false);

			StackPanel root = new() { Orientation = Orientation.Horizontal };
			root.Children.Add(centerMediaHost);
			root.Children.Add(rightRegionHost);

			WindowBase window = WpfTestApplicationHost.CloakWindow(new WindowBase {
				WindowStartupLocation = WindowStartupLocation.Manual,
				Width = 620,
				Height = 380,
				Left = -10000,
				Top = -10000,
				ShowInTaskbar = false,
				ShowActivated = false,
				Opacity = 0.01,
				Content = root,
			});

			try {
				window.Show();
				window.UpdateLayout();
				PumpFocusDispatcher();

				centerMediaHost.Focus();
				Assert.Same(centerMediaHost, FocusManager.GetFocusedElement(window));

				// Simulate clicking a non-focusable button/scrollbar inside RightRegionHost while CenterMediaHost held focus:
				// ActivateFromMouseClick must NOT leave focus stranded on CenterMediaHost.
				dockView.ActivateFromMouseClick(rightRegionHost, nonFocusableDockButton);
				PumpFocusDispatcher();

				Assert.Same(rightRegionHost, FocusManager.GetFocusedElement(window));
				Assert.True(rightRegionHost.Focusable);
				Assert.False(InputMethod.GetIsInputMethodEnabled(rightRegionHost));
			} finally {
				window.Close();
			}
		});
	}

	private static void PumpFocusDispatcher() {
		DispatcherFrame frame = new();
		Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
		Dispatcher.PushFrame(frame);
	}

	[DllImport("user32.dll", EntryPoint = "GetFocus")]
	private static extern nint GetFocusTest();

	[DllImport("user32.dll", EntryPoint = "SetParent")]
	private static extern nint SetParentTest(nint hWndChild, nint hWndNewParent);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
	private static extern nint SetWindowLongPtrTest(nint hWnd, int nIndex, nint dwNewLong);

	private static void RunOnSta(Action action) {
		Exception? failure = null;
		Thread sta = new(() => {
			try {
				action();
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

	private sealed record TestTemplateItem(string Site, string Id, string Md5, IEnumerable<string> Authors, string Extension) : INameTemplateItem;
}
