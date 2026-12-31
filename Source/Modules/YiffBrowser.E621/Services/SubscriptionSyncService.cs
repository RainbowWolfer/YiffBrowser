using RW.Base.WPF.Extensions;
using System.Collections.Concurrent;
using System.Windows;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

internal interface ISubscriptionSyncBackend {
	Task<E621Post[]> FetchPostsByTagsAsync(string[] tags, int limit, CancellationToken token);
	Task<E621Post[]> FetchPostsByIdsAsync(IReadOnlyList<int> ids, CancellationToken token);
	Task<(E621Pool? Pool, bool IsNotFound)> TryGetPoolAsync(int poolId, CancellationToken token);
	Task<string?> ResolveActiveTagAliasAsync(string antecedentTag, CancellationToken token);
}

internal sealed class E621ApiSubscriptionSyncBackend(ModuleType moduleType) : ISubscriptionSyncBackend {
	private readonly E621API api = E621API.GetAPI(moduleType);

	public async Task<E621Post[]> FetchPostsByTagsAsync(string[] tags, int limit, CancellationToken token) =>
		await api.GetPostsByTagsAsync(new E621PostParameters {
			Page = 1,
			PageLimit = limit,
			Tags = tags,
		}, token).ConfigureAwait(false);

	public async Task<E621Post[]> FetchPostsByIdsAsync(IReadOnlyList<int> ids, CancellationToken token) =>
		await api.GetPostsByIdsAsync(ids, token).ConfigureAwait(false);

	public async Task<(E621Pool? Pool, bool IsNotFound)> TryGetPoolAsync(int poolId, CancellationToken token) =>
		await api.TryGetPoolAsync(poolId, token).ConfigureAwait(false);

	public async Task<string?> ResolveActiveTagAliasAsync(string antecedentTag, CancellationToken token) =>
		await api.GetActiveTagAliasAsync(antecedentTag, token).ConfigureAwait(false);
}

internal readonly record struct SubscriptionSyncProgress(
	int CompletedSteps,
	int TotalSteps,
	string StatusText
);

internal readonly record struct SubscriptionSyncSummary(
	int CheckedSubscriptions,
	int UpdatedSubscriptions,
	int NewUnseenPosts,
	int NotifySubscriptionsUpdated,
	int NotifyNewPosts,
	int AutoDownloadedPosts,
	int HealedAliases,
	IReadOnlyList<(SubscriptionItemState Subscription, E621Post Post)> AutoDownloadQueue
);

internal static class SubscriptionSyncEngine {
	public const int MaxOrBatchTags = 40;
	public const int OrBatchFetchLimit = 100;
	public const int IndividualQueryFetchLimit = 24;

