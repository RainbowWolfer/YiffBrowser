using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Services;

internal readonly record struct BookmarkUpdateCheckSummary(
	int CheckedCount,
	int UpdatedBookmarksCount,
	int TotalNewPosts
);

internal readonly record struct BookmarkUpdateCheckProgress(
	int CompletedGroups,
	int TotalGroups
);

internal static class BookmarkUpdateTracker {
	public const int DefaultSearchProbeLimit = 25;

	public static bool TryExtractPoolId(BookmarkNode? node, out int poolId) {
		poolId = 0;
		if (node == null || node.IsFolder) {
			return false;
		}

		if (node.PoolId is int explicitPoolId and > 0) {
			poolId = explicitPoolId;
			return true;
		}

		if (node.Tags is { Length: > 0 }) {
			string[] tokens = NormalizeTokens(node.Tags);
			if (tokens.Length == 1
				&& tokens[0].StartsWith("pool:", StringComparison.OrdinalIgnoreCase)
				&& int.TryParse(tokens[0].AsSpan(5), out int parsedId)
				&& parsedId > 0) {
				poolId = parsedId;
				return true;
			}
		}

		return false;
	}

	public static string NormalizeSearchKey(IEnumerable<string>? tags) {
		string[] tokens = NormalizeTokens(tags);
		if (tokens.Length == 0) {
			return string.Empty;
		}

		Array.Sort(tokens, StringComparer.OrdinalIgnoreCase);
		return string.Join(" ", tokens).ToLowerInvariant();
	}

	public static bool IsTrackableSearch(IReadOnlyList<string>? tags) {
		string[] tokens = NormalizeTokens(tags);
		if (tokens.Length == 0) {
			return false;
		}

		foreach (string token in tokens) {
			if (token.StartsWith("order:random", StringComparison.OrdinalIgnoreCase)
				|| token.StartsWith("randseed:", StringComparison.OrdinalIgnoreCase)) {
				return false;
			}
		}

		return E621API.ClassifyCursorPagination(tokens) == CursorPaginationDirection.IdDescending;
	}

	private static string[] NormalizeTokens(IEnumerable<string>? tags) {
		if (tags == null) {
			return [];
		}

		List<string> result = [];
		foreach (string entry in tags) {
			if (string.IsNullOrWhiteSpace(entry)) {
				continue;
			}
			foreach (string part in entry.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
				if (part.Length > 0) {
					result.Add(part);
				}
			}
		}
		return [.. result];
	}

	public static IEnumerable<BookmarkNode> EnumerateAllNodes(IEnumerable<BookmarkNode> roots) {
		foreach (BookmarkNode node in roots) {
			yield return node;
			foreach (BookmarkNode child in EnumerateAllNodes(node.Children)) {
				yield return child;
			}
		}
	}

	public static IReadOnlyList<BookmarkNode> CollectLeafBookmarks(IEnumerable<BookmarkNode> nodes) {
		List<BookmarkNode> leaves = [];
		HashSet<BookmarkNode> seen = new(ReferenceEqualityComparer.Instance);

		void Visit(BookmarkNode current) {
			if (current.IsBookmark) {
				if (seen.Add(current)) {
					leaves.Add(current);
				}
				return;
			}

			foreach (BookmarkNode child in current.Children) {
				Visit(child);
			}
		}

		foreach (BookmarkNode node in nodes) {
			Visit(node);
		}

		return leaves;
	}

	public static bool ApplyObservedPoolBaseline(
		IEnumerable<BookmarkNode> roots,
		int poolId,
		string? poolDisplayName,
		int postCount,
		int maxPostId) {
		if (poolId <= 0 || postCount < 0) {
			return false;
		}

		bool changed = false;
		foreach (BookmarkNode node in EnumerateAllNodes(roots)) {
			if (!TryExtractPoolId(node, out int targetPoolId) || targetPoolId != poolId) {
				continue;
			}

			if (node.LastSeenPostCount != postCount) {
				node.LastSeenPostCount = postCount;
				changed = true;
			}
			if (maxPostId > 0 && node.LastSeenMaxPostId != maxPostId) {
				node.LastSeenMaxPostId = maxPostId;
				changed = true;
			}
			if (node.UnreadNewCount != 0) {
				node.UnreadNewCount = 0;
				changed = true;
			}
			if (node.IsPoolBookmark
				&& !string.IsNullOrWhiteSpace(poolDisplayName)
				&& (string.IsNullOrWhiteSpace(node.Name) || string.Equals(node.Name, $"Pool #{poolId}", StringComparison.OrdinalIgnoreCase))) {
				node.Name = poolDisplayName.Trim();
				changed = true;
			}
		}

		return changed;
	}

