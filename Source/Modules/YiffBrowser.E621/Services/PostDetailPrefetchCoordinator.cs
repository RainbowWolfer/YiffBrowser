using RW.Common.Helpers;
using RW.Common.WPF.Utilities.Timers;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal enum PrefetchMediaKind {
	Bitmap,
	Video,
}

internal readonly record struct PrefetchMediaDescriptor(
	PrefetchMediaKind Kind,
	int PostId,
	string Url,
	long FileSize,
	MediaCacheKey? CacheKey
);

internal interface IPrefetchMediaHandle : IDisposable {
	int PostId { get; }
	string Url { get; }
	void CancelIfUnreferenced();
}

internal interface IPrefetchMediaBackend {
	IPrefetchMediaHandle? AcquireAndPrefetch(PrefetchMediaDescriptor descriptor);
}

internal sealed class CachePrefetchMediaBackend : IPrefetchMediaBackend {
	public static CachePrefetchMediaBackend Instance { get; } = new();

	public IPrefetchMediaHandle? AcquireAndPrefetch(PrefetchMediaDescriptor descriptor) {
		if (descriptor.Url.IsBlank()) {
			return null;
		}

		if (descriptor.Kind == PrefetchMediaKind.Bitmap) {
			BitmapCacheItem item = BitmapCacheService.Get(descriptor.Url, descriptor.CacheKey);
			if (item.IsNull) {
				return null;
			}
			IDisposable pin = item.Pin();
			if (!item.HasCompleted && !item.IsLoading) {
				item.Initialize(MediaDownloadPriority.Deferred);
			}
			return new BitmapPrefetchHandle(descriptor.PostId, descriptor.Url, item, pin);
		}

		VideoCacheItem video = VideoCacheService.Get(descriptor.Url, descriptor.FileSize, descriptor.CacheKey);
		if (video.IsNull) {
			return null;
		}
		IDisposable videoPin = video.Pin();
		if (!video.HasCompleted && !video.IsLoading) {
			video.Initialize(MediaDownloadPriority.Deferred);
		}
		return new VideoPrefetchHandle(descriptor.PostId, descriptor.Url, video, videoPin);
	}

	private sealed class BitmapPrefetchHandle(int postId, string url, BitmapCacheItem item, IDisposable pin) : IPrefetchMediaHandle {
		private int disposed;

		public int PostId { get; } = postId;
		public string Url { get; } = url;

		public void CancelIfUnreferenced() => item.CancelIfUnreferenced();

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				pin.Dispose();
			}
		}
	}

	private sealed class VideoPrefetchHandle(int postId, string url, VideoCacheItem item, IDisposable pin) : IPrefetchMediaHandle {
		private int disposed;

		public int PostId { get; } = postId;
		public string Url { get; } = url;

		public void CancelIfUnreferenced() => item.CancelIfUnreferenced();

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				pin.Dispose();
			}
		}
	}
}

/// <summary>
/// Silently prefetches adjacent posts around the active post detail view at
/// <see cref="MediaDownloadPriority.Deferred"/> priority, holding pin leases only for the active window
/// and cancelling obsolete unreferenced downloads immediately on navigation or view deactivation.
/// </summary>
internal sealed class PostDetailPrefetchCoordinator : IDisposable {
	internal const int DefaultForwardCount = 2;
	internal const int DefaultBackwardCount = 1;
	internal static readonly TimeSpan DefaultDebounceDelay = TimeSpan.FromMilliseconds(220);

	private readonly IPrefetchMediaBackend backend;
	private readonly Func<DetailPrefetchMode> modeProvider;
	private readonly Func<bool> safeModeProvider;
	private readonly TimeSpan debounceDelay;
	private readonly Dispatcher? dispatcher;
	private readonly Dictionary<string, IPrefetchMediaHandle> activeHandles = new(StringComparer.Ordinal);

	private DispatcherTimerController? debounceTimer;
	private int? lastObservedPostId;
	private int navigationDirection = 1;
	private PrefetchRequestContext? pendingContext;
	private bool disposed;

	internal sealed record PrefetchRequestContext(
		E621Post CurrentPost,
		IReadOnlyList<E621Post> NavigationPosts,
		bool WrapAround,
		Func<E621Post, bool> ShouldSkip
	);

	public PostDetailPrefetchCoordinator(
		IPrefetchMediaBackend? backend = null,
		Func<DetailPrefetchMode>? modeProvider = null,
		Func<bool>? safeModeProvider = null,
		TimeSpan? debounceDelay = null,
		Dispatcher? dispatcher = null
	) {
		this.backend = backend ?? CachePrefetchMediaBackend.Instance;
		this.modeProvider = modeProvider ?? (() => AppSettingsService.Instance.Model.DetailPrefetchMode);
		this.safeModeProvider = safeModeProvider ?? (() => AppConfig.SafeMode);
		this.debounceDelay = debounceDelay ?? DefaultDebounceDelay;
		this.dispatcher = dispatcher ?? Application.Current?.Dispatcher;
	}