	public static async Task<SubscriptionSyncSummary> RunSyncPassAsync(
		SubscriptionService service,
		ISubscriptionSyncBackend backend,
		Func<E621Post, bool>? isBlockedOrHidden = null,
		IReadOnlyCollection<string>? targetSubscriptionIds = null,
		IProgress<SubscriptionSyncProgress>? progress = null,
		CancellationToken token = default) {
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(backend);

		HashSet<string>? filterIds = targetSubscriptionIds is { Count: > 0 }
			? new HashSet<string>(targetSubscriptionIds, StringComparer.OrdinalIgnoreCase)
			: null;

		List<SubscriptionItemState> activeItems = service.GetItemsSnapshot()
			.Where(i => !i.IsPaused && (filterIds == null || filterIds.Contains(i.Id)))
			.ToList();
		if (activeItems.Count == 0) {
			return new SubscriptionSyncSummary(0, 0, 0, 0, 0, 0, 0, []);
		}

		bool isE926Sfw = service.ModuleType == ModuleType.E926;

		List<(SubscriptionItemState Item, string EffectiveTag)> singleTagItems = [];
		List<SubscriptionItemState> poolItems = [];
		List<SubscriptionItemState> complexQueryItems = [];

		foreach (SubscriptionItemState item in activeItems) {
			if (item.PoolId is > 0) {
				poolItems.Add(item);
			} else if (SubscriptionService.IsBatchableSingleTag(item, out string singleTag)) {
				singleTagItems.Add((item, singleTag));
			} else {
				complexQueryItems.Add(item);
			}
		}

		int batchCount = (int)Math.Ceiling(singleTagItems.Count / (double)MaxOrBatchTags);
		int totalSteps = Math.Max(1, batchCount + poolItems.Count + complexQueryItems.Count);
		int completedSteps = 0;

		ConcurrentDictionary<string, FetchedItemOutcome> outcomes = new(StringComparer.OrdinalIgnoreCase);

		void ReportStep(string label) {
			int step = Interlocked.Increment(ref completedSteps);
			progress?.Report(new SubscriptionSyncProgress(Math.Min(step, totalSteps), totalSteps, label));
		}

		// 1. 40-in-1 ~tag OR batches for single-tag subscriptions.
		for (int i = 0; i < singleTagItems.Count; i += MaxOrBatchTags) {
			token.ThrowIfCancellationRequested();
			(SubscriptionItemState Item, string EffectiveTag)[] chunk = singleTagItems.Skip(i).Take(MaxOrBatchTags).ToArray();
			string[] distinctOrQuery = chunk
				.Select(static x => "~" + x.EffectiveTag)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();

			E621Post[] batchPosts = await backend.FetchPostsByTagsAsync(distinctOrQuery, OrBatchFetchLimit, token).ConfigureAwait(false);
			(E621Post Post, HashSet<string> TagSet)[] indexedBatch = batchPosts
				.Where(static p => p is { ID: > 0 })
				.OrderByDescending(static p => p.ID)
				.Select(static p => (p, SubscriptionService.BuildPostTagSet(p)))
				.ToArray();

			int batchMinId = indexedBatch.Length > 0 ? indexedBatch[^1].Post.ID : 0;
			bool batchHitCeiling = batchPosts.Length >= OrBatchFetchLimit;

			foreach ((SubscriptionItemState item, string effectiveTag) in chunk) {
				token.ThrowIfCancellationRequested();
				List<E621Post> matched = [];
				foreach ((E621Post post, HashSet<string> tagSet) in indexedBatch) {
					if (tagSet.Contains(effectiveTag)) {
						matched.Add(post);
					}
				}

				string? healedAlias = null;
				bool resetZeroStreak = matched.Count > 0;
				int nextZeroStreak = matched.Count > 0 ? 0 : item.ZeroHitStreak + 1;

				// Alias self-healing & fast-moving batch starvation protection:
				// If a tag returned 0 hits in a multi-tag batch, check alias on streak >= 2 (or initial baseline == 0),
				// and if batch hit the 100-post ceiling while baseline is uninitialized or older than batchMinId, run a lightweight direct query.
				if (matched.Count == 0 && chunk.Length > 1) {
					bool shouldCheckAlias = string.IsNullOrWhiteSpace(item.ResolvedAlias) && (item.BaselinePostId <= 0 || nextZeroStreak >= 2);
					if (shouldCheckAlias) {
						string? consequent = await backend.ResolveActiveTagAliasAsync(item.Tags, token).ConfigureAwait(false);
						if (!string.IsNullOrWhiteSpace(consequent) && !string.Equals(consequent, effectiveTag, StringComparison.OrdinalIgnoreCase)) {
							healedAlias = consequent;
							E621Post[] aliasPosts = await backend.FetchPostsByTagsAsync([consequent], IndividualQueryFetchLimit, token).ConfigureAwait(false);
							matched.AddRange(aliasPosts.Where(static p => p is { ID: > 0 }));
							resetZeroStreak = true;
							nextZeroStreak = 0;
						}
					}

					bool mayBeStarvedByLoudPeers = item.BaselinePostId <= 0
						|| (batchHitCeiling && batchMinId > item.BaselinePostId);
					if (matched.Count == 0 && mayBeStarvedByLoudPeers) {
						string queryTag = healedAlias ?? effectiveTag;
						E621Post[] directPosts = await backend.FetchPostsByTagsAsync([queryTag], IndividualQueryFetchLimit, token).ConfigureAwait(false);
						matched.AddRange(directPosts.Where(static p => p is { ID: > 0 }));
						if (matched.Count > 0) {
							resetZeroStreak = true;
							nextZeroStreak = 0;
						}
					}
				} else if (matched.Count == 0 && chunk.Length == 1 && string.IsNullOrWhiteSpace(item.ResolvedAlias) && (item.BaselinePostId <= 0 || nextZeroStreak >= 2)) {
					string? consequent = await backend.ResolveActiveTagAliasAsync(item.Tags, token).ConfigureAwait(false);
					if (!string.IsNullOrWhiteSpace(consequent) && !string.Equals(consequent, effectiveTag, StringComparison.OrdinalIgnoreCase)) {
						healedAlias = consequent;
						E621Post[] aliasPosts = await backend.FetchPostsByTagsAsync([consequent], IndividualQueryFetchLimit, token).ConfigureAwait(false);
						matched.AddRange(aliasPosts.Where(static p => p is { ID: > 0 }));
						resetZeroStreak = true;
						nextZeroStreak = 0;
					}
				}

				outcomes[item.Id] = new FetchedItemOutcome(
					Posts: matched,
					HealedAlias: healedAlias,
					ResolvedPoolTitle: null,
					PoolNotFound: false,
					NextZeroStreak: resetZeroStreak ? 0 : nextZeroStreak);
			}

			ReportStep(distinctOrQuery.Length == 1 ? distinctOrQuery[0] : $"Batch ({chunk.Length})");
		}

		// 2. Pool subscriptions (auto-sync pool display title + ordered post IDs).
		using SemaphoreSlim gate = new(2, 2);
		List<Task> individualTasks = [];

		foreach (SubscriptionItemState poolItem in poolItems) {
			individualTasks.Add(Task.Run(async () => {
				await gate.WaitAsync(token).ConfigureAwait(false);
				try {
					token.ThrowIfCancellationRequested();
					int poolId = poolItem.PoolId ?? 0;
					(E621Pool? pool, bool notFound) = await backend.TryGetPoolAsync(poolId, token).ConfigureAwait(false);
					if (notFound || pool == null) {
						outcomes[poolItem.Id] = new FetchedItemOutcome([], null, null, PoolNotFound: notFound, NextZeroStreak: 0);
						return;
					}

					List<int> allPoolIds = (pool.PostIDs ?? []).Where(static id => id > 0).ToList();
					List<int> targetFetchIds;
					if (poolItem.BaselinePostId <= 0) {
						// Initial baseline: fetch up to latest 16 posts by ID descending for cover & initial timeline preview.
						targetFetchIds = allPoolIds
							.OrderByDescending(static id => id)
							.Take(16)
							.ToList();
					} else {
						List<int> newerIds = allPoolIds.Where(id => id > poolItem.BaselinePostId).OrderByDescending(static id => id).Take(75).ToList();
						if (newerIds.Count == 0 && poolItem.CachedPosts.Count == 0) {
							targetFetchIds = allPoolIds.OrderByDescending(static id => id).Take(12).ToList();
						} else {
							targetFetchIds = newerIds;
						}
					}

					E621Post[] fetched = targetFetchIds.Count > 0
						? await backend.FetchPostsByIdsAsync(targetFetchIds, token).ConfigureAwait(false)
						: [];
					outcomes[poolItem.Id] = new FetchedItemOutcome(
						Posts: fetched,
						HealedAlias: null,
						ResolvedPoolTitle: pool.Name,
						PoolNotFound: false,
						NextZeroStreak: 0,
						ExplicitRawMaxId: allPoolIds.Count > 0 ? allPoolIds.Max() : 0);
				} finally {
					ReportStep(SubscriptionService.GetDisplayTitle(poolItem));
					gate.Release();
				}
			}, token));
		}

		// 3. Multi-tag / meta-tag query subscriptions.
		foreach (SubscriptionItemState queryItem in complexQueryItems) {
			individualTasks.Add(Task.Run(async () => {
				await gate.WaitAsync(token).ConfigureAwait(false);
				try {
					token.ThrowIfCancellationRequested();
					string[] tokens = SubscriptionService.GetSearchTokens(queryItem);
					if (tokens.Length == 0) {
						return;
					}
					E621Post[] posts = await backend.FetchPostsByTagsAsync(tokens, IndividualQueryFetchLimit, token).ConfigureAwait(false);
					outcomes[queryItem.Id] = new FetchedItemOutcome(
						Posts: posts,
						HealedAlias: null,
						ResolvedPoolTitle: null,
						PoolNotFound: false,
						NextZeroStreak: 0);
				} finally {
					ReportStep(SubscriptionService.GetDisplayTitle(queryItem));
					gate.Release();
				}
			}, token));
		}

		await Task.WhenAll(individualTasks).ConfigureAwait(false);
		token.ThrowIfCancellationRequested();

		// 4. Commit mutations atomically, compute unseen deltas, and build Auto-Download queue.
		int checkedCount = 0;
		int updatedSubscriptions = 0;
		int totalNewUnseen = 0;
		int notifyUpdatedSubs = 0;
		int notifyNewPosts = 0;
		int healedAliasesCount = 0;
		List<(SubscriptionItemState Subscription, E621Post Post)> autoDownloadQueue = [];
		HashSet<int> queuedDownloadPostIds = [];
		DateTime now = DateTime.Now;

		service.ApplySyncMutation(moduleState => {
			Dictionary<string, SubscriptionItemState> byId = moduleState.Items.ToDictionary(static x => x.Id, StringComparer.OrdinalIgnoreCase);

			foreach ((string itemId, FetchedItemOutcome outcome) in outcomes) {
				if (!byId.TryGetValue(itemId, out SubscriptionItemState? item)) {
					continue;
				}

				checkedCount++;
				item.LastCheckedAt = now;
				item.ZeroHitStreak = outcome.NextZeroStreak;

				if (!string.IsNullOrWhiteSpace(outcome.HealedAlias)
					&& !string.Equals(item.ResolvedAlias, outcome.HealedAlias, StringComparison.OrdinalIgnoreCase)) {
					item.ResolvedAlias = outcome.HealedAlias;
					healedAliasesCount++;
				}

				if (!string.IsNullOrWhiteSpace(outcome.ResolvedPoolTitle)) {
					item.ResolvedPoolTitle = outcome.ResolvedPoolTitle;
					item.IsPoolMissing = false;
				} else if (outcome.PoolNotFound) {
					item.IsPoolMissing = true;
					item.IsPaused = true;
					continue;
				}

				List<E621Post> orderedRaw = outcome.Posts
					.Where(static p => p is { ID: > 0 })
					.GroupBy(static p => p.ID)
					.Select(static g => g.First())
					.OrderByDescending(static p => p.ID)
					.ToList();

				int rawMaxId = Math.Max(
					outcome.ExplicitRawMaxId,
					orderedRaw.Count > 0 ? orderedRaw[0].ID : 0);

				List<E621Post> allowedPosts = orderedRaw
					.Where(p => IsPostAllowedForSubscription(p, item, isE926Sfw, isBlockedOrHidden))
					.ToList();

				bool wasUninitializedBaseline = item.BaselinePostId <= 0;
				int previousBaseline = item.BaselinePostId;
				if (rawMaxId > item.BaselinePostId) {
					item.BaselinePostId = rawMaxId;
				}

				// Refresh cached timeline snapshots & cover image from visible posts.
				MergeCachedSnapshots(item, allowedPosts);

				if (wasUninitializedBaseline) {
					// Anti-flood rule: initial baseline populates timeline preview & cover,
					// but marks 0 unseen posts and queues 0 historical Auto-Download files.
					continue;
				}

				List<E621Post> newlyArrivedAllowed = allowedPosts
					.Where(p => p.ID > previousBaseline)
					.OrderByDescending(static p => p.ID)
					.ToList();

				if (newlyArrivedAllowed.Count == 0) {
					continue;
				}

				HashSet<int> existingUnseen = [.. item.UnseenPostIds];
				int addedUnseenForThisItem = 0;
				List<int> prepended = [];

				foreach (E621Post post in newlyArrivedAllowed) {
					if (existingUnseen.Add(post.ID)) {
						prepended.Add(post.ID);
						addedUnseenForThisItem++;
					}
					if (item.AutoDownload && queuedDownloadPostIds.Add(post.ID)) {
						autoDownloadQueue.Add((item, post));
					}
				}

				if (addedUnseenForThisItem > 0) {
					prepended.AddRange(item.UnseenPostIds);
					item.UnseenPostIds = prepended
						.Distinct()
						.OrderByDescending(static id => id)
						.Take(SubscriptionService.MaxUnseenIdsPerItem)
						.ToList();
					item.LastUpdatedAt = now;

					updatedSubscriptions++;
					totalNewUnseen += addedUnseenForThisItem;
					if (item.NotifyOnUpdate) {
						notifyUpdatedSubs++;
						notifyNewPosts += addedUnseenForThisItem;
					}
				}
			}
		});

		return new SubscriptionSyncSummary(
			CheckedSubscriptions: checkedCount,
			UpdatedSubscriptions: updatedSubscriptions,
			NewUnseenPosts: totalNewUnseen,
			NotifySubscriptionsUpdated: notifyUpdatedSubs,
			NotifyNewPosts: notifyNewPosts,
			AutoDownloadedPosts: autoDownloadQueue.Count,
			HealedAliases: healedAliasesCount,
			AutoDownloadQueue: autoDownloadQueue);
	}

