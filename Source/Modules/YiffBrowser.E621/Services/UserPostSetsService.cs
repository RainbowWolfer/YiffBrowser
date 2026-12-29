using System.Collections.Concurrent;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public sealed class PostSetMembershipChangedEventArgs(int setId, E621PostSet? updatedSet, IReadOnlyList<int> postIds, bool removed) : EventArgs {
	public int SetId { get; } = setId;
	public E621PostSet? UpdatedSet { get; } = updatedSet;
	public IReadOnlyList<int> PostIds { get; } = postIds;
	public bool Removed { get; } = removed;
}

public sealed class UserPostSetsService {
	private static readonly ConcurrentDictionary<ModuleType, UserPostSetsService> Instances = new();

	public static UserPostSetsService Get(ModuleType moduleType) =>
		Instances.GetOrAdd(moduleType, static m => new UserPostSetsService(m));

	public event EventHandler? Changed;
	public event EventHandler<PostSetMembershipChangedEventArgs>? SetMembershipChanged;

	private readonly ModuleType moduleType;
	private readonly Func<int?>? currentUserIdProvider;
	private readonly Func<int, CancellationToken, ValueTask<E621PostSet[]>>? fetchMySetsOverride;
	private readonly Func<int, IReadOnlyList<int>, bool, CancellationToken, ValueTask<DataResult<E621PostSet>>>? mutateSetOverride;

	private readonly object gate = new();
	private readonly List<E621PostSet> cachedSets = [];
	private Task<IReadOnlyList<E621PostSet>>? inflightRefresh;
	private int cachedForUserId;
	private bool hasLoadedOnce;

	public UserPostSetsService(
		ModuleType moduleType,
		Func<int?>? currentUserIdProvider = null,
		Func<int, CancellationToken, ValueTask<E621PostSet[]>>? fetchMySetsOverride = null,
		Func<int, IReadOnlyList<int>, bool, CancellationToken, ValueTask<DataResult<E621PostSet>>>? mutateSetOverride = null) {
		this.moduleType = moduleType;
		this.currentUserIdProvider = currentUserIdProvider;
		this.fetchMySetsOverride = fetchMySetsOverride;
		this.mutateSetOverride = mutateSetOverride;

		if (currentUserIdProvider == null) {
			try {
				E621UserService userService = E621UserService.GetUserService(moduleType);
				userService.LoginChanged += OnUserLoginChanged;
			} catch {
				// Headless unit test without IoC container.
			}
		}
	}

	public bool HasLoadedOnce {
		get {
			SyncCurrentUserCacheValidity();
			lock (gate) {
				return hasLoadedOnce;
			}
		}
	}

	public bool IsLoading {
		get {
			lock (gate) {
				return inflightRefresh is { IsCompleted: false };
			}
		}
	}

	private int? ResolveCurrentUserId() {
		if (currentUserIdProvider != null) {
			return currentUserIdProvider();
		}
		try {
			return E621UserService.GetUserService(moduleType).LoggedInUser?.Id;
		} catch {
			return null;
		}
	}

	private void OnUserLoginChanged(E621User? user, E621Post? avatar) {
		int nextUserId = user?.Id ?? 0;
		bool cleared = false;
		lock (gate) {
			if (cachedForUserId != nextUserId) {
				cachedSets.Clear();
				cachedForUserId = nextUserId;
				hasLoadedOnce = false;
				inflightRefresh = null;
				cleared = true;
			}
		}

		if (cleared) {
			Changed?.Invoke(this, EventArgs.Empty);
		}

		if (nextUserId > 0) {
			_ = RefreshMySetsAsync(force: true);
		}
	}

	private int SyncCurrentUserCacheValidity() {
		int userId = ResolveCurrentUserId() ?? 0;
		lock (gate) {
			if (cachedForUserId != userId) {
				cachedSets.Clear();
				cachedForUserId = userId;
				hasLoadedOnce = false;
				inflightRefresh = null;
			}
		}
		return userId;
	}

	public IReadOnlyList<E621PostSet> GetCachedMySets() {
		SyncCurrentUserCacheValidity();
		lock (gate) {
			return [.. cachedSets];
		}
	}

	public void ClearCache() {
		lock (gate) {
			cachedSets.Clear();
			hasLoadedOnce = false;
			inflightRefresh = null;
		}
		Changed?.Invoke(this, EventArgs.Empty);
	}

