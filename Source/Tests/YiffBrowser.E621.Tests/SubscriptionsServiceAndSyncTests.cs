using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class SubscriptionsServiceAndSyncTests {
	private sealed class FakeProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged {
			add { }
			remove { }
		}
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

	private sealed class FakeSettingsService : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged {
			add { }
			remove { }
		}
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}

	private sealed class FakeVideoControlsService : IVideoControlsService {
		public VideoControlsParameters Parameters { get; } = new();
		public void ScheduleSave() { }
	}

	private sealed class FakeSyncBackend : ISubscriptionSyncBackend {
		public List<string[]> TagQueries { get; } = [];
		public Dictionary<string, string> ActiveAliases { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<int, E621Pool> Pools { get; } = [];
		public HashSet<int> MissingPools { get; } = [];
		public List<E621Post> Corpus { get; } = [];

		public Task<E621Post[]> FetchPostsByTagsAsync(string[] tags, int limit, CancellationToken token) {
			lock (TagQueries) {
				TagQueries.Add([.. tags]);
			}

			bool allTildeOr = tags.Length > 0 && tags.All(static t => t.StartsWith('~'));
			if (allTildeOr) {
				HashSet<string> wanted = new(tags.Select(static t => t[1..]), StringComparer.OrdinalIgnoreCase);
				E621Post[] orMatched = Corpus
					.Where(p => SubscriptionService.BuildPostTagSet(p).Overlaps(wanted))
					.OrderByDescending(static p => p.ID)
					.Take(limit)
					.ToArray();
				return Task.FromResult(orMatched);
			}

			string expr = string.Join(' ', tags);
			E621Post[] matched = Corpus
				.Where(p => TagMatcher.MatchesExpression(SubscriptionService.BuildPostTagSet(p), expr, p, p.Rating))
				.OrderByDescending(static p => p.ID)
				.Take(limit)
				.ToArray();
			return Task.FromResult(matched);
		}

		public Task<E621Post[]> FetchPostsByIdsAsync(IReadOnlyList<int> ids, CancellationToken token) {
			HashSet<int> wanted = [.. ids];
			E621Post[] matched = Corpus
				.Where(p => wanted.Contains(p.ID))
				.OrderByDescending(static p => p.ID)
				.ToArray();
			return Task.FromResult(matched);
		}

		public Task<(E621Pool? Pool, bool IsNotFound)> TryGetPoolAsync(int poolId, CancellationToken token) {
			if (MissingPools.Contains(poolId)) {
				return Task.FromResult<(E621Pool?, bool)>((null, true));
			}
			Pools.TryGetValue(poolId, out E621Pool? pool);
			return Task.FromResult((pool, pool == null));
		}

		public Task<string?> ResolveActiveTagAliasAsync(string antecedentTag, CancellationToken token) {
			ActiveAliases.TryGetValue(antecedentTag, out string? consequent);
			return Task.FromResult(consequent);
		}
	}

	[Fact]
	public async Task SyncEngine_batches_single_tags_40_per_request_and_syncs_complex_queries_and_pools_into_global_timeline() {
		FakeProfileService profile = new();
		SubscriptionService service = new(ModuleType.E621, profile);
		FakeSyncBackend backend = new();

		for (int i = 1; i <= 45; i++) {
			string tag = $"artist_{i:D2}";
			_ = service.SubscribeOrUpdate(tag, null, new SubscriptionUpsertOptions(GroupName: i <= 20 ? "Favorites" : "Watchlist"));
			backend.Corpus.Add(MakePost(1000 + i, E621Rating.Safe, artists: [tag], generals: ["sfw_scene"]));
		}

		SubscriptionItemState? complexSub = service.SubscribeOrUpdate(
			"wolf_hero sunset",
			null,
			new SubscriptionUpsertOptions(GroupName: "Favorites"));
		backend.Corpus.Add(MakePost(2500, E621Rating.Safe, artists: ["studio_alpha"], generals: ["wolf_hero", "sunset"]));

		SubscriptionItemState? poolSub = service.SubscribeOrUpdate(
			"pool:77",
			null,
			new SubscriptionUpsertOptions(GroupName: "Comics"));
		backend.Pools[77] = new E621Pool {
			ID = 77,
			Name = "Northern_Lights_Comic",
			PostIDs = [3100, 3200],
			PostCount = 2,
		};
		backend.Corpus.Add(MakePost(3100, E621Rating.Safe, artists: ["comic_author"], generals: ["page_1"]));
		backend.Corpus.Add(MakePost(3200, E621Rating.Safe, artists: ["comic_author"], generals: ["page_2"]));

		// First sync establishes baseline without unseen/auto-download flood.
		SubscriptionSyncSummary firstPass = await SubscriptionSyncEngine.RunSyncPassAsync(service, backend);
		Assert.Equal(47, firstPass.CheckedSubscriptions);
		Assert.Equal(0, firstPass.NewUnseenPosts);
		Assert.Empty(firstPass.AutoDownloadQueue);

		// Verify 45 single tags were chunked into exactly two ~tag OR batch queries (40 + 5) plus 1 complex query = 3 tag queries!
		List<string[]> orBatches = backend.TagQueries.Where(static q => q.All(static t => t.StartsWith('~'))).ToList();
		Assert.Equal(2, orBatches.Count);
		Assert.Equal(40, orBatches[0].Length);
		Assert.Equal(5, orBatches[1].Length);

		// Pool title was automatically resolved from server.
		SubscriptionItemState refreshedPool = service.FindById(poolSub!.Id)!;
		Assert.Equal("Northern_Lights_Comic", refreshedPool.ResolvedPoolTitle);
		Assert.Equal(3200, refreshedPool.BaselinePostId);

		// Global All Timeline covers single tags, multi-tag queries, AND pools in strict global Post.ID descending order!
		E621Post[] allTimeline = service.BuildTimelinePosts();
		Assert.Equal(3200, allTimeline[0].ID);
		Assert.Equal(3100, allTimeline[1].ID);
		Assert.Equal(2500, allTimeline[2].ID);
		Assert.Equal(1045, allTimeline[3].ID);

		// Group-filtered Timeline returns only that 1-level group's posts in Post.ID descending order.
		E621Post[] comicsTimeline = service.BuildTimelinePosts(groupFilter: "Comics");
		Assert.Equal(2, comicsTimeline.Length);
		Assert.Equal(3200, comicsTimeline[0].ID);
		Assert.Contains("Northern Lights Comic", comicsTimeline[0].SubscriptionSourceLabel);
	}

	[Fact]
	public async Task AntiFlood_AutoDownload_AliasHealing_and_Blacklist_filtering_behave_accurately() {
		FakeProfileService profile = new();
		SubscriptionService service = new(ModuleType.E621, profile);
		FakeSyncBackend backend = new();

		SubscriptionItemState subAuto = service.SubscribeOrUpdate(
			"old_wolf_tag",
			null,
			new SubscriptionUpsertOptions(NotifyOnUpdate: true, AutoDownload: true, CustomSubFolder: "Wolves/Auto"))!;
		SubscriptionItemState subExisting = service.SubscribeOrUpdate(
			"steady_fox",
			null,
			new SubscriptionUpsertOptions(NotifyOnUpdate: false, AutoDownload: false))!;

		backend.ActiveAliases["old_wolf_tag"] = "new_wolf_artist";
		backend.Corpus.Add(MakePost(5001, E621Rating.Safe, artists: ["new_wolf_artist"], generals: ["forest"]));
		backend.Corpus.Add(MakePost(5002, E621Rating.Safe, artists: ["steady_fox"], generals: ["meadow"]));

		// Pass 1: Initial baseline + immediate alias healing -> 0 unseen, 0 auto-downloaded historical posts!
		SubscriptionSyncSummary initSummary = await SubscriptionSyncEngine.RunSyncPassAsync(service, backend);
		Assert.Equal(1, initSummary.HealedAliases);
		Assert.Equal(0, initSummary.NewUnseenPosts);
		Assert.Empty(initSummary.AutoDownloadQueue);
		Assert.Equal("new_wolf_artist", service.FindById(subAuto.Id)!.ResolvedAlias);
		Assert.Equal(5001, service.FindById(subAuto.Id)!.BaselinePostId);

		// Pass 2: Add 1 clean new post (#6001) + 1 blacklisted post (#6002) for new_wolf_artist, and 1 new post (#6003) for steady_fox.
		backend.Corpus.Add(MakePost(6001, E621Rating.Safe, artists: ["new_wolf_artist"], generals: ["clean_art"]));
		backend.Corpus.Add(MakePost(6002, E621Rating.Safe, artists: ["new_wolf_artist"], generals: ["blocked_gore_tag"]));
		backend.Corpus.Add(MakePost(6003, E621Rating.Safe, artists: ["steady_fox"], generals: ["sunrise"]));

		SubscriptionSyncSummary deltaSummary = await SubscriptionSyncEngine.RunSyncPassAsync(
			service,
			backend,
			isBlockedOrHidden: p => p.Tags?.General?.Contains("blocked_gore_tag") == true);

		// #6002 was blocked by blacklist, so only #6001 (auto-download + notify) and #6003 (silent follow) became unseen!
		Assert.Equal(2, deltaSummary.UpdatedSubscriptions);
		Assert.Equal(2, deltaSummary.NewUnseenPosts);
		Assert.Equal(1, deltaSummary.NotifySubscriptionsUpdated);
		Assert.Equal(1, deltaSummary.NotifyNewPosts);
		Assert.Single(deltaSummary.AutoDownloadQueue);
		Assert.Equal(6001, deltaSummary.AutoDownloadQueue[0].Post.ID);

		// Auto-downloaded post MUST remain unseen in Timeline until user views it or marks read!
		Assert.Contains(6001, service.FindById(subAuto.Id)!.UnseenPostIds);
		Assert.Equal(6002, service.FindById(subAuto.Id)!.BaselinePostId);

		// Toggling AutoDownload ON for steady_fox (which currently holds unseen #6003 and historical #5002)
		// must request auto-download ONLY for unseen #6003, never historical #5002!
		List<int> triggeredUnseenDownloadIds = [];
		service.AutoDownloadUnseenRequested += (_, posts) => {
			triggeredUnseenDownloadIds.AddRange(posts.Select(static p => p.ID));
		};

		_ = service.SubscribeOrUpdate(
			"steady_fox",
			null,
			new SubscriptionUpsertOptions(AutoDownload: true),
			existingId: subExisting.Id);
		Assert.Equal([6003], triggeredUnseenDownloadIds);

		// Opening #6001 detail clears only #6001 unseen while keeping #6003 unseen.
		Assert.True(service.MarkPostSeen(6001));
		Assert.Empty(service.FindById(subAuto.Id)!.UnseenPostIds);
		Assert.Equal([6003], service.FindById(subExisting.Id)!.UnseenPostIds);
	}

	[Fact]
	public async Task E926_strictly_filters_non_safe_posts_even_when_IgnoreBlacklist_is_enabled() {
		FakeProfileService profile = new();
		SubscriptionService e926Service = new(ModuleType.E926, profile);
		FakeSyncBackend backend = new();

		SubscriptionItemState sub = e926Service.SubscribeOrUpdate(
			"artist_mixed",
			null,
			new SubscriptionUpsertOptions(AutoDownload: true, IgnoreBlacklist: true))!;
		backend.Corpus.Add(MakePost(100, E621Rating.Safe, artists: ["artist_mixed"], generals: ["sfw_base"]));
		_ = await SubscriptionSyncEngine.RunSyncPassAsync(e926Service, backend);

		backend.Corpus.Add(MakePost(101, E621Rating.Explicit, artists: ["artist_mixed"], generals: ["nsfw_item"]));
		backend.Corpus.Add(MakePost(102, E621Rating.Safe, artists: ["artist_mixed"], generals: ["sfw_new"]));

		SubscriptionSyncSummary summary = await SubscriptionSyncEngine.RunSyncPassAsync(e926Service, backend);
		Assert.Equal(1, summary.NewUnseenPosts);
		Assert.Single(summary.AutoDownloadQueue);
		Assert.Equal(102, summary.AutoDownloadQueue[0].Post.ID);
		Assert.All(e926Service.BuildTimelinePosts(), static p => Assert.Equal(E621Rating.Safe, p.Rating));
		Assert.Equal(102, e926Service.FindById(sub.Id)!.BaselinePostId);
	}

	[Fact]
	public void BookmarkImport_BatchText_and_SettingsPackage_roundtrip_preserve_groups_and_deduplicate() {
		FakeProfileService profile = new();
		SubscriptionService service = new(ModuleType.BlepArt, profile);

		List<BookmarkNodeState> bookmarkRoots = [
			new BookmarkNodeState {
				Name = "Top Artists",
				Children = [
					new BookmarkNodeState { Name = "Fluffy Wolf", Tags = ["fluffy_wolf"], Page = 1, LastSeenMaxPostId = 900 },
					new BookmarkNodeState {
						Name = "Nested Subfolder",
						Children = [
							new BookmarkNodeState { Name = "Pool 42", PoolId = 42, Page = 1 },
						],
					},
				],
			},
			new BookmarkNodeState { Name = "wallpaper rating:s", Tags = ["wallpaper", "rating:s"], Page = 2 },
		];

		int imported = service.ImportFromBookmarks(bookmarkRoots);
		Assert.Equal(3, imported);
		// Second import deduplicates cleanly.
		Assert.Equal(0, service.ImportFromBookmarks(bookmarkRoots));

		SubscriptionItemState? wolf = service.FindByQuery("fluffy_wolf");
		SubscriptionItemState? pool = service.FindByQuery(null, 42);
		Assert.NotNull(wolf);
		Assert.Equal("Top Artists", wolf!.GroupName);
		Assert.Equal(900, wolf.BaselinePostId);
		Assert.NotNull(pool);
		Assert.Equal("Top Artists", pool!.GroupName);

		string exportedText = service.FormatBatchText();
		Assert.Contains("wallpaper rating:s", exportedText);
		Assert.Contains("[Top Artists]", exportedText);
		Assert.Contains("pool:42", exportedText);

		SubscriptionBatchImportResult batchRes = service.ApplyBatchText(
			"[SciFi]\ncyber_fox\n\n[Top Artists]\nfluffy_wolf\npool:42",
			replaceMissing: true);
		Assert.Equal(1, batchRes.AddedCount);
		Assert.Equal(1, batchRes.RemovedCount); // wallpaper rating:s removed by replaceMissing

		// Verify SettingsPackageService export + MergeDeduplicate import round-trip.
		FakeSettingsService settings = new();
		settings.Model.SubscriptionSyncInterval = SubscriptionSyncInterval.Every30Minutes;
		ShortcutService shortcutSvc = new(settings);
		FakeVideoControlsService videoSvc = new();
		SettingsPackageService pkgService = new(settings, profile, videoSvc, shortcutSvc);

		SettingsPackageModel pkg = pkgService.CreatePackage(SettingsPackageSections.GeneralSettings | SettingsPackageSections.Subscriptions);
		string json = pkgService.SerializePackage(pkg);

		FakeProfileService dstProfile = new();
		FakeSettingsService dstSettings = new();
		SettingsPackageService dstPkgService = new(dstSettings, dstProfile, new FakeVideoControlsService(), new ShortcutService(dstSettings));
		SettingsPackageModel parsed = dstPkgService.DeserializePackage(json);
		_ = dstPkgService.ImportPackage(parsed, SettingsPackageSections.All, ListImportMode.MergeDeduplicate);

		Assert.Equal(SubscriptionSyncInterval.Every30Minutes, dstSettings.Model.SubscriptionSyncInterval);
		SubscriptionService dstSubService = new(ModuleType.BlepArt, dstProfile);
		Assert.Equal(3, dstSubService.TotalCount);
		Assert.NotNull(dstSubService.FindByQuery("cyber_fox"));
	}

	private static E621Post MakePost(int id, E621Rating rating, string[] artists, string[] generals) => new() {
		ID = id,
		CreatedAt = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
		Rating = rating,
		Score = new Score { Up = 15, Total = 15 },
		File = new Models.E621.File {
			Width = 800,
			Height = 600,
			Ext = "png",
			Size = 24576,
			Md5 = $"{id:x32}",
			URL = $"https://static1.e621.net/data/full_{id}.png",
		},
		Sample = new Sample {
			Has = true,
			Width = 800,
			Height = 600,
			URL = $"https://static1.e621.net/data/sample_{id}.jpg",
		},
		Preview = new Preview {
			Width = 250,
			Height = 188,
			URL = $"https://static1.e621.net/data/preview_{id}.jpg",
		},
		Tags = new Tags {
			Artist = [.. artists],
			General = [.. generals],
			Species = [],
			Character = [],
			Copyright = [],
			Meta = [],
			Lore = [],
		},
	};
}