	private static bool IsPostAllowedForSubscription(
		E621Post post,
		SubscriptionItemState item,
		bool isE926Sfw,
		Func<E621Post, bool>? isBlockedOrHidden) {
		if (isE926Sfw && post.Rating != E621Rating.Safe) {
			return false;
		}
		if (!item.IgnoreBlacklist && isBlockedOrHidden != null && isBlockedOrHidden(post)) {
			return false;
		}
		return true;
	}

	private static void MergeCachedSnapshots(SubscriptionItemState item, IReadOnlyList<E621Post> allowedPosts) {
		if (allowedPosts.Count == 0) {
			return;
		}

		Dictionary<int, DownloadedPostSnapshot> merged = [];
		foreach (E621Post post in allowedPosts) {
			if (post.ID > 0) {
				merged[post.ID] = DownloadedPostSnapshotMapper.ToSnapshot(post);
			}
		}
		foreach (DownloadedPostSnapshot oldSnap in item.CachedPosts) {
			if (oldSnap.PostId > 0 && !merged.ContainsKey(oldSnap.PostId)) {
				merged[oldSnap.PostId] = oldSnap;
			}
		}

		item.CachedPosts = merged.Values
			.OrderByDescending(static s => s.PostId)
			.Take(SubscriptionService.MaxCachedPostsPerItem)
			.ToList();

		DownloadedPostSnapshot? top = item.CachedPosts.FirstOrDefault();
		string? cover = top?.RemotePreviewUrl ?? top?.RemoteSampleUrl ?? top?.RemoteFileUrl;
		if (!string.IsNullOrWhiteSpace(cover)) {
			item.CoverThumbnailUrl = cover;
		}
	}

