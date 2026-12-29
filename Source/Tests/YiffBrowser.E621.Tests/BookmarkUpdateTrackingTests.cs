using Newtonsoft.Json;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Tests;

public class BookmarkUpdateTrackingTests {
	[Fact]
	public void BookmarkNodeState_BackwardCompatibleDeserialization_AndPoolRoundtrip() {
		// Legacy JSON without PoolId / LastSeen* / UnreadNewCount must load cleanly
		string legacyJson = """
		{
			"Name": "wolf rating:s",
			"Tags": ["wolf", "rating:s"],
			"Page": 2,
			"Children": []
		}
		""";
		BookmarkNodeState? legacyState = JsonConvert.DeserializeObject<BookmarkNodeState>(legacyJson);
		Assert.NotNull(legacyState);
		BookmarkNode legacyNode = BookmarkNode.FromState(legacyState!);
		Assert.True(legacyNode.IsBookmark);
		Assert.True(legacyNode.IsSearchBookmark);
		Assert.False(legacyNode.IsPoolBookmark);
		Assert.False(legacyNode.HasUnreadNewPosts);
		Assert.Equal(string.Empty, legacyNode.UnreadBadgeText);

		// Pool bookmark with unread rollup into parent folder
		BookmarkNode folder = BookmarkNode.CreateFolder("Comics");
		BookmarkNode poolNode = BookmarkNode.CreatePoolBookmark(
			poolId: 4201,
			poolName: "Silver_Fox_Chronicles",
			page: 1,
			lastSeenPostCount: 18,
			lastSeenMaxPostId: 9001,
			parent: folder);
		poolNode.UnreadNewCount = 3;
		folder.Children.Add(poolNode);

		Assert.True(poolNode.IsPoolBookmark);
		Assert.False(poolNode.IsFolder);
		Assert.Equal("Silver Fox Chronicles", poolNode.DisplayText);
		Assert.Equal("+3", poolNode.UnreadBadgeText);
		Assert.True(folder.HasUnreadNewPosts);
		Assert.Equal(3, folder.FolderUnreadCount);
		Assert.Equal("+3", folder.UnreadBadgeText);

		// State roundtrip preserves all tracking fields
		BookmarkNodeState folderState = folder.ToState();
		BookmarkNode restoredFolder = BookmarkNode.FromState(folderState);
		Assert.Single(restoredFolder.Children);
		BookmarkNode restoredPool = restoredFolder.Children[0];
		Assert.True(restoredPool.IsPoolBookmark);
		Assert.Equal(4201, restoredPool.PoolId);
		Assert.Equal(18, restoredPool.LastSeenPostCount);
		Assert.Equal(9001, restoredPool.LastSeenMaxPostId);
		Assert.Equal(3, restoredPool.UnreadNewCount);
		Assert.Equal("+3", restoredFolder.UnreadBadgeText);
	}

	[Fact]
	public async Task CheckUpdatesAsync_TracksWatchedPoolsAndTagSearches_SeedsUnseenBaselines_AndClearsOnOpen() {
		BookmarkNode folder = BookmarkNode.CreateFolder("Watched");
		BookmarkNode watchedPool = BookmarkNode.CreatePoolBookmark(
			poolId: 100,
			poolName: "Pool #100",
			lastSeenPostCount: 5,
			lastSeenMaxPostId: 500,
			parent: folder);
		BookmarkNode legacyPoolTag = BookmarkNode.CreateBookmark(["pool:100"], page: 1, parent: folder);
		legacyPoolTag.LastSeenPostCount = 5;

		BookmarkNode trackedSearch = BookmarkNode.CreateBookmark(
			["fox", "rating:s"],
			page: 1,
			parent: folder,
			lastSeenMaxPostId: 2000);
		BookmarkNode unseededSearch = BookmarkNode.CreateBookmark(
			["otter"],
			page: 1,
			parent: folder,
			lastSeenMaxPostId: null);
		BookmarkNode randomSearch = BookmarkNode.CreateBookmark(
			["order:random"],
			page: 1,
			parent: folder,
			lastSeenMaxPostId: 100);

		folder.Children.Add(watchedPool);
		folder.Children.Add(legacyPoolTag);
		folder.Children.Add(trackedSearch);
		folder.Children.Add(unseededSearch);
		folder.Children.Add(randomSearch);

		int poolFetchCount = 0;
		int searchFetchCount = 0;

		BookmarkUpdateCheckSummary summary = await BookmarkUpdateTracker.CheckUpdatesAsync(
			[folder],
			fetchPoolAsync: (poolId, _) => {
				Interlocked.Increment(ref poolFetchCount);
				Assert.Equal(100, poolId);
				return ValueTask.FromResult<E621Pool?>(new E621Pool {
					ID = 100,
					Name = "Autumn_Trail",
					PostCount = 7,
					PostIDs = [100, 200, 300, 400, 500, 610, 620],
				});
			},
			fetchSearchPageAsync: (tags, _, _) => {
				Interlocked.Increment(ref searchFetchCount);
				if (tags.Contains("fox")) {
					return ValueTask.FromResult<E621Post[]>([
						new E621Post { ID = 2050 },
						new E621Post { ID = 2025 },
						new E621Post { ID = 2001 },
						new E621Post { ID = 2000 },
						new E621Post { ID = 1990 },
					]);
				}
				return ValueTask.FromResult<E621Post[]>([
					new E621Post { ID = 3300 },
					new E621Post { ID = 3200 },
				]);
			});

		// Both watchedPool and legacy "pool:100" share 1 deduplicated pool API call!
		Assert.Equal(1, poolFetchCount);
		// randomSearch is skipped; only "fox rating:s" and "otter" hit search probe
		Assert.Equal(2, searchFetchCount);

		Assert.Equal("Autumn Trail", watchedPool.Name);
		Assert.Equal(2, watchedPool.UnreadNewCount);
		Assert.Equal(2, legacyPoolTag.UnreadNewCount);
		Assert.Equal(3, trackedSearch.UnreadNewCount);

		// Unseeded legacy bookmark records baseline 3300 without false-positive unread spam
		Assert.Equal(3300, unseededSearch.LastSeenMaxPostId);
		Assert.Equal(0, unseededSearch.UnreadNewCount);

		Assert.Equal(3, summary.UpdatedBookmarksCount);
		Assert.Equal(7, summary.TotalNewPosts);
		Assert.Equal(7, folder.FolderUnreadCount);
		Assert.Equal("+7", folder.UnreadBadgeText);

		// Opening / observing page 1 of the search & pool updates baselines and clears +N badges
		Assert.True(BookmarkUpdateTracker.ApplyObservedPoolBaseline([folder], 100, "Autumn Trail", postCount: 7, maxPostId: 620));
		Assert.Equal(0, watchedPool.UnreadNewCount);
		Assert.Equal(0, legacyPoolTag.UnreadNewCount);
		Assert.Equal(7, watchedPool.LastSeenPostCount);
		Assert.Equal(620, watchedPool.LastSeenMaxPostId);

		Assert.True(BookmarkUpdateTracker.ApplyObservedSearchBaseline([folder], ["rating:s", "fox"], observedMaxPostId: 2050));
		Assert.Equal(0, trackedSearch.UnreadNewCount);
		Assert.Equal(2050, trackedSearch.LastSeenMaxPostId);
		Assert.False(folder.HasUnreadNewPosts);
	}
}
