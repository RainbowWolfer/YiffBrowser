using RW.Base.WPF.Extensions;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal readonly record struct SubscriptionUpsertOptions(
	string? CustomTitle = null,
	string? GroupName = null,
	bool NotifyOnUpdate = false,
	bool AutoDownload = false,
	string? CustomSubFolder = null,
	bool IgnoreBlacklist = false,
	bool IsPaused = false
);

internal readonly record struct SubscriptionBatchImportResult(
	int AddedCount,
	int UpdatedCount,
	int RemovedCount
);

internal sealed partial class SubscriptionService {
	public const int MaxUnseenIdsPerItem = 200;
	public const int MaxCachedPostsPerItem = 30;

	private static readonly ConcurrentDictionary<ModuleType, SubscriptionService> Services = new();

	[GeneratedRegex(@"^pool:(?<id>\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
	private static partial Regex SinglePoolTagRegex();

	public static SubscriptionService Get(ModuleType moduleType) =>
		Services.GetOrAdd(moduleType, static type => new SubscriptionService(type));

	public static SubscriptionService? TryGet(ModuleType moduleType) =>
		IoC.Container == null
			? (Services.TryGetValue(moduleType, out SubscriptionService? existing) ? existing : null)
			: Get(moduleType);

	public static void FlushAllPendingSaves() {
		foreach (SubscriptionService service in Services.Values) {
			service.FlushPendingSave();
		}
	}

	private readonly object syncLock = new();
	private readonly IAppProfileService profileService;
	private readonly DebouncedAction saveDebounce;
	private bool loaded;
	private ModuleSubscriptionsState state = new();

	public SubscriptionService(ModuleType moduleType, IAppProfileService? customProfileService = null) {
		ModuleType = moduleType;
		profileService = customProfileService ?? IoC.GetService<IAppProfileService>();
		if (customProfileService == null && IoC.Container != null) {
			IoC.EventAggregator.GetEvent<ProfileDataImportedEvent>().Subscribe(args => {
				if (args.ImportedSections.HasFlag(SettingsPackageSections.Subscriptions)) {
					lock (syncLock) {
						loaded = false;
						EnsureLoadedNoLock();
					}
					RaiseChanged();
				}
			});
		}
		saveDebounce = new DebouncedAction(TimeSpan.FromMilliseconds(350), PersistNow);
	}

	public ModuleType ModuleType { get; }

	public event EventHandler? Changed;

	/// <summary>Raised when an existing subscription enables <c>AutoDownload</c> while holding unseen posts.</summary>
	public event Action<SubscriptionItemState, IReadOnlyList<E621Post>>? AutoDownloadUnseenRequested;

	public void FlushPendingSave() {
		lock (syncLock) {
			if (!loaded) {
				return;
			}
		}
		saveDebounce.Cancel();
		PersistNow();
	}

	private void PersistNow() {
		try {
			profileService.ScheduleSave();
		} catch {
		}
	}

	public ModuleSubscriptionsState EnsureLoaded() {
		lock (syncLock) {
			return EnsureLoadedNoLock();
		}
	}

	private ModuleSubscriptionsState EnsureLoadedNoLock() {
		if (loaded) {
			return state;
		}

		string modName = ModuleType.ToString();
		profileService.Model.ModuleSubscriptions ??= [];
		ModuleSubscriptionsState? saved = profileService.Model.ModuleSubscriptions
			.FirstOrDefault(m => string.Equals(m.Module, modName, StringComparison.OrdinalIgnoreCase));
		if (saved == null) {
			saved = new ModuleSubscriptionsState { Module = modName };
			profileService.Model.ModuleSubscriptions.Add(saved);
		}

		saved.Groups ??= [];
		saved.Items ??= [];
		foreach (SubscriptionItemState item in saved.Items) {
			NormalizeItemInPlace(item);
		}
		EnsureGroupsCoverAssignedNamesNoLock(saved);

		state = saved;
		loaded = true;
		return state;
	}

	public IReadOnlyList<SubscriptionItemState> GetItemsSnapshot() {
		lock (syncLock) {
			EnsureLoadedNoLock();
			return [.. state.Items];
		}
	}

	public IReadOnlyList<SubscriptionGroupState> GetGroupsSnapshot() {
		lock (syncLock) {
			EnsureLoadedNoLock();
			return [.. state.Groups];
		}
	}

	public int TotalCount {
		get {
			lock (syncLock) {
				EnsureLoadedNoLock();
				return state.Items.Count;
			}
		}
	}

	public int TotalUnseenCount {
		get {
			lock (syncLock) {
				EnsureLoadedNoLock();
				HashSet<int> uniqueUnseen = [];
				foreach (SubscriptionItemState item in state.Items) {
					if (item.UnseenPostIds is { Count: > 0 }) {
						foreach (int id in item.UnseenPostIds) {
							if (id > 0) {
								uniqueUnseen.Add(id);
							}
						}
					}
				}
				return uniqueUnseen.Count;
			}
		}
	}

	public static (string NormalizedTags, int? PoolId, string IdentityKey) NormalizeQuery(string? rawTags, int? explicitPoolId = null) {
		if (explicitPoolId is int pid and > 0) {
			string poolTag = $"pool:{pid}";
			return (poolTag, pid, poolTag);
		}

		string cleaned = string.IsNullOrWhiteSpace(rawTags)
			? string.Empty
			: string.Join(' ', rawTags.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		if (cleaned.Length == 0) {
			return (string.Empty, null, string.Empty);
		}

		Match poolMatch = SinglePoolTagRegex().Match(cleaned);
		if (poolMatch.Success && int.TryParse(poolMatch.Groups["id"].Value, out int parsedPoolId) && parsedPoolId > 0) {
			string poolTag = $"pool:{parsedPoolId}";
			return (poolTag, parsedPoolId, poolTag);
		}

		return (cleaned, null, cleaned.ToLowerInvariant());
	}

	public static bool IsBatchableSingleTag(SubscriptionItemState item, out string effectiveSingleTag) {
		effectiveSingleTag = string.Empty;
		if (item == null || item.PoolId is > 0) {
			return false;
		}

		string candidate = !string.IsNullOrWhiteSpace(item.ResolvedAlias)
			? item.ResolvedAlias!.Trim()
			: (item.Tags ?? string.Empty).Trim();
		if (candidate.Length == 0) {
			return false;
		}

		if (candidate[0] is '-' or '~' or '!' or '(' or ')' or '"') {
			return false;
		}

		for (int i = 0; i < candidate.Length; i++) {
			char c = candidate[i];
			if (char.IsWhiteSpace(c) || c is ':' or '*' or '|' or '&' or '(' or ')' or '"') {
				return false;
			}
		}

		effectiveSingleTag = candidate.ToLowerInvariant();
		return true;
	}

	public static string GetDisplayTitle(SubscriptionItemState item) {
		if (!string.IsNullOrWhiteSpace(item.CustomTitle)) {
			return item.CustomTitle!.Trim();
		}
		if (item.PoolId is int pid and > 0) {
			return !string.IsNullOrWhiteSpace(item.ResolvedPoolTitle)
				? item.ResolvedPoolTitle!.Trim().Replace('_', ' ')
				: $"Pool #{pid}";
		}
		if (!string.IsNullOrWhiteSpace(item.ResolvedAlias)
			&& !string.Equals(item.ResolvedAlias, item.Tags, StringComparison.OrdinalIgnoreCase)) {
			return $"{item.Tags} → {item.ResolvedAlias}";
		}
		return item.Tags;
	}

	public static string GetAttributionLabel(SubscriptionItemState item) {
		if (!string.IsNullOrWhiteSpace(item.CustomTitle)) {
			return "@" + item.CustomTitle!.Trim();
		}
		if (item.PoolId is int pid and > 0) {
			string title = !string.IsNullOrWhiteSpace(item.ResolvedPoolTitle)
				? item.ResolvedPoolTitle!.Trim().Replace('_', ' ')
				: $"pool:{pid}";
			return "@" + title;
		}
		string primary = !string.IsNullOrWhiteSpace(item.ResolvedAlias) ? item.ResolvedAlias! : item.Tags;
		return "@" + primary;
	}

	public static string[] GetSearchTokens(SubscriptionItemState item) {
		if (item.PoolId is int pid and > 0) {
			return [$"pool:{pid}"];
		}
		string effective = !string.IsNullOrWhiteSpace(item.ResolvedAlias) ? item.ResolvedAlias! : item.Tags;
		return string.IsNullOrWhiteSpace(effective)
			? []
			: effective.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	public SubscriptionItemState? FindById(string? id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return null;
		}
		lock (syncLock) {
			EnsureLoadedNoLock();
			return state.Items.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
		}
	}

	public SubscriptionItemState? FindByQuery(string? rawTags, int? poolId = null) {
		(_, _, string key) = NormalizeQuery(rawTags, poolId);
		if (key.Length == 0) {
			return null;
		}

		lock (syncLock) {
			EnsureLoadedNoLock();
			return state.Items.FirstOrDefault(x => string.Equals(GetItemKey(x), key, StringComparison.OrdinalIgnoreCase));
		}
	}

	public bool IsSubscribedTag(string? tag) => !string.IsNullOrWhiteSpace(tag) && FindByQuery(tag.Trim(), null) != null;

	public bool IsSubscribedPool(int poolId) => poolId > 0 && FindByQuery(null, poolId) != null;

	public bool IsSubscribedQuery(IEnumerable<string>? tags) {
		if (tags == null) {
			return false;
		}
		string joined = string.Join(' ', tags.Where(static t => !string.IsNullOrWhiteSpace(t)).Select(static t => t.Trim()));
		return joined.Length > 0 && FindByQuery(joined, null) != null;
	}

	public (SubscriptionItemState? Item, bool Added) ToggleTagSubscription(string tag, string? groupName = null) {
		SubscriptionItemState? existing = FindByQuery(tag, null);
		if (existing != null) {
			RemoveSubscriptions([existing.Id]);
			return (null, false);
		}

		SubscriptionItemState? created = SubscribeOrUpdate(tag, null, new SubscriptionUpsertOptions(GroupName: groupName));
		return (created, created != null);
	}

	public (SubscriptionItemState? Item, bool Added) TogglePoolSubscription(int poolId, string? poolTitle = null, string? groupName = null) {
		if (poolId <= 0) {
			return (null, false);
		}
		SubscriptionItemState? existing = FindByQuery(null, poolId);
		if (existing != null) {
			RemoveSubscriptions([existing.Id]);
			return (null, false);
		}

		SubscriptionItemState? created = SubscribeOrUpdate(null, poolId, new SubscriptionUpsertOptions(GroupName: groupName), resolvedPoolTitle: poolTitle);
		return (created, created != null);
	}

	public (SubscriptionItemState? Item, bool Added) ToggleQuerySubscription(IEnumerable<string> tags, string? customTitle = null, string? groupName = null) {
		string joined = string.Join(' ', (tags ?? []).Where(static t => !string.IsNullOrWhiteSpace(t)).Select(static t => t.Trim()));
		if (joined.Length == 0) {
			return (null, false);
		}
		SubscriptionItemState? existing = FindByQuery(joined, null);
		if (existing != null) {
			RemoveSubscriptions([existing.Id]);
			return (null, false);
		}

		SubscriptionItemState? created = SubscribeOrUpdate(joined, null, new SubscriptionUpsertOptions(CustomTitle: customTitle, GroupName: groupName));
		return (created, created != null);
	}

	public SubscriptionItemState? SubscribeOrUpdate(
		string? rawTags,
		int? poolId,
		SubscriptionUpsertOptions options = default,
		string? existingId = null,
		string? resolvedPoolTitle = null) {
		(string normalizedTags, int? normalizedPoolId, string key) = NormalizeQuery(rawTags, poolId);
		if (key.Length == 0) {
			return null;
		}

		List<E621Post>? newlyAutoDownloadUnseen = null;
		SubscriptionItemState targetItem;

		lock (syncLock) {
			EnsureLoadedNoLock();
			SubscriptionItemState? target = !string.IsNullOrWhiteSpace(existingId)
				? state.Items.FirstOrDefault(x => string.Equals(x.Id, existingId, StringComparison.OrdinalIgnoreCase))
				: null;
			target ??= state.Items.FirstOrDefault(x => string.Equals(GetItemKey(x), key, StringComparison.OrdinalIgnoreCase));

			string? cleanGroup = NormalizeGroupName(options.GroupName);
			string? cleanTitle = string.IsNullOrWhiteSpace(options.CustomTitle) ? null : options.CustomTitle.Trim();
			string? cleanFolder = NormalizeCustomSubFolder(options.CustomSubFolder);

			if (target == null) {
				target = new SubscriptionItemState {
					Id = Guid.NewGuid().ToString("N"),
					Tags = normalizedTags,
					PoolId = normalizedPoolId,
					CustomTitle = cleanTitle,
					ResolvedPoolTitle = string.IsNullOrWhiteSpace(resolvedPoolTitle) ? null : resolvedPoolTitle.Trim(),
					GroupName = cleanGroup,
					NotifyOnUpdate = options.NotifyOnUpdate,
					AutoDownload = options.AutoDownload,
					CustomSubFolder = cleanFolder,
					IgnoreBlacklist = options.IgnoreBlacklist,
					IsPaused = options.IsPaused,
					CreatedAt = DateTime.Now,
				};
				state.Items.Add(target);
			} else {
				bool queryChanged = !string.Equals(GetItemKey(target), key, StringComparison.OrdinalIgnoreCase);
				bool turnedOnAutoDownload = !target.AutoDownload && options.AutoDownload;

				target.Tags = normalizedTags;
				target.PoolId = normalizedPoolId;
				target.CustomTitle = cleanTitle;
				if (!string.IsNullOrWhiteSpace(resolvedPoolTitle)) {
					target.ResolvedPoolTitle = resolvedPoolTitle.Trim();
				}
				target.GroupName = cleanGroup;
				target.NotifyOnUpdate = options.NotifyOnUpdate;
				target.AutoDownload = options.AutoDownload;
				target.CustomSubFolder = cleanFolder;
				target.IgnoreBlacklist = options.IgnoreBlacklist;
				target.IsPaused = options.IsPaused;

				if (queryChanged) {
					target.ResolvedAlias = null;
					target.ResolvedPoolTitle = normalizedPoolId.HasValue ? target.ResolvedPoolTitle : null;
					target.IsPoolMissing = false;
					target.BaselinePostId = 0;
					target.ZeroHitStreak = 0;
					target.UnseenPostIds.Clear();
					target.CachedPosts.Clear();
					target.CoverThumbnailUrl = null;
				} else if (turnedOnAutoDownload && target.BaselinePostId > 0 && target.UnseenPostIds.Count > 0) {
					// Per spec: turning AutoDownload ON for an existing baselined subscription downloads ONLY current unseen posts (never historical archive).
					HashSet<int> unseenSet = [.. target.UnseenPostIds];
					newlyAutoDownloadUnseen = target.CachedPosts
						.Where(p => unseenSet.Contains(p.PostId))
						.OrderByDescending(static p => p.PostId)
						.Select(p => DownloadedPostSnapshotMapper.ToRemoteE621Post(p))
						.ToList();
				}
			}

			EnsureGroupExistsNoLock(cleanGroup);
			targetItem = target;
			saveDebounce.Schedule();
		}

		RaiseChanged();
		if (newlyAutoDownloadUnseen is { Count: > 0 }) {
			AutoDownloadUnseenRequested?.Invoke(targetItem, newlyAutoDownloadUnseen);
		}
		return targetItem;
	}

	public int RemoveSubscriptions(IEnumerable<string> ids) {
		HashSet<string> targetIds = new((ids ?? []).Where(static x => !string.IsNullOrWhiteSpace(x)), StringComparer.OrdinalIgnoreCase);
		if (targetIds.Count == 0) {
			return 0;
		}

		int removed;
		lock (syncLock) {
			EnsureLoadedNoLock();
			removed = state.Items.RemoveAll(x => targetIds.Contains(x.Id));
			if (removed > 0) {
				saveDebounce.Schedule();
			}
		}

		if (removed > 0) {
			RaiseChanged();
		}
		return removed;
	}

	public bool EnsureGroup(string groupName) {
		string? clean = NormalizeGroupName(groupName);
		if (clean == null) {
			return false;
		}

		bool added = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			if (!state.Groups.Any(g => string.Equals(g.Name, clean, StringComparison.OrdinalIgnoreCase))) {
				state.Groups.Add(new SubscriptionGroupState { Name = clean });
				added = true;
				saveDebounce.Schedule();
			}
		}

		if (added) {
			RaiseChanged();
		}
		return added;
	}

	public void SetGroupCollapsed(string groupName, bool isCollapsed) {
		string? clean = NormalizeGroupName(groupName);
		if (clean == null) {
			return;
		}

		bool changed = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			SubscriptionGroupState? grp = state.Groups.FirstOrDefault(g => string.Equals(g.Name, clean, StringComparison.OrdinalIgnoreCase));
			if (grp != null && grp.IsCollapsed != isCollapsed) {
				grp.IsCollapsed = isCollapsed;
				changed = true;
				saveDebounce.Schedule();
			}
		}

		if (changed) {
			RaiseChanged();
		}
	}

	public bool RenameGroup(string oldName, string newName) {
		string? cleanOld = NormalizeGroupName(oldName);
		string? cleanNew = NormalizeGroupName(newName);
		if (cleanOld == null || cleanNew == null || string.Equals(cleanOld, cleanNew, StringComparison.Ordinal)) {
			return false;
		}

		bool changed = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			SubscriptionGroupState? oldGroup = state.Groups.FirstOrDefault(g => string.Equals(g.Name, cleanOld, StringComparison.OrdinalIgnoreCase));
			SubscriptionGroupState? existingTarget = state.Groups.FirstOrDefault(g => !ReferenceEquals(g, oldGroup) && string.Equals(g.Name, cleanNew, StringComparison.OrdinalIgnoreCase));

			if (oldGroup != null) {
				if (existingTarget != null) {
					state.Groups.Remove(oldGroup);
				} else {
					oldGroup.Name = cleanNew;
				}
				changed = true;
			} else if (existingTarget == null) {
				state.Groups.Add(new SubscriptionGroupState { Name = cleanNew });
				changed = true;
			}

			foreach (SubscriptionItemState item in state.Items) {
				if (string.Equals(item.GroupName, cleanOld, StringComparison.OrdinalIgnoreCase)) {
					item.GroupName = cleanNew;
					changed = true;
				}
			}

			if (changed) {
				saveDebounce.Schedule();
			}
		}

		if (changed) {
			RaiseChanged();
		}
		return changed;
	}