	internal int ActiveHandleCount => activeHandles.Count;
	internal int NavigationDirection => navigationDirection;

	/// <summary>
	/// Infers forward (+1) or backward (-1) browsing direction from the previous and current post
	/// indices in <paramref name="navigationPosts"/>.
	/// </summary>
	internal static int InferNavigationDirection(
		IReadOnlyList<E621Post> navigationPosts,
		int? previousPostId,
		int currentPostId,
		bool wrapAround,
		int fallbackDirection = 1
	) {
		int normalizedFallback = fallbackDirection < 0 ? -1 : 1;
		if (previousPostId is not int prevId || prevId == currentPostId || navigationPosts.Count <= 1) {
			return normalizedFallback;
		}

		int prevIndex = FindIndexById(navigationPosts, prevId);
		int currIndex = FindIndexById(navigationPosts, currentPostId);
		if (prevIndex < 0 || currIndex < 0 || prevIndex == currIndex) {
			return normalizedFallback;
		}

		int count = navigationPosts.Count;
		int forwardSteps = currIndex >= prevIndex
			? currIndex - prevIndex
			: (wrapAround ? count - prevIndex + currIndex : int.MaxValue);
		int backwardSteps = prevIndex >= currIndex
			? prevIndex - currIndex
			: (wrapAround ? prevIndex + count - currIndex : int.MaxValue);

		if (forwardSteps < backwardSteps) {
			return 1;
		}
		if (backwardSteps < forwardSteps) {
			return -1;
		}
		return normalizedFallback;
	}

	/// <summary>
	/// Selects up to <paramref name="forwardCount"/> posts in the primary browsing direction
	/// followed by <paramref name="backwardCount"/> posts in the opposite direction, skipping
	/// filtered/blacklisted items and deduplicating by post ID.
	/// </summary>
	internal static IReadOnlyList<E621Post> SelectPrefetchTargets(
		IReadOnlyList<E621Post> navigationPosts,
		int currentPostId,
		int navigationDirection,
		bool wrapAround,
		Func<E621Post, bool>? shouldSkip = null,
		int forwardCount = DefaultForwardCount,
		int backwardCount = DefaultBackwardCount
	) {
		if (navigationPosts.Count <= 1 || currentPostId <= 0 || (forwardCount <= 0 && backwardCount <= 0)) {
			return [];
		}

		int currentIndex = FindIndexById(navigationPosts, currentPostId);
		if (currentIndex < 0) {
			return [];
		}

		int primaryStep = navigationDirection < 0 ? -1 : 1;
		List<E621Post> selected = [];
		HashSet<int> seenIds = [currentPostId];

		CollectAlongDirection(navigationPosts, currentIndex, primaryStep, Math.Max(0, forwardCount), wrapAround, shouldSkip, seenIds, selected);
		CollectAlongDirection(navigationPosts, currentIndex, -primaryStep, Math.Max(0, backwardCount), wrapAround, shouldSkip, seenIds, selected);

		return selected;
	}

	/// <summary>
	/// Resolves the media cache descriptors to prefetch for a single post under the given mode.
	/// </summary>
	internal static IReadOnlyList<PrefetchMediaDescriptor> BuildMediaDescriptors(E621Post post, DetailPrefetchMode mode) {
		if (mode == DetailPrefetchMode.Off || post is null || post.ID <= 0) {
			return [];
		}

		E621FileType fileType = post.GetFileType();
		if (fileType.IsImage()) {
			if (TryCreateBitmapDescriptor(post, E621MediaCacheKeys.File, post.File?.URL) is { } full) {
				return [full];
			}
			if (TryCreateBitmapDescriptor(post, E621MediaCacheKeys.Sample, post.Sample?.URL) is { } sample) {
				return [sample];
			}
			if (TryCreateBitmapDescriptor(post, E621MediaCacheKeys.Preview, post.Preview?.URL) is { } preview) {
				return [preview];
			}
			return [];
		}

		if (fileType.IsVideo()) {
			List<PrefetchMediaDescriptor> result = [];
			string? posterUrl = post.Sample?.URL.IsNotBlank() == true ? post.Sample.URL : post.Preview?.URL;
			string posterVariant = post.Sample?.URL.IsNotBlank() == true ? E621MediaCacheKeys.Sample : E621MediaCacheKeys.Preview;
			if (TryCreateBitmapDescriptor(post, posterVariant, posterUrl) is { } poster) {
				result.Add(poster);
			}

			if (mode == DetailPrefetchMode.ImagesAndVideos
				&& post.File?.URL is { } videoUrl
				&& videoUrl.IsNotBlank()
				&& Uri.TryCreate(videoUrl, UriKind.Absolute, out _)) {
				result.Add(new PrefetchMediaDescriptor(
					PrefetchMediaKind.Video,
					post.ID,
					videoUrl,
					post.File.Size,
					E621MediaCacheKeys.For(post, E621MediaCacheKeys.File, videoUrl)));
			}

			return result;
		}

		return [];
	}

