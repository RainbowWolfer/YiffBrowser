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
}