	public void DeleteGroup(string groupName, bool deleteSubscriptionsInGroup) {
		string? clean = NormalizeGroupName(groupName);
		if (clean == null) {
			return;
		}

		bool changed = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			if (state.Groups.RemoveAll(g => string.Equals(g.Name, clean, StringComparison.OrdinalIgnoreCase)) > 0) {
				changed = true;
			}

			if (deleteSubscriptionsInGroup) {
				if (state.Items.RemoveAll(i => string.Equals(i.GroupName, clean, StringComparison.OrdinalIgnoreCase)) > 0) {
					changed = true;
				}
			} else {
				foreach (SubscriptionItemState item in state.Items) {
					if (string.Equals(item.GroupName, clean, StringComparison.OrdinalIgnoreCase)) {
						item.GroupName = null;
						changed = true;
					}
				}
			}

			if (changed) {
				saveDebounce.Schedule();
			}
		}

		if (changed) {
			RaiseChanged();
		}
	}

	public bool MarkPostSeen(int postId) {
		if (postId <= 0) {
			return false;
		}

		bool changed = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			foreach (SubscriptionItemState item in state.Items) {
				if (item.UnseenPostIds.Remove(postId)) {
					changed = true;
				}
			}
			if (changed) {
				saveDebounce.Schedule();
			}
		}

		if (changed) {
			RaiseChanged();
		}
		return changed;
	}

	public bool MarkSubscriptionRead(string? subscriptionId) {
		if (string.IsNullOrWhiteSpace(subscriptionId)) {
			return false;
		}

		bool changed = false;
		lock (syncLock) {
			EnsureLoadedNoLock();
			SubscriptionItemState? item = state.Items.FirstOrDefault(x => string.Equals(x.Id, subscriptionId, StringComparison.OrdinalIgnoreCase));
			if (item is { UnseenPostIds.Count: > 0 }) {
				item.UnseenPostIds.Clear();
				changed = true;
				saveDebounce.Schedule();
			}
		}

		if (changed) {
			RaiseChanged();
		}
		return changed;
	}

	public int MarkScopeRead(string? groupFilter = null, string? subscriptionIdFilter = null) {
		int cleared = 0;
		lock (syncLock) {
			EnsureLoadedNoLock();
			foreach (SubscriptionItemState item in EnumerateScopedItemsNoLock(groupFilter, subscriptionIdFilter)) {
				if (item.UnseenPostIds.Count > 0) {
					cleared += item.UnseenPostIds.Count;
					item.UnseenPostIds.Clear();
				}
			}
			if (cleared > 0) {
				saveDebounce.Schedule();
			}
		}

		if (cleared > 0) {
			RaiseChanged();
		}
		return cleared;
	}

	/// <summary>
	/// Builds a globally <c>Post.ID</c>-descending deduplicated feed across all subscriptions, a specific 1-level group, or a single subscription.
	/// </summary>
	public E621Post[] BuildTimelinePosts(
		string? groupFilter = null,
		string? subscriptionIdFilter = null,
		bool unseenOnly = false,
		string? searchFilter = null) {
		List<(DownloadedPostSnapshot Snapshot, List<string> Labels, bool IsUnseen)> entries;

		lock (syncLock) {
			EnsureLoadedNoLock();
			Dictionary<int, (DownloadedPostSnapshot Snapshot, List<string> Labels, bool IsUnseen)> byPostId = [];

			foreach (SubscriptionItemState item in EnumerateScopedItemsNoLock(groupFilter, subscriptionIdFilter)) {
				HashSet<int> itemUnseen = item.UnseenPostIds is { Count: > 0 } ? [.. item.UnseenPostIds] : [];
				string label = GetAttributionLabel(item);

				foreach (DownloadedPostSnapshot snap in item.CachedPosts) {
					if (snap.PostId <= 0) {
						continue;
					}
					bool isItemUnseen = itemUnseen.Contains(snap.PostId);
					if (unseenOnly && !isItemUnseen) {
						continue;
					}

					if (byPostId.TryGetValue(snap.PostId, out (DownloadedPostSnapshot Snapshot, List<string> Labels, bool IsUnseen) existing)) {
						if (!existing.Labels.Contains(label, StringComparer.OrdinalIgnoreCase)) {
							existing.Labels.Add(label);
						}
						byPostId[snap.PostId] = (existing.Snapshot, existing.Labels, existing.IsUnseen || isItemUnseen);
					} else {
						byPostId[snap.PostId] = (snap, [label], isItemUnseen);
					}
				}
			}

			entries = [.. byPostId.Values];
		}

		entries.Sort(static (a, b) => b.Snapshot.PostId.CompareTo(a.Snapshot.PostId));

		bool isE926 = ModuleType == ModuleType.E926;
		string trimmedFilter = searchFilter?.Trim() ?? string.Empty;
		bool hasFilter = trimmedFilter.Length > 0;
		string strippedId = trimmedFilter.StartsWith('#') ? trimmedFilter[1..].Trim() : trimmedFilter;

		List<E621Post> result = new(entries.Count);
		foreach ((DownloadedPostSnapshot snap, List<string> labels, bool isUnseen) in entries) {
			string joinedLabels = labels.Count <= 2
				? string.Join(" · ", labels)
				: $"{labels[0]} +{labels.Count - 1}";

			E621Post post = DownloadedPostSnapshotMapper.ToRemoteE621Post(snap, joinedLabels, isUnseen);
			if (isE926 && post.Rating != E621Rating.Safe) {
				continue;
			}

			if (hasFilter) {
				bool idMatch = strippedId.Length > 0 && string.Equals(post.ID.ToString(), strippedId, StringComparison.Ordinal);
				bool labelMatch = joinedLabels.Contains(trimmedFilter, StringComparison.OrdinalIgnoreCase);
				if (!idMatch && !labelMatch) {
					HashSet<string> tagSet = BuildPostTagSet(post);
					if (!TagMatcher.MatchesExpression(tagSet, trimmedFilter, post, post.Rating)) {
						continue;
					}
				}
			}

			result.Add(post);
		}

		return [.. result];
	}

	public IReadOnlyList<(SubscriptionItemState Subscription, E621Post Post)> CollectUnseenPostsForDownload(
		string? groupFilter = null,
		string? subscriptionIdFilter = null) {
		lock (syncLock) {
			EnsureLoadedNoLock();
			List<(SubscriptionItemState Subscription, E621Post Post)> results = [];
			HashSet<int> seenPostIds = [];

			foreach (SubscriptionItemState item in EnumerateScopedItemsNoLock(groupFilter, subscriptionIdFilter)) {
				if (item.UnseenPostIds is not { Count: > 0 }) {
					continue;
				}
				HashSet<int> unseenSet = [.. item.UnseenPostIds];
				foreach (DownloadedPostSnapshot snap in item.CachedPosts) {
					if (snap.PostId > 0 && unseenSet.Contains(snap.PostId) && seenPostIds.Add(snap.PostId)) {
						E621Post post = DownloadedPostSnapshotMapper.ToRemoteE621Post(snap, GetAttributionLabel(item), isUnseen: true);
						if (ModuleType == ModuleType.E926 && post.Rating != E621Rating.Safe) {
							continue;
						}
						results.Add((item, post));
					}
				}
			}

			results.Sort(static (a, b) => b.Post.ID.CompareTo(a.Post.ID));
			return results;
		}
	}

	public int ImportFromBookmarks(IEnumerable<BookmarkNodeState>? roots, string? fallbackGroupName = null) {
		if (roots == null) {
			return 0;
		}

		int added = 0;
		string? cleanFallback = NormalizeGroupName(fallbackGroupName);

		lock (syncLock) {
			EnsureLoadedNoLock();

			void Walk(IEnumerable<BookmarkNodeState> nodes, string? currentTopFolder) {
				foreach (BookmarkNodeState node in nodes) {
					bool isPool = node.PoolId is > 0;
					bool isFolder = !isPool && (node.Tags == null || node.Tags.Length == 0);
					if (isFolder) {
						// Preserve 1-level folder name as GroupName; flatten nested sub-folders into the 1st-level group.
						string? nextGroup = currentTopFolder ?? NormalizeGroupName(node.Name);
						if (node.Children is { Count: > 0 }) {
							Walk(node.Children, nextGroup);
						}
						continue;
					}

					string? rawTags = isPool ? null : string.Join(' ', node.Tags ?? []);
					(string normTags, int? normPool, string key) = NormalizeQuery(rawTags, isPool ? node.PoolId : null);
					if (key.Length == 0) {
						continue;
					}

					if (state.Items.Any(x => string.Equals(GetItemKey(x), key, StringComparison.OrdinalIgnoreCase))) {
						continue;
					}

					string? group = currentTopFolder ?? cleanFallback;
					string? customTitle = !isPool && !string.IsNullOrWhiteSpace(node.Name) && !string.Equals(node.Name.Trim(), normTags, StringComparison.OrdinalIgnoreCase)
						? node.Name.Trim()
						: null;

					SubscriptionItemState created = new() {
						Id = Guid.NewGuid().ToString("N"),
						Tags = normTags,
						PoolId = normPool,
						CustomTitle = customTitle,
						ResolvedPoolTitle = isPool && !string.IsNullOrWhiteSpace(node.Name) ? node.Name.Trim() : null,
						GroupName = group,
						BaselinePostId = Math.Max(0, node.LastSeenMaxPostId ?? 0),
						CreatedAt = DateTime.Now,
					};
					state.Items.Add(created);
					EnsureGroupExistsNoLock(group);
					added++;
				}
			}

			Walk(roots, null);
			if (added > 0) {
				saveDebounce.Schedule();
			}
		}

		if (added > 0) {
			RaiseChanged();
		}
		return added;
	}

	public string FormatBatchText() {
		lock (syncLock) {
			EnsureLoadedNoLock();
			StringBuilder sb = new();

			List<SubscriptionItemState> ungrouped = state.Items
				.Where(static i => string.IsNullOrWhiteSpace(i.GroupName))
				.ToList();
			foreach (SubscriptionItemState item in ungrouped) {
				sb.AppendLine(item.Tags);
			}

			List<string> groupNames = state.Groups
				.Select(static g => g.Name)
				.Concat(state.Items.Select(static i => i.GroupName).Where(static g => !string.IsNullOrWhiteSpace(g)).Select(static g => g!))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();

			foreach (string group in groupNames) {
				List<SubscriptionItemState> groupItems = state.Items
					.Where(i => string.Equals(i.GroupName, group, StringComparison.OrdinalIgnoreCase))
					.ToList();
				if (groupItems.Count == 0) {
					continue;
				}
				if (sb.Length > 0) {
					sb.AppendLine();
				}
				sb.Append('[').Append(group).AppendLine("]");
				foreach (SubscriptionItemState item in groupItems) {
					sb.AppendLine(item.Tags);
				}
			}

			return sb.ToString().TrimEnd();
		}
	}

	public SubscriptionBatchImportResult ApplyBatchText(string? text, bool replaceMissing) {
		List<(string RawTags, string? GroupName)> parsedLines = [];
		HashSet<string> declaredGroups = new(StringComparer.OrdinalIgnoreCase);
		string? activeGroup = null;

		if (!string.IsNullOrWhiteSpace(text)) {
			foreach (string rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
				if (rawLine.Length == 0 || rawLine.StartsWith('#') || rawLine.StartsWith("//", StringComparison.Ordinal)) {
					continue;
				}
				if (rawLine.Length >= 3 && rawLine[0] == '[' && rawLine[^1] == ']') {
					activeGroup = NormalizeGroupName(rawLine[1..^1]);
					if (activeGroup != null) {
						declaredGroups.Add(activeGroup);
					}
					continue;
				}
				parsedLines.Add((rawLine, activeGroup));
			}
		}

		int added = 0;
		int updated = 0;
		int removed = 0;

		lock (syncLock) {
			EnsureLoadedNoLock();
			HashSet<string> seenKeys = new(StringComparer.OrdinalIgnoreCase);

			foreach (string grp in declaredGroups) {
				EnsureGroupExistsNoLock(grp);
			}

			foreach ((string rawQuery, string? grp) in parsedLines) {
				(string normTags, int? normPool, string key) = NormalizeQuery(rawQuery, null);
				if (key.Length == 0 || !seenKeys.Add(key)) {
					continue;
				}

				SubscriptionItemState? existing = state.Items.FirstOrDefault(x => string.Equals(GetItemKey(x), key, StringComparison.OrdinalIgnoreCase));
				if (existing == null) {
					state.Items.Add(new SubscriptionItemState {
						Id = Guid.NewGuid().ToString("N"),
						Tags = normTags,
						PoolId = normPool,
						GroupName = grp,
						CreatedAt = DateTime.Now,
					});
					EnsureGroupExistsNoLock(grp);
					added++;
				} else if (!string.Equals(existing.GroupName ?? string.Empty, grp ?? string.Empty, StringComparison.Ordinal)) {
					existing.GroupName = grp;
					EnsureGroupExistsNoLock(grp);
					updated++;
				}
			}

			if (replaceMissing) {
				removed = state.Items.RemoveAll(x => !seenKeys.Contains(GetItemKey(x)));
			}

			if (added > 0 || updated > 0 || removed > 0) {
				saveDebounce.Schedule();
			}
		}

		if (added > 0 || updated > 0 || removed > 0) {
			RaiseChanged();
		}
		return new SubscriptionBatchImportResult(added, updated, removed);
	}

	internal void ApplySyncMutation(Action<ModuleSubscriptionsState> mutate) {
		ArgumentNullException.ThrowIfNull(mutate);
		lock (syncLock) {
			EnsureLoadedNoLock();
			mutate(state);
			saveDebounce.Schedule();
		}
		RaiseChanged();
	}

	internal static HashSet<string> BuildPostTagSet(E621Post post) {
		HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
		Tags? t = post.Tags;
		if (t == null) {
			return set;
		}
		AddRange(set, t.Artist);
		AddRange(set, t.Director);
		AddRange(set, t.Contributor);
		AddRange(set, t.Copyright);
		AddRange(set, t.Franchise);
		AddRange(set, t.Character);
		AddRange(set, t.Species);
		AddRange(set, t.Lore);
		AddRange(set, t.General);
		AddRange(set, t.Meta);
		return set;
	}

	private static void AddRange(HashSet<string> target, List<string>? source) {
		if (source == null) {
			return;
		}
		foreach (string item in source) {
			if (!string.IsNullOrWhiteSpace(item)) {
				target.Add(item.Trim());
			}
		}
	}

	private IEnumerable<SubscriptionItemState> EnumerateScopedItemsNoLock(string? groupFilter, string? subscriptionIdFilter) {
		if (!string.IsNullOrWhiteSpace(subscriptionIdFilter)) {
			return state.Items.Where(x => string.Equals(x.Id, subscriptionIdFilter, StringComparison.OrdinalIgnoreCase));
		}
		if (groupFilter != null) {
			if (groupFilter.Length == 0) {
				return state.Items.Where(static x => string.IsNullOrWhiteSpace(x.GroupName));
			}
			return state.Items.Where(x => string.Equals(x.GroupName, groupFilter, StringComparison.OrdinalIgnoreCase));
		}
		return state.Items;
	}

	private static string GetItemKey(SubscriptionItemState item) {
		(_, _, string key) = NormalizeQuery(item.Tags, item.PoolId);
		return key;
	}

	private static void NormalizeItemInPlace(SubscriptionItemState item) {
		if (string.IsNullOrWhiteSpace(item.Id)) {
			item.Id = Guid.NewGuid().ToString("N");
		}
		(string normTags, int? normPool, _) = NormalizeQuery(item.Tags, item.PoolId);
		item.Tags = normTags;
		item.PoolId = normPool;
		item.GroupName = NormalizeGroupName(item.GroupName);
		item.CustomSubFolder = NormalizeCustomSubFolder(item.CustomSubFolder);
		item.UnseenPostIds ??= [];
		item.CachedPosts ??= [];
	}

	private void EnsureGroupsCoverAssignedNamesNoLock(ModuleSubscriptionsState targetState) {
		foreach (SubscriptionItemState item in targetState.Items) {
			if (!string.IsNullOrWhiteSpace(item.GroupName)
				&& !targetState.Groups.Any(g => string.Equals(g.Name, item.GroupName, StringComparison.OrdinalIgnoreCase))) {
				targetState.Groups.Add(new SubscriptionGroupState { Name = item.GroupName! });
			}
		}
	}

	private void EnsureGroupExistsNoLock(string? groupName) {
		if (string.IsNullOrWhiteSpace(groupName)) {
			return;
		}
		if (!state.Groups.Any(g => string.Equals(g.Name, groupName, StringComparison.OrdinalIgnoreCase))) {
			state.Groups.Add(new SubscriptionGroupState { Name = groupName });
		}
	}

	private static string? NormalizeGroupName(string? raw) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return null;
		}
		// Enforce 1-level flat group name (replace path separators with middle dot).
		string cleaned = raw.Trim().Replace('/', '·').Replace('\\', '·').Trim();
		return cleaned.Length == 0 ? null : cleaned;
	}

	public static string? NormalizeCustomSubFolder(string? raw) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return null;
		}

		string[] parts = raw.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(YiffBrowser.BaseFramework.Utilities.NameTemplateHandler.SanitizePathSegment)
			.Where(static s => !string.IsNullOrWhiteSpace(s) && s is not "." and not "..")
			.ToArray();
		return parts.Length == 0 ? null : string.Join(System.IO.Path.DirectorySeparatorChar, parts);
	}

	private void RaiseChanged() {
		EventHandler? handler = Changed;
		if (handler == null) {
			return;
		}
		foreach (Delegate sub in handler.GetInvocationList()) {
			try {
				((EventHandler)sub).Invoke(this, EventArgs.Empty);
			} catch {
			}
		}
	}
}