	public void Update(
		E621Post? currentPost,
		IReadOnlyList<E621Post>? navigationPosts,
		bool wrapAround,
		bool isViewActive,
		Func<E621Post, bool>? shouldSkip
	) {
		if (disposed) {
			return;
		}

		if (!isViewActive || currentPost is null || navigationPosts is null || navigationPosts.Count <= 1 || safeModeProvider()) {
			StopDebounce();
			pendingContext = null;
			ReleaseHandles(preserveUrls: null, protectCancelPostId: currentPost?.ID);
			if (currentPost is null) {
				lastObservedPostId = null;
				navigationDirection = 1;
			}
			return;
		}

		DetailPrefetchMode mode = modeProvider();
		if (mode == DetailPrefetchMode.Off) {
			StopDebounce();
			pendingContext = null;
			ReleaseHandles(preserveUrls: null, protectCancelPostId: currentPost.ID);
			lastObservedPostId = currentPost.ID;
			return;
		}

		navigationDirection = InferNavigationDirection(navigationPosts, lastObservedPostId, currentPost.ID, wrapAround, navigationDirection);
		lastObservedPostId = currentPost.ID;

		Func<E621Post, bool> skipPredicate = shouldSkip ?? (static _ => false);
		pendingContext = new PrefetchRequestContext(currentPost, navigationPosts, wrapAround, skipPredicate);

		// Immediately cancel obsolete prefetches outside the new window (except the newly opened post itself,
		// whose view binding is taking over the active cache entry).
		List<PrefetchMediaDescriptor> previewDescriptors = ComputeDescriptors(pendingContext, mode);
		HashSet<string> keepUrls = new(StringComparer.Ordinal);
		foreach (PrefetchMediaDescriptor d in previewDescriptors) {
			keepUrls.Add(d.Url);
		}
		ReleaseObsoleteNonCurrentHandles(keepUrls, currentPost.ID);

		if (debounceDelay <= TimeSpan.Zero || dispatcher == null) {
			ApplyPendingPrefetch();
			return;
		}

		ScheduleDebounce();
	}

	public void RefreshForSettingsChange() {
		if (disposed) {
			return;
		}
		if (pendingContext is not { } ctx) {
			if (modeProvider() == DetailPrefetchMode.Off) {
				ReleaseHandles(preserveUrls: null, protectCancelPostId: null);
			}
			return;
		}

		if (modeProvider() == DetailPrefetchMode.Off || safeModeProvider()) {
			StopDebounce();
			ReleaseHandles(preserveUrls: null, protectCancelPostId: ctx.CurrentPost.ID);
			return;
		}

		ApplyPendingPrefetch();
	}

	public void Clear(int? protectCancelPostId = null) {
		StopDebounce();
		pendingContext = null;
		ReleaseHandles(preserveUrls: null, protectCancelPostId: protectCancelPostId);
	}

	public void Dispose() {
		if (disposed) {
			return;
		}
		disposed = true;
		StopDebounce();
		pendingContext = null;
		ReleaseHandles(preserveUrls: null, protectCancelPostId: null);
		lastObservedPostId = null;
	}

	private void ScheduleDebounce() {
		StopDebounce();
		if (dispatcher == null) {
			ApplyPendingPrefetch();
			return;
		}

		debounceTimer = new DispatcherTimerController(
			DispatcherPriority.Background,
			debounceDelay,
			OnDebounceTick,
			dispatcher);
		debounceTimer.Start();
	}

	private void StopDebounce() {
		debounceTimer?.Dispose();
		debounceTimer = null;
	}

	private void OnDebounceTick() {
		StopDebounce();
		ApplyPendingPrefetch();
	}

