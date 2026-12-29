using System.Windows.Input;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Tests;

public class LocalCollectionServiceTests {
#pragma warning disable CS0067
	private sealed class InMemoryProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public int ScheduleSaveCount { get; private set; }
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() => ScheduleSaveCount++;
		public void FlushSave() { }
	}

	private sealed class InMemorySettingsService : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}
#pragma warning restore CS0067

	[Fact]
	public void CreateAddRemoveRenameDelete_AndPerSiteIsolation() {
		InMemoryProfileService profile = new();
		LocalCollectionService e621 = new(ModuleType.E621, profile);
		LocalCollectionService blep = new(ModuleType.BlepArt, profile);

		int changeEvents = 0;
		e621.Changed += (_, _) => changeEvents++;

		LocalCollection favs = e621.Create("Wallpapers", [100, 200, 100, -1, 300]);
		Assert.Equal("Wallpapers", favs.Name);
		Assert.Equal([100, 200, 300], favs.PostIds);
		Assert.Empty(blep.GetAll());

		// AddPosts deduplicates while preserving order
		int added = e621.AddPosts(favs.Id, [200, 400, 500, 400]);
		Assert.Equal(2, added);
		Assert.Equal([100, 200, 300, 400, 500], e621.FindById(favs.Id)!.PostIds);
		Assert.True(e621.ContainsPost(favs.Id, 400));

		// RemovePosts removes only specified IDs
		int removed = e621.RemovePosts(favs.Id, [200, 999]);
		Assert.Equal(1, removed);
		Assert.Equal([100, 300, 400, 500], e621.FindById(favs.Id)!.PostIds);

		// Rename
		Assert.True(e621.Rename(favs.Id, "Desktop Wallpapers"));
		Assert.Equal("Desktop Wallpapers", e621.FindById(favs.Id)!.Name);
		Assert.Equal(4, changeEvents);

		// Persistence roundtrip in a fresh service instance
		LocalCollectionService reloaded = new(ModuleType.E621, profile);
		LocalCollection? reloadedFavs = reloaded.FindById(favs.Id);
		Assert.NotNull(reloadedFavs);
		Assert.Equal("Desktop Wallpapers", reloadedFavs!.Name);
		Assert.Equal([100, 300, 400, 500], reloadedFavs.PostIds);

		// Delete
		Assert.True(reloaded.Delete(favs.Id));
		Assert.Empty(reloaded.GetAll());
		Assert.True(profile.ScheduleSaveCount >= 5);
	}

	[Fact]
	public void PostTabTitleHelperAndClosedTabRecord_SupportCollectionTabs() {
		Assert.Equal("#12345 · artist_a", PostTabTitleHelper.ForSinglePost(12345, "artist_a"));
		Assert.Equal("Post #12345", PostTabTitleHelper.ForSinglePost(12345));
		Assert.Equal("My Picks", PostTabTitleHelper.ForCollection("My Picks", [1, 2]));
		Assert.Equal("Pinned (3)", PostTabTitleHelper.ForCollection(null, [1, 2, 3]));
		Assert.Equal("Post #42", PostTabTitleHelper.ForCollection(null, [42]));

		ClosedTabRecord record = new() {
			Kind = PostTabKind.Collection,
			CollectionId = "col-abc",
			CustomTitle = "My Picks",
			PinnedPostIds = [10, 20, 30],
			Page = 2,
		};

		ClosedTabRecordState state = record.ToState();
		ClosedTabRecord roundtrip = ClosedTabRecord.FromState(state);

		Assert.Equal(PostTabKind.Collection, roundtrip.Kind);
		Assert.Equal("col-abc", roundtrip.CollectionId);
		Assert.Equal("My Picks", roundtrip.CustomTitle);
		Assert.NotNull(roundtrip.PinnedPostIds);
		Assert.Equal([10, 20, 30], roundtrip.PinnedPostIds!);
		Assert.Equal("My Picks · p.2", roundtrip.DisplayText);
	}

	[Fact]
	public void CollectionsPanelShortcut_DefaultsToAlt5WithZeroConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		Assert.True(service.MatchesKey(ShortcutActions.GlobalOpenCollectionsPanel, Key.D5, ModifierKeys.Alt));
		Assert.Equal("Alt+5", service.GetDisplayText(ShortcutActions.GlobalOpenCollectionsPanel));
		Assert.Empty(service.FindConflicts());
	}

	[Fact]
	public void ReorderPosts_MovePostsToBoundary_AndAtomicMovePosts_PersistOrderAndDeduplicate() {
		InMemoryProfileService profile = new();
		LocalCollectionService service = new(ModuleType.E621, profile);
		LocalCollection source = service.Create("Favorites", [10, 20, 30, 40, 50]);
		LocalCollection target = service.Create("Archive", [30, 99]);

		int changeCount = 0;
		service.Changed += (_, _) => changeCount++;

		// Single reorder before target
		Assert.True(service.ReorderPosts(source.Id, [40], targetPostId: 20, insertBefore: true));
		Assert.Equal([10, 40, 20, 30, 50], service.FindById(source.Id)!.PostIds);

		// Multi-select reorder after target preserves collection order among moving items
		Assert.True(service.ReorderPosts(source.Id, [50, 10], targetPostId: 20, insertBefore: false));
		Assert.Equal([40, 20, 10, 50, 30], service.FindById(source.Id)!.PostIds);

		// Dropping onto a moving item itself is a safe no-op
		Assert.False(service.ReorderPosts(source.Id, [10, 50], targetPostId: 50, insertBefore: true));

		// Move to top / bottom boundaries
		Assert.True(service.MovePostsToBoundary(source.Id, [50, 30], toStart: true));
		Assert.Equal([50, 30, 40, 20, 10], service.FindById(source.Id)!.PostIds);
		Assert.False(service.MovePostsToBoundary(source.Id, [50, 30], toStart: true));

		Assert.True(service.MovePostsToBoundary(source.Id, [50, 40], toStart: false));
		Assert.Equal([30, 20, 10, 50, 40], service.FindById(source.Id)!.PostIds);

		// Atomic MovePosts across collections deduplicates existing IDs in target and fires Changed once
		int beforeMoveChanges = changeCount;
		(int added, int removed) = service.MovePosts(source.Id, target.Id, [30, 10, 40]);
		Assert.Equal(2, added);
		Assert.Equal(3, removed);
		Assert.Equal(beforeMoveChanges + 1, changeCount);
		Assert.Equal([20, 50], service.FindById(source.Id)!.PostIds);
		Assert.Equal([30, 99, 10, 40], service.FindById(target.Id)!.PostIds);

		// Reload from persisted state verifies exact order survived
		LocalCollectionService reloaded = new(ModuleType.E621, profile);
		Assert.Equal([20, 50], reloaded.FindById(source.Id)!.PostIds);
		Assert.Equal([30, 99, 10, 40], reloaded.FindById(target.Id)!.PostIds);
	}

	[Fact]
	public void PostFileDragHelper_WithCollectionReorderPayload_BeginsMoveDragWithoutUncachedToast() {
		System.Windows.DependencyObject dummySource = new();
		YiffBrowser.E621.Models.E621.E621Post uncachedPost = new() {
			ID = 777,
			File = new() {
				URL = "https://static1.e621.net/data/00/00/777.png",
				Ext = "png",
				Size = 12345,
			},
		};

		List<string> toasts = [];
		System.Windows.DataObject? capturedData = null;
		System.Windows.DragDropEffects capturedEffects = System.Windows.DragDropEffects.None;

		YiffBrowser.E621.Helpers.CollectionReorderDragPayload payload = new("col-1", ModuleType.E621, [777]);
		bool started = YiffBrowser.E621.Helpers.PostFileDragHelper.TryBeginDrag(
			dummySource,
			[uncachedPost],
			ModuleType.E621,
			showToast: toasts.Add,
			stagingRoot: System.IO.Path.Combine(System.IO.Path.GetTempPath(), "YB_DragTest_" + Guid.NewGuid().ToString("N")),
			blacklistPredicate: static _ => false,
			dragInvoker: (_, data, effects) => {
				capturedData = data;
				capturedEffects = effects;
				return System.Windows.DragDropEffects.Move;
			},
			collectionReorderPayload: payload);

		Assert.True(started);
		Assert.Empty(toasts);
		Assert.Equal(System.Windows.DragDropEffects.Move, capturedEffects);
		Assert.NotNull(capturedData);
		Assert.True(capturedData!.GetDataPresent(YiffBrowser.E621.Helpers.PostFileDragHelper.CollectionReorderDataFormat));
		YiffBrowser.E621.Helpers.CollectionReorderDragPayload extracted = Assert.IsType<YiffBrowser.E621.Helpers.CollectionReorderDragPayload>(
			capturedData.GetData(YiffBrowser.E621.Helpers.PostFileDragHelper.CollectionReorderDataFormat));
		Assert.Equal("col-1", extracted.CollectionId);
		Assert.Equal([777], extracted.PostIds);
	}
}