	public static bool ApplyObservedSearchBaseline(
		IEnumerable<BookmarkNode> roots,
		IReadOnlyList<string>? tags,
		int observedMaxPostId) {
		if (observedMaxPostId <= 0 || !IsTrackableSearch(tags)) {
			return false;
		}

		string key = NormalizeSearchKey(tags);
		if (key.Length == 0) {
			return false;
		}

		bool changed = false;
		foreach (BookmarkNode node in EnumerateAllNodes(roots)) {
			if (!node.IsBookmark || TryExtractPoolId(node, out _)) {
				continue;
			}

			if (!string.Equals(NormalizeSearchKey(node.Tags), key, StringComparison.Ordinal)) {
				continue;
			}

			int nextMax = Math.Max(node.LastSeenMaxPostId ?? 0, observedMaxPostId);
			if (node.LastSeenMaxPostId != nextMax) {
				node.LastSeenMaxPostId = nextMax;
				changed = true;
			}
			if (node.UnreadNewCount != 0) {
				node.UnreadNewCount = 0;
				changed = true;
			}
		}

		return changed;
	}

	public static async Task<BookmarkUpdateCheckSummary> CheckUpdatesAsync(
		IEnumerable<BookmarkNode> targetNodes,
		Func<int, CancellationToken, ValueTask<E621Pool?>> fetchPoolAsync,
		Func<string[], int, CancellationToken, ValueTask<E621Post[]>> fetchSearchPageAsync,
		int maxConcurrency = 2,
		CancellationToken token = default,
		IProgress<BookmarkUpdateCheckProgress>? progress = null) {
		IReadOnlyList<BookmarkNode> leaves = CollectLeafBookmarks(targetNodes);
		if (leaves.Count == 0) {
			return new BookmarkUpdateCheckSummary(0, 0, 0);
		}

		Dictionary<int, List<BookmarkNode>> poolGroups = [];
		Dictionary<string, (string[] QueryTags, List<BookmarkNode> Nodes)> searchGroups = new(StringComparer.Ordinal);

		foreach (BookmarkNode leaf in leaves) {
			if (TryExtractPoolId(leaf, out int poolId)) {
				if (!poolGroups.TryGetValue(poolId, out List<BookmarkNode>? list)) {
					list = [];
					poolGroups[poolId] = list;
				}
				list.Add(leaf);
			} else if (leaf.Tags is { Length: > 0 } tags && IsTrackableSearch(tags)) {
				string key = NormalizeSearchKey(tags);
				if (key.Length == 0) {
					continue;
				}
				if (!searchGroups.TryGetValue(key, out (string[] QueryTags, List<BookmarkNode> Nodes) entry)) {
					entry = (tags, []);
					searchGroups[key] = entry;
				}
				entry.Nodes.Add(leaf);
			}
		}

		System.Collections.Concurrent.ConcurrentBag<(int PoolId, List<BookmarkNode> GroupNodes, E621Pool Pool)> fetchedPools = [];
		System.Collections.Concurrent.ConcurrentBag<(List<BookmarkNode> GroupNodes, int[] FetchedIds)> fetchedSearches = [];

		int totalGroups = poolGroups.Count + searchGroups.Count;
		int completedGroups = 0;
		progress?.Report(new BookmarkUpdateCheckProgress(0, totalGroups));

		using SemaphoreSlim gate = new(Math.Max(1, maxConcurrency));
		List<Task> tasks = [];

		foreach ((int poolId, List<BookmarkNode> groupNodes) in poolGroups) {
			tasks.Add(Task.Run(async () => {
				await gate.WaitAsync(token).ConfigureAwait(false);
				try {
					E621Pool? pool = await fetchPoolAsync(poolId, token).ConfigureAwait(false);
					if (pool != null && !token.IsCancellationRequested) {
						fetchedPools.Add((poolId, groupNodes, pool));
					}
				} catch (OperationCanceledException) {
				} catch {
				} finally {
					int done = Interlocked.Increment(ref completedGroups);
					progress?.Report(new BookmarkUpdateCheckProgress(done, totalGroups));
					gate.Release();
				}
			}, token));
		}

		foreach ((string _, (string[] queryTags, List<BookmarkNode> groupNodes)) in searchGroups) {
			tasks.Add(Task.Run(async () => {
				await gate.WaitAsync(token).ConfigureAwait(false);
				try {
					E621Post[] posts = await fetchSearchPageAsync(queryTags, DefaultSearchProbeLimit, token).ConfigureAwait(false);
					if (!token.IsCancellationRequested && posts != null) {
						int[] fetchedIds = posts.Where(static p => p is { ID: > 0 }).Select(static p => p.ID).ToArray();
						fetchedSearches.Add((groupNodes, fetchedIds));
					}
				} catch (OperationCanceledException) {
				} catch {
				} finally {
					int done = Interlocked.Increment(ref completedGroups);
					progress?.Report(new BookmarkUpdateCheckProgress(done, totalGroups));
					gate.Release();
				}
			}, token));
		}

		// Return on caller's SynchronizationContext (UI thread in app, test thread in xUnit)
		// so all BookmarkNode property updates execute single-threaded without Dispatcher.Invoke.
		await Task.WhenAll(tasks);
		if (token.IsCancellationRequested) {
			return new BookmarkUpdateCheckSummary(0, 0, 0);
		}

		int checkedNodesCount = 0;
		foreach ((int poolId, List<BookmarkNode> groupNodes, E621Pool pool) in fetchedPools) {
			int currentCount = pool.PostIDs?.Count ?? Math.Max(0, pool.PostCount);
			int currentMaxId = pool.PostIDs is { Count: > 0 } ids ? ids.Max() : 0;
			string? displayName = pool.DisplayName;
			foreach (BookmarkNode node in groupNodes) {
				ApplyPoolCheckResultToNode(node, poolId, displayName, pool.PostIDs, currentCount, currentMaxId);
				checkedNodesCount++;
			}
		}

		foreach ((List<BookmarkNode> groupNodes, int[] fetchedIds) in fetchedSearches) {
			foreach (BookmarkNode node in groupNodes) {
				ApplySearchCheckResultToNode(node, fetchedIds);
				checkedNodesCount++;
			}
		}

		int updatedBookmarks = 0;
		int totalNew = 0;
		foreach (BookmarkNode leaf in leaves) {
			if (leaf.UnreadNewCount > 0) {
				updatedBookmarks++;
				totalNew += leaf.UnreadNewCount;
			}
		}

		return new BookmarkUpdateCheckSummary(checkedNodesCount, updatedBookmarks, totalNew);
	}

