using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class PostSetMembershipTests {
	[Fact]
	public void BuildPostSetsQueryUrl_AndFormPairs_IncludeCreatorFilterAndRepeatedPostIds() {
		string generalUrl = E621API.BuildPostSetsQueryUrl("e621.net", "fluffy tails", page: 2, limit: 25, creatorId: null);
		Assert.Equal("https://e621.net/post_sets.json?page=2&limit=25&search[name]=fluffy%20tails", generalUrl);

		string mySetsUrl = E621API.BuildPostSetsQueryUrl("e621.net", "wallpapers", page: 1, limit: 75, creatorId: 4242);
		Assert.Equal("https://e621.net/post_sets.json?page=1&limit=75&search[creator_id]=4242&search[order]=update&search[name]=wallpapers", mySetsUrl);

		List<KeyValuePair<string, string>> pairs = E621API.BuildPostSetIdsFormPairs([101, 202, 101, -5, 303]);
		Assert.Equal(3, pairs.Count);
		Assert.All(pairs, p => Assert.Equal("post_ids[]", p.Key));
		Assert.Equal(["101", "202", "303"], pairs.Select(p => p.Value).ToArray());
	}

	[Fact]
	public async Task UserPostSetsService_CachesPerUser_InvalidatesOnAccountChange_AndUpdatesMembership() {
		int? activeUserId = 500;
		int fetchCalls = 0;

		UserPostSetsService service = new(
			ModuleType.E621,
			currentUserIdProvider: () => activeUserId,
			fetchMySetsOverride: (uid, _) => {
				fetchCalls++;
				return ValueTask.FromResult<E621PostSet[]>([
					new E621PostSet {
						ID = 10,
						Name = "Older_Set",
						ShortName = "older",
						CreatorId = uid,
						IsPublic = true,
						PostIds = [1, 2],
						PostCount = 2,
						UpdatedAt = new DateTime(2026, 1, 1),
					},
					new E621PostSet {
						ID = 20,
						Name = "Private_Picks",
						ShortName = "priv_picks",
						CreatorId = uid,
						IsPublic = false,
						PostIds = [3],
						PostCount = 1,
						UpdatedAt = new DateTime(2026, 6, 1),
					},
				]);
			},
			mutateSetOverride: (setId, ids, remove, _) => {
				// Simulate endpoint succeeding without full JSON body to verify local fallback mutation too,
				// or returning an updated E621PostSet when setId == 20.
				if (setId == 20) {
					List<int> updatedIds = remove ? [] : [3, .. ids];
					return ValueTask.FromResult(new DataResult<E621PostSet>(HttpResultType.Success, new E621PostSet {
						ID = 20,
						Name = "Private_Picks",
						ShortName = "priv_picks",
						CreatorId = activeUserId ?? 0,
						IsPublic = false,
						PostIds = updatedIds,
						PostCount = updatedIds.Count,
						UpdatedAt = new DateTime(2026, 7, 1),
					}));
				}
				return ValueTask.FromResult(new DataResult<E621PostSet>(HttpResultType.Success, null));
			});

		IReadOnlyList<E621PostSet> loaded = await service.RefreshMySetsAsync();
		Assert.Equal(1, fetchCalls);
		Assert.True(service.HasLoadedOnce);
		Assert.Equal([20, 10], loaded.Select(s => s.ID).ToArray());

		// Cached repeat call does not hit network unless force == true
		IReadOnlyList<E621PostSet> cached = await service.RefreshMySetsAsync(force: false);
		Assert.Equal(1, fetchCalls);
		Assert.Equal(2, cached.Count);

		// Add posts to set #20 (server response path) and remove from set #10 (local fallback path)
		PostSetMembershipChangedEventArgs? lastEvent = null;
		service.SetMembershipChanged += (_, e) => lastEvent = e;

		(bool addOk, E621PostSet? updated20) = await service.MutateSetPostsAsync(20, [88, 99], remove: false);
		Assert.True(addOk);
		Assert.NotNull(updated20);
		Assert.Equal([3, 88, 99], updated20!.PostIds);
		Assert.Equal(3, updated20.PostCount);
		Assert.NotNull(lastEvent);
		Assert.Equal(20, lastEvent!.SetId);
		Assert.False(lastEvent.Removed);

		(bool remOk, E621PostSet? updated10) = await service.MutateSetPostsAsync(10, [1], remove: true);
		Assert.True(remOk);
		Assert.NotNull(updated10);
		Assert.Equal([2], updated10!.PostIds);
		Assert.Equal(1, updated10.PostCount);
		Assert.True(lastEvent.Removed);

		// Switching user or logging out invalidates cached sets immediately
		activeUserId = null;
		Assert.False(service.HasLoadedOnce);
		Assert.Empty(service.GetCachedMySets());
	}
}