	internal void ApplyPendingPrefetch() {
		if (disposed || pendingContext is not { } ctx) {
			return;
		}

		DetailPrefetchMode mode = modeProvider();
		if (mode == DetailPrefetchMode.Off || safeModeProvider()) {
			ReleaseHandles(preserveUrls: null, protectCancelPostId: ctx.CurrentPost.ID);
			return;
		}

		List<PrefetchMediaDescriptor> desired = ComputeDescriptors(ctx, mode);
		HashSet<string> desiredUrls = new(StringComparer.Ordinal);
		foreach (PrefetchMediaDescriptor descriptor in desired) {
			desiredUrls.Add(descriptor.Url);
		}

		// Now that the view has bound to ctx.CurrentPost, release any old pin leases outside the window,
		// still protecting ctx.CurrentPost from accidental cancellation.
		ReleaseHandles(preserveUrls: desiredUrls, protectCancelPostId: ctx.CurrentPost.ID);

		foreach (PrefetchMediaDescriptor descriptor in desired) {
			if (activeHandles.ContainsKey(descriptor.Url)) {
				continue;
			}
			IPrefetchMediaHandle? handle = backend.AcquireAndPrefetch(descriptor);
			if (handle != null) {
				activeHandles[descriptor.Url] = handle;
			}
		}
	}

	private List<PrefetchMediaDescriptor> ComputeDescriptors(PrefetchRequestContext ctx, DetailPrefetchMode mode) {
		IReadOnlyList<E621Post> targets = SelectPrefetchTargets(
			ctx.NavigationPosts,
			ctx.CurrentPost.ID,
			navigationDirection,
			ctx.WrapAround,
			ctx.ShouldSkip);

		List<PrefetchMediaDescriptor> descriptors = [];
		HashSet<string> seenUrls = new(StringComparer.Ordinal);
		foreach (E621Post target in targets) {
			foreach (PrefetchMediaDescriptor descriptor in BuildMediaDescriptors(target, mode)) {
				if (seenUrls.Add(descriptor.Url)) {
					descriptors.Add(descriptor);
				}
			}
		}
		return descriptors;
	}

	private void ReleaseObsoleteNonCurrentHandles(HashSet<string> preserveUrls, int currentPostId) {
		if (activeHandles.Count == 0) {
			return;
		}

		List<string> toRemove = [];
		foreach ((string url, IPrefetchMediaHandle handle) in activeHandles) {
			if (!preserveUrls.Contains(url) && handle.PostId != currentPostId) {
				toRemove.Add(url);
			}
		}

		foreach (string url in toRemove) {
			if (activeHandles.Remove(url, out IPrefetchMediaHandle? handle)) {
				handle.Dispose();
				handle.CancelIfUnreferenced();
			}
		}
	}

	private void ReleaseHandles(HashSet<string>? preserveUrls, int? protectCancelPostId) {
		if (activeHandles.Count == 0) {
			return;
		}

		List<string> toRemove = [];
		foreach (string url in activeHandles.Keys) {
			if (preserveUrls == null || !preserveUrls.Contains(url)) {
				toRemove.Add(url);
			}
		}

		foreach (string url in toRemove) {
			if (activeHandles.Remove(url, out IPrefetchMediaHandle? handle)) {
				handle.Dispose();
				if (protectCancelPostId is not int protectedId || handle.PostId != protectedId) {
					handle.CancelIfUnreferenced();
				}
			}
		}
	}

	private static PrefetchMediaDescriptor? TryCreateBitmapDescriptor(E621Post post, string variant, string? url) {
		if (url.IsBlank() || !Uri.TryCreate(url, UriKind.Absolute, out _)) {
			return null;
		}

		return new PrefetchMediaDescriptor(
			PrefetchMediaKind.Bitmap,
			post.ID,
			url,
			0,
			E621MediaCacheKeys.For(post, variant, url));
	}

	private static int FindIndexById(IReadOnlyList<E621Post> list, int postId) {
		for (int i = 0; i < list.Count; i++) {
			if (list[i].ID == postId) {
				return i;
			}
		}
		return -1;
	}

	private static void CollectAlongDirection(
		IReadOnlyList<E621Post> list,
		int startIndex,
		int step,
		int limit,
		bool wrapAround,
		Func<E621Post, bool>? shouldSkip,
		HashSet<int> seenIds,
		List<E621Post> output
	) {
		if (limit <= 0) {
			return;
		}

		int count = list.Count;
		int collected = 0;
		for (int offset = 1; offset < count && collected < limit; offset++) {
			int idx = startIndex + (offset * step);
			if (wrapAround) {
				idx = ((idx % count) + count) % count;
			} else if (idx < 0 || idx >= count) {
				break;
			}

			E621Post candidate = list[idx];
			if (candidate is null || candidate.ID <= 0 || !seenIds.Add(candidate.ID)) {
				continue;
			}
			if (shouldSkip != null && shouldSkip(candidate)) {
				continue;
			}

			output.Add(candidate);
			collected++;
		}
	}
}