	internal static void ApplyPoolCheckResultToNode(
		BookmarkNode node,
		int poolId,
		string? poolDisplayName,
		IReadOnlyList<int>? poolPostIds,
		int currentCount,
		int currentMaxId) {
		if (node.IsPoolBookmark
			&& !string.IsNullOrWhiteSpace(poolDisplayName)
			&& (string.IsNullOrWhiteSpace(node.Name) || string.Equals(node.Name, $"Pool #{poolId}", StringComparison.OrdinalIgnoreCase))) {
			node.Name = poolDisplayName.Trim();
		}

		if (node.LastSeenPostCount == null && node.LastSeenMaxPostId == null) {
			node.LastSeenPostCount = currentCount;
			if (currentMaxId > 0) {
				node.LastSeenMaxPostId = currentMaxId;
			}
			node.UnreadNewCount = 0;
			return;
		}

		int deltaByCount = node.LastSeenPostCount is int prevCount
			? Math.Max(0, currentCount - prevCount)
			: 0;

		int deltaById = 0;
		if (deltaByCount == 0
			&& node.LastSeenMaxPostId is int prevMax and > 0
			&& poolPostIds is { Count: > 0 }) {
			deltaById = poolPostIds.Count(id => id > prevMax);
		}

		if (node.LastSeenPostCount is int oldCount && currentCount < oldCount) {
			node.LastSeenPostCount = currentCount;
		}

		node.UnreadNewCount = Math.Max(deltaByCount, deltaById);
	}

	internal static void ApplySearchCheckResultToNode(BookmarkNode node, IReadOnlyList<int> fetchedPostIds) {
		int currentMaxId = fetchedPostIds.Count > 0 ? fetchedPostIds.Max() : 0;
		if (node.LastSeenMaxPostId is not int prevMax || prevMax <= 0) {
			if (currentMaxId > 0) {
				node.LastSeenMaxPostId = currentMaxId;
			}
			node.UnreadNewCount = 0;
			return;
		}

		int newerCount = 0;
		for (int i = 0; i < fetchedPostIds.Count; i++) {
			if (fetchedPostIds[i] > prevMax) {
				newerCount++;
			}
		}

		node.UnreadNewCount = newerCount;
	}
}
