using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Services;

/// <summary>
/// Loads comment avatars only for visible rows: coalesces user lookups per module, batches avatar posts,
/// and downloads the preview (not sample) at deferred priority.
/// </summary>
internal static class CommentAvatarService {
	private static readonly ConcurrentDictionary<(ModuleType Module, int Id), E621User> users = [];
	private static readonly ConcurrentDictionary<(ModuleType Module, int Id), byte> detailedUsers = [];
	private static readonly ConcurrentDictionary<(ModuleType Module, int Id), E621Post> posts = [];
	private static readonly ConcurrentDictionary<(ModuleType Module, int Id), Task> userLoads = [];
	private static readonly ConcurrentDictionary<(ModuleType Module, int Id), Task<E621User?>> detailLoads = [];

	private static readonly Lock queueLock = new();
	private static readonly Dictionary<ModuleType, List<E621CommentViewModel>> pendingByModule = [];
	private static readonly HashSet<ModuleType> flushScheduledModules = [];

	private static IAppLog? TryLog() {
		try {
			return AppLogService.Instance.For(nameof(CommentAvatarService));
		} catch (InvalidOperationException) {
			return null;
		}
	}

	public static void Enqueue(E621CommentViewModel viewModel) {
		ModuleType moduleType = viewModel.ModuleType;
		lock (queueLock) {
			if (!pendingByModule.TryGetValue(moduleType, out List<E621CommentViewModel>? list)) {
				list = [];
				pendingByModule[moduleType] = list;
			}
			list.Add(viewModel);

			if (!flushScheduledModules.Add(moduleType)) {
				return;
			}

			_ = FlushSoon(moduleType);
		}
	}

	private static async Task FlushSoon(ModuleType moduleType) {
		try {
			await Task.Delay(50).ConfigureAwait(false);
		} catch (TaskCanceledException) {
			return;
		}

		List<E621CommentViewModel> batch;
		lock (queueLock) {
			if (pendingByModule.TryGetValue(moduleType, out List<E621CommentViewModel>? list)) {
				batch = [.. list];
				list.Clear();
			} else {
				batch = [];
			}
			flushScheduledModules.Remove(moduleType);
		}

		if (batch.Count > 0) {
			await LoadBatchAsync(batch, moduleType).ConfigureAwait(false);
		}
	}