	public Task<IReadOnlyList<E621PostSet>> RefreshMySetsAsync(bool force = false, CancellationToken token = default) {
		int userId = SyncCurrentUserCacheValidity();
		if (userId <= 0) {
			return Task.FromResult<IReadOnlyList<E621PostSet>>([]);
		}

		lock (gate) {
			if (!force && hasLoadedOnce) {
				return Task.FromResult<IReadOnlyList<E621PostSet>>([.. cachedSets]);
			}
			if (inflightRefresh is { IsCompleted: false } existing) {
				return existing;
			}
			Task<IReadOnlyList<E621PostSet>> started = FetchCoreAsync(userId, token);
			inflightRefresh = started;
			return started;
		}
	}

	private async Task<IReadOnlyList<E621PostSet>> FetchCoreAsync(int userId, CancellationToken token) {
		try {
			E621PostSet[] fetched = fetchMySetsOverride != null
				? await fetchMySetsOverride(userId, token).ConfigureAwait(false)
				: await E621API.GetAPI(moduleType).GetPostSetsAsync(query: null, page: 1, limit: 75, token: token, creatorId: userId).ConfigureAwait(false);

			List<E621PostSet> ordered = (fetched ?? [])
				.Where(s => s is { ID: > 0 })
				.OrderByDescending(s => s.UpdatedAt)
				.ThenByDescending(s => s.ID)
				.ToList();

			IReadOnlyList<E621PostSet> snapshot;
			lock (gate) {
				if (cachedForUserId == userId) {
					cachedSets.Clear();
					cachedSets.AddRange(ordered);
					hasLoadedOnce = true;
				}
				snapshot = [.. cachedSets];
			}

			Changed?.Invoke(this, EventArgs.Empty);
			return snapshot;
		} catch {
			lock (gate) {
				return [.. cachedSets];
			}
		} finally {
			lock (gate) {
				if (inflightRefresh?.IsCompleted == true) {
					inflightRefresh = null;
				}
			}
		}
	}

	public async Task<(bool Success, E621PostSet? UpdatedSet)> MutateSetPostsAsync(
		int setId,
		IEnumerable<int> postIds,
		bool remove,
		CancellationToken token = default) {
		if (setId <= 0 || postIds == null) {
			return (false, null);
		}

		int[] normalizedIds = postIds.Where(id => id > 0).Distinct().ToArray();
		if (normalizedIds.Length == 0) {
			return (false, null);
		}

		int userId = SyncCurrentUserCacheValidity();
		if (userId <= 0) {
			return (false, null);
		}

		DataResult<E621PostSet> result;
		try {
			if (mutateSetOverride != null) {
				result = await mutateSetOverride(setId, normalizedIds, remove, token).ConfigureAwait(false);
			} else {
				E621API api = E621API.GetAPI(moduleType);
				result = remove
					? await api.RemovePostsFromSetAsync(setId, normalizedIds, token).ConfigureAwait(false)
					: await api.AddPostsToSetAsync(setId, normalizedIds, token).ConfigureAwait(false);
			}
		} catch {
			return (false, null);
		}

		if (result.ResultType != HttpResultType.Success) {
			return (false, null);
		}

		E621PostSet? effectiveSet = result.Data;
		lock (gate) {
			int idx = cachedSets.FindIndex(s => s.ID == setId);
			if (effectiveSet is { ID: > 0 }) {
				if (idx >= 0) {
					cachedSets[idx] = effectiveSet;
				} else {
					cachedSets.Insert(0, effectiveSet);
				}
			} else if (idx >= 0) {
				E621PostSet existing = cachedSets[idx];
				ApplyLocalPostIdsMutation(existing, normalizedIds, remove);
				effectiveSet = existing;
			}
		}

		Changed?.Invoke(this, EventArgs.Empty);
		SetMembershipChanged?.Invoke(this, new PostSetMembershipChangedEventArgs(setId, effectiveSet, normalizedIds, remove));
		return (true, effectiveSet);
	}

	public static void ApplyLocalPostIdsMutation(E621PostSet target, IReadOnlyList<int> postIds, bool remove) {
		if (target == null || postIds == null || postIds.Count == 0) {
			return;
		}

		List<int> list = target.PostIds ??= [];
		if (remove) {
			HashSet<int> removeSet = [.. postIds];
			list.RemoveAll(removeSet.Contains);
		} else {
			HashSet<int> existing = [.. list];
			foreach (int id in postIds) {
				if (id > 0 && existing.Add(id)) {
					list.Add(id);
				}
			}
		}

		target.PostCount = list.Count;
		target.UpdatedAt = DateTime.Now;
	}
}
