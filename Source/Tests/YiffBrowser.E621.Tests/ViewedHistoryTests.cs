using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.Tests;

public sealed class ViewedHistoryTests {
#pragma warning disable CS0067
	private sealed class FakeProfileService : IAppProfileService {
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
#pragma warning restore CS0067

	private static E621Post MakePost(int id, string ext = "png", string[]? artists = null) => new() {
		ID = id,
		Preview = new Preview { URL = $"https://static1.e621.net/data/preview/{id}.jpg" },
		File = new Models.E621.File { Ext = ext, URL = $"https://static1.e621.net/data/{id}.{ext}" },
		Tags = new Tags { Artist = artists?.ToList() ?? [] },
	};

	[Fact]
	public void Record_PromotesRevisitedPost_IncrementsViewCount_AndFiltersArtistMetaTags() {
		FakeProfileService profile = new();
		ViewedHistoryService svc = new(ModuleType.E621, profile, maxEntries: 50);

		svc.Record(MakePost(100, "png", ["conditional_dnp", "alice", "unknown_artist"]));
		svc.Record(MakePost(200, "webm", ["bob"]));

		Assert.True(svc.IsViewed(100));
		Assert.True(svc.IsViewed(200));
		Assert.False(svc.IsViewed(999));

		IReadOnlyList<ViewedPostEntryState> firstSnap = svc.GetEntries();
		Assert.Equal([200, 100], firstSnap.Select(e => e.PostId).ToArray());
		Assert.Equal("alice", firstSnap[1].Artists);
		Assert.Equal(1, firstSnap[1].ViewCount);

		// Revisit post #100 -> promoted to index 0 with ViewCount = 2.
		svc.Record(MakePost(100, "png", ["alice"]));
		IReadOnlyList<ViewedPostEntryState> secondSnap = svc.GetEntries();
		Assert.Equal([100, 200], secondSnap.Select(e => e.PostId).ToArray());
		Assert.Equal(2, secondSnap[0].ViewCount);
	}

	[Fact]
	public void Record_EnforcesMaxEntriesLruEviction_AndIsolatesSites() {
		FakeProfileService profile = new();
		ViewedHistoryService e621 = new(ModuleType.E621, profile, maxEntries: 10);
		ViewedHistoryService blep = new(ModuleType.BlepArt, profile, maxEntries: 10);

		for (int id = 1; id <= 14; id++) {
			e621.RecordCore(id, $"https://example.com/{id}.jpg", "artist", "png", 0, DateTime.Now.AddSeconds(id));
		}
		blep.Record(MakePost(555, "gif", ["charlie"]));

		e621.FlushPendingSave();
		blep.FlushPendingSave();

		Assert.Equal(10, e621.Count);
		Assert.False(e621.IsViewed(1));
		Assert.False(e621.IsViewed(4));
		Assert.True(e621.IsViewed(5));
		Assert.True(e621.IsViewed(14));
		Assert.False(e621.IsViewed(555));
		Assert.True(blep.IsViewed(555));

		// Reload into fresh service instance to verify persistence round-trip.
		ViewedHistoryService reloaded = new(ModuleType.E621, profile, maxEntries: 10);
		Assert.Equal(10, reloaded.Count);
		Assert.Equal(14, reloaded.GetEntries()[0].PostId);

		Assert.True(reloaded.Remove(14));
		Assert.False(reloaded.IsViewed(14));
		Assert.Equal(9, reloaded.Clear());
		Assert.Equal(0, reloaded.Count);
	}

	[Fact]
	public void PanelFilterHelpers_MatchIdArtistExtAndMediaCategory() {
		ViewedPostEntryState entry = new() {
			PostId = 481516,
			Artists = "fluffy_wolf, star_painter",
			FileExt = "webm",
		};

		Assert.True(ViewedHistoryPanelViewModel.MatchesQuery(entry, "#4815", "4815"));
		Assert.True(ViewedHistoryPanelViewModel.MatchesQuery(entry, "STAR_PAINTER", "STAR_PAINTER"));
		Assert.True(ViewedHistoryPanelViewModel.MatchesQuery(entry, "webm", "webm"));
		Assert.False(ViewedHistoryPanelViewModel.MatchesQuery(entry, "dragon", "dragon"));

		Assert.True(ViewedHistoryPanelViewModel.MatchesMedia("webm", PageMediaFilter.Animated));
		Assert.True(ViewedHistoryPanelViewModel.MatchesMedia("webm", PageMediaFilter.VideosOnly));
		Assert.False(ViewedHistoryPanelViewModel.MatchesMedia("webm", PageMediaFilter.StaticImages));
		Assert.True(ViewedHistoryPanelViewModel.MatchesMedia("gif", PageMediaFilter.GifsOnly));
		Assert.True(ViewedHistoryPanelViewModel.MatchesMedia("png", PageMediaFilter.StaticImages));
	}

	[Fact]
	public void ViewModel_PreParameterProperties_DoNotThrowBeforeInitialization() {
		ViewedHistoryPanelViewModel vm = new();
		Assert.Equal(string.Empty, vm.ClearConfirmText);
		Assert.NotNull(vm.CountSummaryText);
		Assert.NotNull(vm.EmptyStateText);
		Assert.False(vm.HasAnyEntries);
		Assert.False(vm.HasFilteredEntries);
	}
}