	private static async Task LoadBatchAsync(List<E621CommentViewModel> batch, ModuleType moduleType) {
		E621API api = E621API.GetAPI(moduleType);
		List<E621CommentViewModel> alive = [.. batch.Where(vm => !vm.IsDisposed)];
		if (alive.Count == 0) {
			return;
		}

		int[] creatorIds = [.. alive.Select(vm => vm.Comment.CreatorId).Where(id => id > 0).Distinct()];
		await EnsureUsersAsync(api, moduleType, creatorIds).ConfigureAwait(false);

		int[] avatarIds = [.. creatorIds
			.Select(id => users.TryGetValue((moduleType, id), out E621User? user) ? user.AvatarId : null)
			.Where(id => id is int and > 0)
			.Select(id => id!.Value)
			.Where(id => !posts.ContainsKey((moduleType, id)))
			.Distinct()];

		if (avatarIds.Length > 0) {
			try {
				E621Post[] fetched = await api.GetPostsByIdsAsync(avatarIds, includeAnyStatus: true).ConfigureAwait(false);
				foreach (E621Post post in fetched) {
					posts[(moduleType, post.ID)] = post;
				}
			} catch (OperationCanceledException) {
				TryLog()?.Warn("Comment avatar post load canceled for {Module}", moduleType);
			} catch (Exception ex) {
				TryLog()?.Warn(ex, "Failed to load comment avatar posts for {Module}", moduleType);
			}
		}

		void ApplyAllOnUi() {
			foreach (E621CommentViewModel vm in alive) {
				if (vm.IsDisposed) {
					continue;
				}

				users.TryGetValue((moduleType, vm.Comment.CreatorId), out E621User? user);
				E621Post? avatar = null;
				if (user?.AvatarId is int avatarId and > 0) {
					posts.TryGetValue((moduleType, avatarId), out avatar);
				}

				vm.ApplyAvatarData(user, avatar);
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(ApplyAllOnUi, DispatcherPriority.Background);
		} else {
			ApplyAllOnUi();
		}
	}

	/// <summary>One users.json request for every unknown id; ids already being fetched by another batch are awaited instead.</summary>
	private static async Task EnsureUsersAsync(E621API api, ModuleType moduleType, int[] ids) {
		TaskCompletionSource batch = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<int> toFetch = [];
		List<Task> waits = [];
		foreach (int id in ids) {
			(ModuleType, int) key = (moduleType, id);
			if (users.ContainsKey(key)) {
				continue;
			}

			Task load = userLoads.GetOrAdd(key, batch.Task);
			if (load == batch.Task) {
				toFetch.Add(id);
			} else {
				waits.Add(load);
			}
		}

		if (toFetch.Count > 0) {
			try {
				foreach (E621User user in await api.GetUsersAsync(toFetch).ConfigureAwait(false)) {
					users[(moduleType, user.Id)] = user;
				}
			} catch (Exception ex) {
				TryLog()?.Warn(ex, "Failed to load comment users for {Module}", moduleType);
			} finally {
				foreach (int id in toFetch) {
					userLoads.TryRemove((moduleType, id), out _);
				}
				batch.SetResult();
			}
		}

		await Task.WhenAll(waits).ConfigureAwait(false);
	}

	public static void EnsureUserDetail(E621CommentViewModel viewModel) =>
		_ = EnsureUserDetailAsync(viewModel);

	private static async Task EnsureUserDetailAsync(E621CommentViewModel viewModel) {
		if (viewModel.IsDisposed || viewModel.Comment.CreatorId <= 0) {
			return;
		}

		(ModuleType Module, int Id) key = (viewModel.ModuleType, viewModel.Comment.CreatorId);
		if (detailedUsers.ContainsKey(key) && users.TryGetValue(key, out E621User? existing)) {
			RunOnUi(() => {
				if (!viewModel.IsDisposed) {
					viewModel.ApplyUserDetail(existing, isDetailed: true);
					if (viewModel.Avatar == null && existing.AvatarId is int avatarId and > 0 && posts.TryGetValue((key.Module, avatarId), out E621Post? avatarPost)) {
						viewModel.ApplyAvatarData(existing, avatarPost);
					}
				}
			});
			return;
		}

		RunOnUi(() => {
			if (!viewModel.IsDisposed) {
				viewModel.SetUserDetailLoading(true);
			}
		});

		E621User? detailed = null;
		try {
			Task<E621User?> loadTask = detailLoads.GetOrAdd(key, static k => FetchUserDetailCoreAsync(k.Module, k.Id));
			detailed = await loadTask.ConfigureAwait(false);
		} catch (Exception ex) {
			TryLog()?.Warn(ex, "Failed to load user detail #{UserId} for {Module}", key.Id, key.Module);
		}

		RunOnUi(() => {
			if (viewModel.IsDisposed) {
				return;
			}

			viewModel.SetUserDetailLoading(false);
			if (detailed != null) {
				viewModel.ApplyUserDetail(detailed, isDetailed: true);
				if (viewModel.Avatar == null && detailed.AvatarId is int avatarId and > 0 && posts.TryGetValue((key.Module, avatarId), out E621Post? avatarPost)) {
					viewModel.ApplyAvatarData(detailed, avatarPost);
				}
			}
		});
	}

	private static async Task<E621User?> FetchUserDetailCoreAsync(ModuleType moduleType, int userId) {
		try {
			E621API api = E621API.GetAPI(moduleType);
			E621User? user = await api.GetUserDetailAsync(userId).ConfigureAwait(false);
			if (user != null) {
				users[(moduleType, user.Id)] = user;
				detailedUsers[(moduleType, user.Id)] = 1;

				if (user.AvatarId is int aid and > 0 && !posts.ContainsKey((moduleType, aid))) {
					try {
						E621Post[] fetched = await api.GetPostsByIdsAsync([aid], includeAnyStatus: true).ConfigureAwait(false);
						foreach (E621Post post in fetched) {
							posts[(moduleType, post.ID)] = post;
						}
					} catch (Exception ex) {
						TryLog()?.Warn(ex, "Failed to load avatar post #{PostId} for user #{UserId}", aid, userId);
					}
				}
			}

			return user;
		} catch (Exception ex) {
			TryLog()?.Warn(ex, "Failed to fetch user detail #{UserId} for {Module}", userId, moduleType);
			return null;
		} finally {
			detailLoads.TryRemove((moduleType, userId), out _);
		}
	}

	private static void RunOnUi(Action action) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(action, DispatcherPriority.Background);
		} else {
			action();
		}
	}
}
