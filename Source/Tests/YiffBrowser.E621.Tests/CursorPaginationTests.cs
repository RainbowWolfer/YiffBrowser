using RW.Base.WPF.Events;
using RW.Base.WPF.Interfaces;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public sealed class CursorPaginationTests {
#pragma warning disable CS0067
	private sealed class StubSettingsService : IAppSettingsService {
		public event PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}

	private sealed class StubProfileService : IAppProfileService {
		public event PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() { }
		public void FlushSave() { }
	}

	private sealed class StubDownloadService : IDownloadService {
		public ObservableCollection<DownloadItem> DownloadItems { get; } = [];
		public LoadingStatus OverallStatus { get; } = new();
		public event EventHandler<int>? DownloadsQueued;
		public void StartDownloads(IEnumerable<IDownloadable> items, string destinationFolder) { }
		public void ClearCompleted() { }
		public void ClearFailed() { }
		public void RemoveItem(DownloadItem item) { }
		public void CancelActive() { }
		public void PauseActive() { }
		public void ResumePaused() { }
		public void RetryFailed() { }
		public void RecreateHttpClient() { }
		public void ApplyConcurrencyLimit() { }
		public void FlushPersistence() { }
	}

	private sealed class StubDownloadIndexService : IDownloadIndexService {
		public event EventHandler? IndexChanged;
		public string? CurrentRootFolder => null;
		public void EnsureRoot(string? downloadRootFolder) { }
		public bool IsDownloaded(string site, string itemId) => false;
		public bool IsDownloaded(string site, string itemId, out string? absolutePath) {
			absolutePath = null;
			return false;
		}
		public void Upsert(string downloadRootFolder, string site, string itemId, string? md5, string absoluteFilePath) { }
		public void Dispose() { }
	}
#pragma warning restore CS0067

	[Fact]
	public void ClassifyCursorPagination_RecognizesDefaultDescending_ExplicitAscending_AndUnsupportedOrders() {
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination(null));
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination([]));
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination(["wolf", "rating:s"]));
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination(["wolf", "order:new"]));
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination(["wolf", "order:id_desc"]));
		Assert.Equal(CursorPaginationDirection.IdDescending, E621API.ClassifyCursorPagination(["-order:score", "wolf"]));

		Assert.Equal(CursorPaginationDirection.IdAscending, E621API.ClassifyCursorPagination(["wolf", "order:id"]));
		Assert.Equal(CursorPaginationDirection.IdAscending, E621API.ClassifyCursorPagination(["wolf", "order:id_asc"]));
		Assert.Equal(CursorPaginationDirection.IdAscending, E621API.ClassifyCursorPagination(["order:score wolf order:id_asc"]));

		Assert.Equal(CursorPaginationDirection.Unsupported, E621API.ClassifyCursorPagination(["wolf", "order:score"]));
		Assert.Equal(CursorPaginationDirection.Unsupported, E621API.ClassifyCursorPagination(["wolf", "order:favcount"]));
		Assert.Equal(CursorPaginationDirection.Unsupported, E621API.ClassifyCursorPagination(["wolf", "order:rank"]));
		Assert.Equal(CursorPaginationDirection.Unsupported, E621API.ClassifyCursorPagination(["wolf", "order:random"]));
	}

	[Fact]
	public void FormatPageQueryValue_AndBuildNextPageCursor_ProduceSafeCursors_AndNeverExceed750WithoutCursor() {
		Assert.Equal("1", E621API.FormatPageQueryValue(0, null));
		Assert.Equal("750", E621API.FormatPageQueryValue(750, null));
		Assert.Equal("750", E621API.FormatPageQueryValue(751, null));
		Assert.Equal("750", E621API.FormatPageQueryValue(999, "b0"));
		Assert.Equal("750", E621API.FormatPageQueryValue(999, "invalid&tags=foo"));
		Assert.Equal("b1948201", E621API.FormatPageQueryValue(751, " B1948201 "));
		Assert.Equal("a42000", E621API.FormatPageQueryValue(751, "a42000"));

		E621Post[] batch = [
			new() { ID = 0 },
			new() { ID = 1948500 },
			new() { ID = 1948201 },
			new() { ID = 1948999 },
		];

		Assert.Equal("b1948201", E621API.BuildNextPageCursor(CursorPaginationDirection.IdDescending, batch));
		Assert.Equal("a1948999", E621API.BuildPreviousPageCursor(CursorPaginationDirection.IdDescending, batch));
		Assert.Equal("a1948999", E621API.BuildNextPageCursor(CursorPaginationDirection.IdAscending, batch));
		Assert.Equal("b1948201", E621API.BuildPreviousPageCursor(CursorPaginationDirection.IdAscending, batch));
		Assert.Null(E621API.BuildNextPageCursor(CursorPaginationDirection.Unsupported, batch));
		Assert.Null(E621API.BuildPreviousPageCursor(CursorPaginationDirection.Unsupported, batch));
		Assert.Null(E621API.BuildNextPageCursor(CursorPaginationDirection.IdDescending, [new E621Post { ID = 0 }]));

		Assert.Equal(750, E621API.ToMaxPage(300_000, 75));
		Assert.Equal(4_000, E621API.ToUncappedMaxPage(300_000, 75));
	}

	[Fact]
	public void PostsViewModel_CursorPagination_AdvancesAndPersistsBeyondPage750_WhileCappingScoreOrder() {
		WpfTestApplicationHost.Run(() => {
			StubSettingsService settings = new();
			StubProfileService profile = new();
			StubDownloadService downloads = new();
			StubDownloadIndexService downloadIndex = new();
			EventAggregator aggregator = new();
			ViewConfigService viewConfig = new(settings, profile, aggregator);
			((IAppInitialize)viewConfig).AppInitialize(null!);

			E621MainViewModel mainVm = new(null!, null!, null!, null!, viewConfig, downloads, profile, null!);
			ViewParameter viewParameter = new() {
				ModuleType = ModuleType.E926,
				ModuleNavigationActions = new ModuleNavigationActions(_ => { }),
			};

			// 1. Default ID order tab seeded with cursor for page 751 navigates and persists beyond 750
			PostsViewModel? idVm = null;
			PostTabItem idOrderTab = PostTabItem.CreateHeadlessForTesting(
				mainVm,
				viewParameter,
				["wolf", "rating:s"],
				initialPage: 750,
				cursorResolver: page => idVm?.TryGetPageCursor(page));
			idVm = new PostsViewModel(viewConfig, aggregator, settings, downloads, downloadIndex);
			idVm.Initialize(idOrderTab, autoRefresh: false, headless: true);
			idVm.MaxPage = 750;
			idVm.UncappedMaxPage = 1200;
			idVm.IsMaxPageKnown = true;

			Assert.False(idVm.CanGoRight);
			idVm.SeedPageCursor(751, "b1948201");
			Assert.True(idVm.CanGoRight);
			Assert.Equal(751, idVm.MaxNavigablePage);
			Assert.Equal(751, idVm.PaginationMaxPage);
			Assert.Equal(751d, idVm.JumpMaxPageDouble);

			idVm.CurrentPage = 751;
			Assert.Equal(751, idVm.CurrentPage);
			Assert.Equal("b1948201", idVm.TryGetPageCursor(751));

			TabSessionState captured = idVm.CaptureSessionState(idOrderTab, new DependencyObject());
			Assert.Equal(751, captured.CurrentPage);
			Assert.Equal("b1948201", captured.PageCursor);

			// Closed-tab record also preserves PageCursor when closed at page > 750
			idOrderTab = PostTabItem.CreateHeadlessForTesting(
				mainVm,
				viewParameter,
				["wolf", "rating:s"],
				initialPage: 751,
				initialPageCursor: "b1948201",
				cursorResolver: page => idVm.TryGetPageCursor(page));
			ClosedTabRecord closedRecord = new(idOrderTab);
			ClosedTabRecord restoredClosedRecord = ClosedTabRecord.FromState(closedRecord.ToState());
			Assert.Equal(751, restoredClosedRecord.Page);
			Assert.Equal("b1948201", restoredClosedRecord.PageCursor);

			// 2. Unseeded page > 750 safely clamps back to 750 instead of issuing an invalid numbered request
			PostTabItem unseededDeepTab = PostTabItem.CreateHeadlessForTesting(
				mainVm,
				viewParameter,
				["wolf", "rating:s"],
				initialPage: 755,
				initialPageCursor: null);
			PostsViewModel unseededVm = new(viewConfig, aggregator, settings, downloads, downloadIndex);
			unseededVm.Initialize(unseededDeepTab, autoRefresh: false, headless: true);
			Assert.Equal(750, unseededVm.CurrentPage);

			// 3. Seeded session restore at page 752 with live TwoWay HandyControl PaginationEx bound BEFORE Initialize
			// must NOT coerce CurrentPage back to 1 when MaxPage is still 0 (not yet loaded).
			PostTabItem restoredDeepTab = PostTabItem.CreateHeadlessForTesting(
				mainVm,
				viewParameter,
				[],
				initialPage: 752,
				initialPageCursor: "b1940111");
			PostsViewModel restoredVm = new(viewConfig, aggregator, settings, downloads, downloadIndex);
			YiffBrowser.BaseFramework.Controls.PaginationEx livePagination = new() {
				DataContext = restoredVm,
			};
			livePagination.SetBinding(
				YiffBrowser.BaseFramework.Controls.PaginationEx.MaxPageCountProperty,
				new System.Windows.Data.Binding(nameof(PostsViewModel.PaginationMaxPage)));
			livePagination.SetBinding(
				YiffBrowser.BaseFramework.Controls.PaginationEx.PageIndexProperty,
				new System.Windows.Data.Binding(nameof(PostsViewModel.CurrentPage)) {
					Mode = System.Windows.Data.BindingMode.TwoWay,
					UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged,
				});

			restoredVm.Initialize(restoredDeepTab, autoRefresh: false, headless: true);
			Assert.Equal(752, restoredVm.CurrentPage);
			Assert.Equal(752, livePagination.PageIndex);
			Assert.Equal("b1940111", restoredVm.TryGetPageCursor(752));

			// 4. Non-ID order (order:score) strictly refuses cursor pagination beyond 750
			PostTabItem scoreTab = PostTabItem.CreateHeadlessForTesting(
				mainVm,
				viewParameter,
				["wolf", "order:score"],
				initialPage: 750);
			PostsViewModel scoreVm = new(viewConfig, aggregator, settings, downloads, downloadIndex);
			scoreVm.Initialize(scoreTab, autoRefresh: false, headless: true);
			scoreVm.MaxPage = 750;
			scoreVm.UncappedMaxPage = 1200;
			scoreVm.IsMaxPageKnown = true;
			scoreVm.SeedPageCursor(751, "b1948201");

			Assert.False(scoreVm.SupportsCursorPagination);
			Assert.False(scoreVm.CanGoRight);
			scoreVm.CurrentPage = 751;
			Assert.Equal(750, scoreVm.CurrentPage);

			idVm.Dispose();
			unseededVm.Dispose();
			restoredVm.Dispose();
			scoreVm.Dispose();
			idOrderTab.Dispose();
			unseededDeepTab.Dispose();
			restoredDeepTab.Dispose();
			scoreTab.Dispose();
			mainVm.Dispose();
		});
	}

	[Fact]
	public void PostsViewModel_InfiniteScroll_ContinuesPastPage750WithCursor_AndStopsForScoreOrderOrFinalPartialBatch() {
		WpfTestApplicationHost.Run(() => {
			StubSettingsService settings = new();
			settings.Model.PostsPaginationMode = ListPaginationMode.InfiniteScroll;
			StubProfileService profile = new();
			StubDownloadService downloads = new();
			StubDownloadIndexService downloadIndex = new();
			EventAggregator aggregator = new();
			ViewConfigService viewConfig = new(settings, profile, aggregator);
			((IAppInitialize)viewConfig).AppInitialize(null!);

			E621MainViewModel mainVm = new(null!, null!, null!, null!, viewConfig, downloads, profile, null!);
			ViewParameter viewParameter = new() {
				ModuleType = ModuleType.E926,
				ModuleNavigationActions = new ModuleNavigationActions(_ => { }),
			};

			// Ascending ID order at loadedEndPage = 750 with full batch and next cursor a42000 continues appending to 751+
			PostTabItem ascTab = PostTabItem.CreateHeadlessForTesting(mainVm, viewParameter, ["wolf", "order:id_asc"], initialPage: 750);
			ascTab.Posts.Add(new E621Post { ID = 42000 });
			PostsViewModel ascVm = new(viewConfig, aggregator, settings, downloads, downloadIndex);
			ascVm.Initialize(ascTab, autoRefresh: false, headless: true);
			ascVm.MaxPage = 750;
			ascVm.UncappedMaxPage = 1200;
			ascVm.IsMaxPageKnown = true;
			ascVm.SeedInfiniteScrollCursorForTesting(loadedStart: 750, loadedEnd: 750, wasFull: true, nextCursor: "a42000");

			Assert.Equal(CursorPaginationDirection.IdAscending, ascVm.ActiveCursorDirection);
			Assert.True(ascVm.HasMorePagesToAppend);

			// Non-full batch at page 752 ends infinite scroll immediately
			ascVm.SeedInfiniteScrollCursorForTesting(loadedStart: 750, loadedEnd: 752, wasFull: false, nextCursor: "a42500");
			Assert.False(ascVm.HasMorePagesToAppend);

			// order:score at loadedEndPage = 750 stops at the 750 numbered-page wall even if UncappedMaxPage > 750
			PostTabItem scoreTab = PostTabItem.CreateHeadlessForTesting(mainVm, viewParameter, ["wolf", "order:score"], initialPage: 750);
			scoreTab.Posts.Add(new E621Post { ID = 99999 });
			PostsViewModel scoreVm = new(viewConfig, aggregator, settings, downloads, downloadIndex);
			scoreVm.Initialize(scoreTab, autoRefresh: false, headless: true);
			scoreVm.MaxPage = 750;
			scoreVm.UncappedMaxPage = 1200;
			scoreVm.IsMaxPageKnown = true;
			scoreVm.SeedInfiniteScrollCursorForTesting(loadedStart: 750, loadedEnd: 750, wasFull: true, nextCursor: "b99999");

			Assert.False(scoreVm.HasMorePagesToAppend);

			ascVm.Dispose();
			scoreVm.Dispose();
			ascTab.Dispose();
			scoreTab.Dispose();
			mainVm.Dispose();
		});
	}
}
