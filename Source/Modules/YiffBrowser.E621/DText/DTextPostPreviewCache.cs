using System.Collections.Concurrent;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.DText;

public static class DTextPostPreviewCache {
	private const int MaxEntries = 512;

	private static readonly ConcurrentDictionary<(ModuleType Module, int PostId), E621Post?> ResolvedPosts = new();
	private static readonly ConcurrentDictionary<(ModuleType Module, int PostId), Task<E621Post?>> InFlight = new();

	public static bool TryGetCached(ModuleType moduleType, int postId, out E621Post? post) =>
		ResolvedPosts.TryGetValue((moduleType, postId), out post);

	public static void Seed(ModuleType moduleType, E621Post? post) {
		if (post == null || post.ID <= 0) {
			return;
		}
		TrimIfNeeded();
		ResolvedPosts[(moduleType, post.ID)] = post;
	}

	public static Task<E621Post?> GetPostAsync(ModuleType moduleType, int postId, CancellationToken cancellationToken = default) {
		if (postId <= 0) {
			return Task.FromResult<E621Post?>(null);
		}

		(ModuleType, int) key = (moduleType, postId);
		if (ResolvedPosts.TryGetValue(key, out E621Post? cached)) {
			return Task.FromResult(cached);
		}

		Task<E621Post?> sharedTask = InFlight.GetOrAdd(key, static k => FetchAndCacheAsync(k.Module, k.PostId));
		return cancellationToken.CanBeCanceled ? sharedTask.WaitAsync(cancellationToken) : sharedTask;
	}

	private static async Task<E621Post?> FetchAndCacheAsync(ModuleType moduleType, int postId) {
		(ModuleType, int) key = (moduleType, postId);
		try {
			E621Post? post = await E621API.GetAPI(moduleType).GetPostAsync(postId).ConfigureAwait(false);
			TrimIfNeeded();
			ResolvedPosts[key] = post;
			return post;
		} catch {
			return null;
		} finally {
			InFlight.TryRemove(key, out _);
		}
	}

	private static void TrimIfNeeded() {
		if (ResolvedPosts.Count <= MaxEntries) {
			return;
		}
		int removeCount = ResolvedPosts.Count - (MaxEntries * 3 / 4);
		foreach ((ModuleType, int) key in ResolvedPosts.Keys) {
			if (removeCount-- <= 0) {
				break;
			}
			ResolvedPosts.TryRemove(key, out _);
		}
	}
}
