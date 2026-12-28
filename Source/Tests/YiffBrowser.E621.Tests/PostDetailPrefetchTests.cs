using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public sealed class PostDetailPrefetchTests {
	private static E621Post MakePost(int id, string ext = "png", bool withSample = true, bool withFile = true, long size = 1024 * 1024) => new() {
		ID = id,
		Preview = new Preview { URL = $"https://static1.e621.net/data/preview/{id}.jpg" },
		Sample = withSample ? new Sample { URL = $"https://static1.e621.net/data/sample/{id}.jpg" } : new Sample(),
		File = new Models.E621.File {
			Ext = ext,
			Size = size,
			URL = withFile ? $"https://static1.e621.net/data/{id}.{ext}" : null,
		},
	};

	private sealed class FakePrefetchHandle(int postId, string url) : IPrefetchMediaHandle {
		public int PostId { get; } = postId;
		public string Url { get; } = url;
		public bool Disposed { get; private set; }
		public bool CancelCalled { get; private set; }

		public void CancelIfUnreferenced() => CancelCalled = true;
		public void Dispose() => Disposed = true;
	}

	private sealed class FakePrefetchBackend : IPrefetchMediaBackend {
		public List<PrefetchMediaDescriptor> Acquired { get; } = [];
		public List<FakePrefetchHandle> Handles { get; } = [];

		public IPrefetchMediaHandle AcquireAndPrefetch(PrefetchMediaDescriptor descriptor) {
			Acquired.Add(descriptor);
			FakePrefetchHandle handle = new(descriptor.PostId, descriptor.Url);
			Handles.Add(handle);
			return handle;
		}
	}

	[Fact]
	public void InferNavigationDirection_DetectsForwardBackwardAndWrapAround() {
		E621Post[] posts = [MakePost(10), MakePost(20), MakePost(30), MakePost(40), MakePost(50)];

		Assert.Equal(1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, 20, 30, wrapAround: true));
		Assert.Equal(-1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, 30, 20, wrapAround: true));
		Assert.Equal(1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, 50, 10, wrapAround: true));
		Assert.Equal(-1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, 10, 50, wrapAround: true));
		Assert.Equal(-1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, 50, 10, wrapAround: false));
		Assert.Equal(1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, null, 20, wrapAround: true, fallbackDirection: 1));
		Assert.Equal(-1, PostDetailPrefetchCoordinator.InferNavigationDirection(posts, null, 20, wrapAround: true, fallbackDirection: -1));
	}

	[Fact]
	public void SelectPrefetchTargets_PrefersTwoForwardOneBackward_AndFlipsWhenGoingBack() {
		E621Post[] posts = [MakePost(1), MakePost(2), MakePost(3), MakePost(4), MakePost(5), MakePost(6)];

		IReadOnlyList<E621Post> forward = PostDetailPrefetchCoordinator.SelectPrefetchTargets(posts, currentPostId: 3, navigationDirection: 1, wrapAround: true);
		Assert.Equal([4, 5, 2], forward.Select(p => p.ID).ToArray());

		IReadOnlyList<E621Post> backward = PostDetailPrefetchCoordinator.SelectPrefetchTargets(posts, currentPostId: 4, navigationDirection: -1, wrapAround: true);
		Assert.Equal([3, 2, 5], backward.Select(p => p.ID).ToArray());
	}

	[Fact]
	public void SelectPrefetchTargets_SkipsBlacklistedAndRespectsNoWrapBoundary() {
		E621Post[] posts = [MakePost(1), MakePost(2), MakePost(3), MakePost(4), MakePost(5)];
		HashSet<int> blocked = [2, 4];

		IReadOnlyList<E621Post> targets = PostDetailPrefetchCoordinator.SelectPrefetchTargets(
			posts,
			currentPostId: 1,
			navigationDirection: 1,
			wrapAround: false,
			shouldSkip: p => blocked.Contains(p.ID));

		// Skips #2 and #4, picks #3 and #5 forward; no backward items at index 0 when wrapAround is false.
		Assert.Equal([3, 5], targets.Select(p => p.ID).ToArray());
	}

	[Fact]
	public void SelectPrefetchTargets_DoesNotDuplicateInSmallLists() {
		E621Post[] twoPosts = [MakePost(100), MakePost(200)];
		IReadOnlyList<E621Post> targets = PostDetailPrefetchCoordinator.SelectPrefetchTargets(twoPosts, currentPostId: 100, navigationDirection: 1, wrapAround: true);
		Assert.Equal([200], targets.Select(p => p.ID).ToArray());

		E621Post[] singlePost = [MakePost(100)];
		Assert.Empty(PostDetailPrefetchCoordinator.SelectPrefetchTargets(singlePost, currentPostId: 100, navigationDirection: 1, wrapAround: true));
	}

	[Fact]
	public void BuildMediaDescriptors_RespectsModeForImagesAndVideos() {
		E621Post png = MakePost(10, "png");
		E621Post gif = MakePost(11, "gif");
		E621Post webm = MakePost(12, "webm", size: 8 * 1024 * 1024);
		E621Post noFullFile = MakePost(13, "jpg", withSample: true, withFile: false);

		Assert.Empty(PostDetailPrefetchCoordinator.BuildMediaDescriptors(png, DetailPrefetchMode.Off));
		Assert.Empty(PostDetailPrefetchCoordinator.BuildMediaDescriptors(webm, DetailPrefetchMode.Off));

		IReadOnlyList<PrefetchMediaDescriptor> pngDesc = PostDetailPrefetchCoordinator.BuildMediaDescriptors(png, DetailPrefetchMode.ImagesOnly);
		Assert.Single(pngDesc);
		Assert.Equal(PrefetchMediaKind.Bitmap, pngDesc[0].Kind);
		Assert.Equal(png.File!.URL, pngDesc[0].Url);

		IReadOnlyList<PrefetchMediaDescriptor> gifDesc = PostDetailPrefetchCoordinator.BuildMediaDescriptors(gif, DetailPrefetchMode.ImagesOnly);
		Assert.Single(gifDesc);
		Assert.Equal(gif.File!.URL, gifDesc[0].Url);

		IReadOnlyList<PrefetchMediaDescriptor> fallbackDesc = PostDetailPrefetchCoordinator.BuildMediaDescriptors(noFullFile, DetailPrefetchMode.ImagesOnly);
		Assert.Single(fallbackDesc);
		Assert.Equal(noFullFile.Sample!.URL, fallbackDesc[0].Url);

		IReadOnlyList<PrefetchMediaDescriptor> videoImagesOnly = PostDetailPrefetchCoordinator.BuildMediaDescriptors(webm, DetailPrefetchMode.ImagesOnly);
		Assert.Single(videoImagesOnly);
		Assert.Equal(PrefetchMediaKind.Bitmap, videoImagesOnly[0].Kind);
		Assert.Equal(webm.Sample!.URL, videoImagesOnly[0].Url);

		IReadOnlyList<PrefetchMediaDescriptor> videoFull = PostDetailPrefetchCoordinator.BuildMediaDescriptors(webm, DetailPrefetchMode.ImagesAndVideos);
		Assert.Equal(2, videoFull.Count);
		Assert.Equal(PrefetchMediaKind.Bitmap, videoFull[0].Kind);
		Assert.Equal(PrefetchMediaKind.Video, videoFull[1].Kind);
		Assert.Equal(webm.File!.URL, videoFull[1].Url);
		Assert.Equal(webm.File.Size, videoFull[1].FileSize);
	}

	[Fact]
	public void Coordinator_ProtectsNewlyOpenedPostFromCancellation_AndReusesOverlappingWindow() {
		FakePrefetchBackend backend = new();
		DetailPrefetchMode mode = DetailPrefetchMode.ImagesAndVideos;
		bool safeMode = false;
		E621Post[] posts = [MakePost(1), MakePost(2), MakePost(3), MakePost(4), MakePost(5)];

		using PostDetailPrefetchCoordinator coordinator = new(
			backend,
			modeProvider: () => mode,
			safeModeProvider: () => safeMode,
			debounceDelay: TimeSpan.Zero);

		// Open post #2 -> prefetches #3, #4, #1.
		coordinator.Update(posts[1], posts, wrapAround: true, isViewActive: true, shouldSkip: null);
		Assert.Equal(3, coordinator.ActiveHandleCount);
		Assert.Equal([3, 4, 1], backend.Acquired.Select(d => d.PostId).ToArray());

		FakePrefetchHandle post1Handle = backend.Handles.Single(h => h.PostId == 1);
		FakePrefetchHandle post3Handle = backend.Handles.Single(h => h.PostId == 3);
		FakePrefetchHandle post4Handle = backend.Handles.Single(h => h.PostId == 4);

		// Advance to post #3 -> new window is #4, #5, #2.
		// #1 leaves window -> disposed AND cancelled.
		// #3 becomes current post -> disposed (pin released), MUST NOT be cancelled.
		// #4 stays in window -> kept alive without re-acquiring.
		coordinator.Update(posts[2], posts, wrapAround: true, isViewActive: true, shouldSkip: null);

		Assert.True(post1Handle.Disposed);
		Assert.True(post1Handle.CancelCalled);

		Assert.True(post3Handle.Disposed);
		Assert.False(post3Handle.CancelCalled);

		Assert.False(post4Handle.Disposed);
		Assert.False(post4Handle.CancelCalled);

		Assert.Equal(3, coordinator.ActiveHandleCount);
		Assert.Equal([3, 4, 1, 5, 2], backend.Acquired.Select(d => d.PostId).ToArray());
	}

	[Fact]
	public void Coordinator_ReleasesAndCancelsOnViewDeactivationAndModeChange() {
		FakePrefetchBackend backend = new();
		DetailPrefetchMode mode = DetailPrefetchMode.ImagesAndVideos;
		E621Post[] posts = [MakePost(1, "png"), MakePost(2, "webm"), MakePost(3, "png")];

		using PostDetailPrefetchCoordinator coordinator = new(
			backend,
			modeProvider: () => mode,
			safeModeProvider: () => false,
			debounceDelay: TimeSpan.Zero);

		coordinator.Update(posts[0], posts, wrapAround: false, isViewActive: true, shouldSkip: null);
		// Post #2 has poster + video; Post #3 has image => 3 active handles.
		Assert.Equal(3, coordinator.ActiveHandleCount);

		FakePrefetchHandle videoHandle = backend.Handles.Single(h => h.Url == posts[1].File!.URL);
		FakePrefetchHandle posterHandle = backend.Handles.Single(h => h.Url == posts[1].Sample!.URL);

		// Switch to ImagesOnly -> video handle must be released & cancelled, poster & png stay.
		mode = DetailPrefetchMode.ImagesOnly;
		coordinator.RefreshForSettingsChange();
		Assert.True(videoHandle.Disposed);
		Assert.True(videoHandle.CancelCalled);
		Assert.False(posterHandle.Disposed);
		Assert.Equal(2, coordinator.ActiveHandleCount);

		// Deactivate view (e.g., switch to another tab) -> remaining handles released & cancelled.
		coordinator.Update(posts[0], posts, wrapAround: false, isViewActive: false, shouldSkip: null);
		Assert.Equal(0, coordinator.ActiveHandleCount);
		Assert.True(posterHandle.Disposed);
		Assert.True(posterHandle.CancelCalled);
	}

	[Fact]
	public void AppSettingsModel_DefaultsDetailPrefetchModeToImagesAndVideos() {
		AppSettingsModel model = new();
		Assert.Equal(DetailPrefetchMode.ImagesAndVideos, model.DetailPrefetchMode);
	}
}
