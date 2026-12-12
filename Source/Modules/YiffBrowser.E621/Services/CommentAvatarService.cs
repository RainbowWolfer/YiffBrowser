using System.Collections.Concurrent;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Services;

/// <summary>
/// Loads comment avatars only for visible rows: coalesces user lookups, batches avatar posts,
/// and downloads the preview (not sample) at deferred priority.
/// </summary>
internal static class CommentAvatarService {
	private static readonly ConcurrentDictionary<int, E621User> users = [];
	private static readonly ConcurrentDictionary<int, E621Post> posts = [];
	private static readonly ConcurrentDictionary<int, Task> userLoads = [];

	private static readonly Lock queueLock = new();
	private static readonly List<E621CommentViewModel> pending = [];
	private static bool flushScheduled;

	public static void Enqueue(E621CommentViewModel viewModel) {
		lock (queueLock) {
			pending.Add(viewModel);
			if (flushScheduled) {
				return;
			}

			flushScheduled = true;
			_ = FlushSoon(viewModel.ModuleType);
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
			batch = [.. pending];
			pending.Clear();
			flushScheduled = false;
		}

		await LoadBatchAsync(batch, moduleType).ConfigureAwait(false);
	}

	private static async Task LoadBatchAsync(List<E621CommentViewModel> batch, ModuleType moduleType) {
		E621API api = E621API.GetAPI(moduleType);
		List<E621CommentViewModel> alive = [.. batch.Where(vm => !vm.IsDisposed)];
		if (alive.Count == 0) {
			return;
		}

		int[] creatorIds = [.. alive.Select(vm => vm.Comment.CreatorId).Where(id => id > 0).Distinct()];
		await EnsureUsersAsync(api, creatorIds).ConfigureAwait(false);

		int[] avatarIds = [.. creatorIds
			.Select(id => users.TryGetValue(id, out E621User? user) ? user.AvatarId : null)
			.Where(id => id is int and > 0)
			.Select(id => id!.Value)
			.Where(id => !posts.ContainsKey(id))
			.Distinct()];

		if (avatarIds.Length > 0) {
			try {
				E621Post[] fetched = await api.GetPostsByIdsAsync(avatarIds).ConfigureAwait(false);
				foreach (E621Post post in fetched) {
					posts[post.ID] = post;
				}
			} catch (OperationCanceledException) {
				return;
			} catch (Exception) {
			}
		}

		foreach (E621CommentViewModel vm in alive) {
			if (vm.IsDisposed) {
				continue;
			}

			users.TryGetValue(vm.Comment.CreatorId, out E621User? user);
			E621Post? avatar = null;
			if (user?.AvatarId is int avatarId and > 0) {
				posts.TryGetValue(avatarId, out avatar);
			}

			vm.ApplyAvatarData(user, avatar);
		}
	}

	/// <summary>One users.json request for every unknown id; ids already being fetched by another batch are awaited instead.</summary>
	private static async Task EnsureUsersAsync(E621API api, int[] ids) {
		TaskCompletionSource batch = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<int> toFetch = [];
		List<Task> waits = [];
		foreach (int id in ids) {
			if (users.ContainsKey(id)) {
				continue;
			}

			Task load = userLoads.GetOrAdd(id, batch.Task);
			if (load == batch.Task) {
				toFetch.Add(id);
			} else {
				waits.Add(load);
			}
		}

		if (toFetch.Count > 0) {
			try {
				foreach (E621User user in await api.GetUsersAsync(toFetch).ConfigureAwait(false)) {
					users[user.Id] = user;
				}
			} catch (Exception) {
			} finally {
				foreach (int id in toFetch) {
					userLoads.TryRemove(id, out _);
				}
				batch.SetResult();
			}
		}

		await Task.WhenAll(waits).ConfigureAwait(false);
	}
}