	private sealed record FetchedItemOutcome(
		IReadOnlyList<E621Post> Posts,
		string? HealedAlias,
		string? ResolvedPoolTitle,
		bool PoolNotFound,
		int NextZeroStreak,
		int ExplicitRawMaxId = 0
	);
}

internal sealed class SubscriptionSyncService {
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(SubscriptionSyncService));
	private static readonly ConcurrentDictionary<ModuleType, SubscriptionSyncService> Services = new();

	public static SubscriptionSyncService Get(ModuleType moduleType) =>
		Services.GetOrAdd(moduleType, static type => new SubscriptionSyncService(type));

	private readonly object timerLock = new();
	private readonly SemaphoreSlim syncGate = new(1, 1);
	private readonly SubscriptionService subscriptionService;
	private CancellationTokenSource? activeSyncCts;
	private CancellationTokenSource? backgroundLoopCts;
	private bool monitorStarted;

	private SubscriptionSyncService(ModuleType moduleType) {
		ModuleType = moduleType;
		subscriptionService = SubscriptionService.Get(moduleType);
		subscriptionService.AutoDownloadUnseenRequested += OnAutoDownloadUnseenRequested;
		AppSettingsChangedEvent.GlobalChanged += OnGlobalSettingsChanged;
	}

	public ModuleType ModuleType { get; }

	public bool IsSyncing { get; private set; }

	public int CompletedSteps { get; private set; }

	public int TotalSteps { get; private set; }

	public string StatusText { get; private set; } = string.Empty;

	public event EventHandler? SyncStateChanged;

	public event Action<string>? ToastNotificationRequested;

	public void EnsureBackgroundMonitorStarted() {
		lock (timerLock) {
			if (monitorStarted || ModuleType.IsRetired()) {
				return;
			}
			monitorStarted = true;
			RestartPeriodicLoopNoLock(includeStartupDelayCheck: true);
		}
	}

	private void OnGlobalSettingsChanged(object? sender, AppSettingsChangedEventArgs e) {
		lock (timerLock) {
			if (!monitorStarted) {
				return;
			}
			RestartPeriodicLoopNoLock(includeStartupDelayCheck: false);
		}
	}

	private void RestartPeriodicLoopNoLock(bool includeStartupDelayCheck) {
		if (backgroundLoopCts is { } oldCts) {
			backgroundLoopCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}

		SubscriptionSyncInterval interval = AppSettingsService.Instance?.Model?.SubscriptionSyncInterval ?? SubscriptionSyncInterval.Every60Minutes;
		if (interval == SubscriptionSyncInterval.ManualOnly) {
			return;
		}

		CancellationTokenSource loopCts = new();
		backgroundLoopCts = loopCts;
		CancellationToken token = loopCts.Token;

		_ = Task.Run(async () => {
			try {
				if (includeStartupDelayCheck) {
					await Task.Delay(TimeSpan.FromSeconds(8), token).ConfigureAwait(false);
					if (!token.IsCancellationRequested && subscriptionService.TotalCount > 0) {
						_ = await CheckNowAsync(isManualUserTrigger: false, externalToken: token).ConfigureAwait(false);
					}
				}

				while (!token.IsCancellationRequested) {
					SubscriptionSyncInterval current = AppSettingsService.Instance?.Model?.SubscriptionSyncInterval ?? SubscriptionSyncInterval.Every60Minutes;
					int minutes = Math.Max(1, (int)current);
					if (current == SubscriptionSyncInterval.ManualOnly) {
						break;
					}

					await Task.Delay(TimeSpan.FromMinutes(minutes), token).ConfigureAwait(false);
					if (!token.IsCancellationRequested && subscriptionService.TotalCount > 0) {
						_ = await CheckNowAsync(isManualUserTrigger: false, externalToken: token).ConfigureAwait(false);
					}
				}
			} catch (OperationCanceledException) {
			} catch (Exception ex) {
				Log.Warn(ex, "Subscription background monitor loop faulted for {Module}", ModuleType);
			}
		}, token);
	}

	public void CancelActiveSync() {
		if (activeSyncCts is { } cts) {
			try {
				cts.Cancel();
			} catch {
			}
		}
	}

	public async Task<SubscriptionSyncSummary?> CheckNowAsync(
		bool isManualUserTrigger,
		IReadOnlyCollection<string>? targetSubscriptionIds = null,
		CancellationToken externalToken = default) {
		if (!await syncGate.WaitAsync(0, externalToken).ConfigureAwait(false)) {
			return null;
		}

		CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
		activeSyncCts = linkedCts;
		IsSyncing = true;
		CompletedSteps = 0;
		TotalSteps = 1;
		StatusText = LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_SyncStarting);
		RaiseSyncStateChanged();

		try {
			TagListsService? tagLists = TagListsService.TryGet(ModuleType);
			HiddenPostsService? hiddenPosts = HiddenPostsService.TryGet(ModuleType);

			bool IsBlockedOrHidden(E621Post post) {
				if (hiddenPosts?.IsHidden(post.ID) == true) {
					return true;
				}
				return tagLists?.Evaluate(post).IsBlacklisted == true;
			}

			Progress<SubscriptionSyncProgress> progress = new(p => {
				if (!ReferenceEquals(activeSyncCts, linkedCts)) {
					return;
				}
				CompletedSteps = p.CompletedSteps;
				TotalSteps = p.TotalSteps;
				StatusText = p.StatusText;
				RaiseSyncStateChanged();
			});

			// Intentionally runs WITHOUT NetCode.UseHighPriority so user foreground requests preempt immediately.
			SubscriptionSyncSummary summary = await SubscriptionSyncEngine.RunSyncPassAsync(
				subscriptionService,
				new E621ApiSubscriptionSyncBackend(ModuleType),
				IsBlockedOrHidden,
				targetSubscriptionIds,
				progress,
				linkedCts.Token).ConfigureAwait(false);

			int queuedDownloads = EnqueueSubscriptionDownloads(summary.AutoDownloadQueue);

			LocalizationService loc = LocalizationService.Instance;
			if (isManualUserTrigger) {
				string manualToast = summary.NewUnseenPosts > 0
					? (queuedDownloads > 0
						? loc.Format(LocKeys.E621_Subscriptions_SyncFoundAndDownloadedToastFormat, summary.NewUnseenPosts, summary.UpdatedSubscriptions, queuedDownloads)
						: loc.Format(LocKeys.E621_Subscriptions_SyncFoundToastFormat, summary.NewUnseenPosts, summary.UpdatedSubscriptions))
					: loc.Format(LocKeys.E621_Subscriptions_SyncNoNewToastFormat, Math.Max(1, summary.CheckedSubscriptions));
				RaiseToast(manualToast);
			} else if (summary.NotifyNewPosts > 0 || queuedDownloads > 0) {
				string bgToast = queuedDownloads > 0 && summary.NotifyNewPosts > 0
					? loc.Format(LocKeys.E621_Subscriptions_BackgroundNotifyAndDownloadToastFormat, summary.NotifyNewPosts, queuedDownloads)
					: queuedDownloads > 0
						? loc.Format(LocKeys.E621_Subscriptions_BackgroundAutoDownloadToastFormat, queuedDownloads)
						: loc.Format(LocKeys.E621_Subscriptions_BackgroundNotifyToastFormat, summary.NotifyNewPosts, summary.NotifySubscriptionsUpdated);
				RaiseToast(bgToast);
			}

			return summary;
		} catch (OperationCanceledException) {
			return null;
		} catch (Exception ex) {
			Log.Warn(ex, "Subscription sync check failed for {Module}", ModuleType);
			if (isManualUserTrigger) {
				RaiseToast(LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_SyncFailedToast));
			}
			return null;
		} finally {
			if (ReferenceEquals(activeSyncCts, linkedCts)) {
				activeSyncCts = null;
			}
			linkedCts.Dispose();
			IsSyncing = false;
			CompletedSteps = 0;
			TotalSteps = 0;
			StatusText = string.Empty;
			syncGate.Release();
			RaiseSyncStateChanged();
		}
	}

	public int EnqueueSubscriptionDownloads(IReadOnlyList<(SubscriptionItemState Subscription, E621Post Post)> items) {
		if (items == null || items.Count == 0 || IoC.Container == null) {
			return 0;
		}

		AppSettingsModel? settings = AppSettingsService.Instance?.Model;
		string? downloadRoot = settings?.DownloadFolderPath;
		if (settings == null || string.IsNullOrWhiteSpace(downloadRoot)) {
			return 0;
		}

		IDownloadService downloadService = IoC.GetService<IDownloadService>();
		IDownloadIndexService indexService = IoC.GetService<IDownloadIndexService>();
		string siteHost = E621API.GetHost(ModuleType);

		List<E621PostDownloadable> queue = [];
		foreach ((SubscriptionItemState sub, E621Post post) in items) {
			if (post.ID <= 0 || indexService.IsDownloaded(siteHost, post.ID.ToString())) {
				continue;
			}

			string? subDir = !string.IsNullOrWhiteSpace(sub.CustomSubFolder)
				? SubscriptionService.NormalizeCustomSubFolder(sub.CustomSubFolder)
				: DownloadGroupingHelper.ResolveSubDirectory(settings, SubscriptionService.GetSearchTokens(sub), post);

			E621PostDownloadable downloadable = new(post, siteHost, subDir);
			if (downloadable.CanDownload) {
				queue.Add(downloadable);
			}
		}

		if (queue.Count == 0) {
			return 0;
		}

		void StartOnUi() => downloadService.StartDownloads(queue, downloadRoot);
		if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(StartOnUi);
		} else {
			StartOnUi();
		}
		return queue.Count;
	}

	private void OnAutoDownloadUnseenRequested(SubscriptionItemState subscription, IReadOnlyList<E621Post> unseenPosts) {
		List<(SubscriptionItemState, E621Post)> pairs = unseenPosts.Select(p => (subscription, p)).ToList();
		int queued = EnqueueSubscriptionDownloads(pairs);
		if (queued > 0) {
			RaiseToast(LocalizationService.Instance.Format(LocKeys.E621_Subscriptions_BackgroundAutoDownloadToastFormat, queued));
		}
	}

	private void RaiseSyncStateChanged() {
		EventHandler? handler = SyncStateChanged;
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

	private void RaiseToast(string message) {
		if (string.IsNullOrWhiteSpace(message)) {
			return;
		}
		Action<string>? handler = ToastNotificationRequested;
		if (handler == null) {
			return;
		}
		foreach (Delegate sub in handler.GetInvocationList()) {
			try {
				((Action<string>)sub).Invoke(message);
			} catch {
			}
		}
	}
}
