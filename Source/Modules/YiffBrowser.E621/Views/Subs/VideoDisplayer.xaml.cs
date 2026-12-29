using DevExpress.Mvvm;
using FlyleafLib;
using FlyleafLib.MediaPlayer;
using RW.Common.Helpers;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class VideoDisplayer : UserControl, INotifyPropertyChanged, IPostDisplayer {
	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public E621Post? Post {
		get => (E621Post)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(VideoDisplayer),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((VideoDisplayer)d).OnPostOrModuleChanged();

	public ModuleType? ModuleType {
		get => (ModuleType?)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType?),
		typeof(VideoDisplayer),
		new PropertyMetadata(null, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((VideoDisplayer)d).OnPostOrModuleChanged();



	public VideoControlsParameters VideoControlsParameters {
		get => (VideoControlsParameters)GetValue(VideoControlsParametersProperty);
		set => SetValue(VideoControlsParametersProperty, value);
	}

	public static readonly DependencyProperty VideoControlsParametersProperty = DependencyProperty.Register(
		nameof(VideoControlsParameters),
		typeof(VideoControlsParameters),
		typeof(VideoDisplayer),
		new PropertyMetadata(null, OnVideoControlsParametersChanged)
	);

	private static void OnVideoControlsParametersChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is VideoDisplayer displayer) {
			displayer.HookVideoControlsParameters(e.OldValue as VideoControlsParameters, e.NewValue as VideoControlsParameters);
		}
	}

	public PostDetailSessionState? RestoreState {
		get => (PostDetailSessionState?)GetValue(RestoreStateProperty);
		set => SetValue(RestoreStateProperty, value);
	}

	public static readonly DependencyProperty RestoreStateProperty = DependencyProperty.Register(
		nameof(RestoreState),
		typeof(PostDetailSessionState),
		typeof(VideoDisplayer),
		new PropertyMetadata(null, OnRestoreStateChanged)
	);

	private static void OnRestoreStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is VideoDisplayer displayer) {
			displayer.TryApplyRestoreState();
		}
	}




	public bool ShowControls {
		get => (bool)GetValue(ShowControlsProperty);
		set => SetValue(ShowControlsProperty, value);
	}

	public static readonly DependencyProperty ShowControlsProperty = DependencyProperty.Register(
		nameof(ShowControls),
		typeof(bool),
		typeof(VideoDisplayer),
		new PropertyMetadata(false)
	);

	public BaseFramework.ViewModels.LoadingStatus LoadingStatus {
		get => (BaseFramework.ViewModels.LoadingStatus)GetValue(LoadingStatusProperty);
		private set => SetValue(LoadingStatusPropertyKey, value);
	}

	private static readonly DependencyPropertyKey LoadingStatusPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingStatus),
		typeof(BaseFramework.ViewModels.LoadingStatus),
		typeof(VideoDisplayer),
		new PropertyMetadata(null)
	);

	public static readonly DependencyProperty LoadingStatusProperty = LoadingStatusPropertyKey.DependencyProperty;

	public bool IsFileReady {
		get => (bool)GetValue(IsFileReadyProperty);
		private set => SetValue(IsFileReadyPropertyKey, value);
	}

	public static readonly DependencyPropertyKey IsFileReadyPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsFileReady),
		typeof(bool),
		typeof(VideoDisplayer),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsFileReadyProperty = IsFileReadyPropertyKey.DependencyProperty;


	private static readonly List<WeakReference<VideoDisplayer>> activePlayers = [];

	private readonly DispatcherTimer dispatcherTimer;

	private long fileSize = 0;
	private int openedPostId;
	private bool videoOpenRetried;
	private int playerToken;
	private bool playbackShown;
	private bool resumeWhenVisible;
	private bool registered;
	private bool sawPlaying;
	private volatile bool pendingLoopPlay;
	private int mediaTimelineTick;
	private bool syncingVideoDefaults;
	private VideoControlsParameters? hookedVideoControlsParameters;
	private int pendingRestorePostId;
	private long? pendingRestorePositionMs;
	private bool suppressInitialAutoPlay;
	private int consumedRestorePostId;

	private VideoCacheItem? videoCacheItem;
	private IDisposable? videoPin;
	private BitmapCacheItem? previewCacheItem;
	private TagListsService? subscribedTagLists;
	private WindowBase? subscribedHostWindow;
	private Window? lastKnownHostWindow;
	private E621MainViewModel? subscribedMainViewModel;
	private PostsViewModel? subscribedPostsViewModel;
	private bool isBlockedByBlacklist;
	private bool isOccludedByOverlay;
	private bool isRestoringSurface;
	private bool isPausedByPanicBlur;
	private readonly VideoAbLoopState abLoopState = new();
	private long lastAbLoopJumpTickMs;
	private double currentPlaybackSpeed = 1.0;

	public double CurrentPlaybackSpeed {
		get => currentPlaybackSpeed;
		private set {
			double normalized = VideoAbLoopState.NormalizeSpeed(value);
			if (Math.Abs(currentPlaybackSpeed - normalized) > 0.001) {
				currentPlaybackSpeed = normalized;
				Raise(nameof(CurrentPlaybackSpeed));
				RaiseSpeedFlags();
			}
		}
	}

	public bool IsSpeed025 => Math.Abs(currentPlaybackSpeed - 0.25) < 0.01;
	public bool IsSpeed050 => Math.Abs(currentPlaybackSpeed - 0.50) < 0.01;
	public bool IsSpeed075 => Math.Abs(currentPlaybackSpeed - 0.75) < 0.01;
	public bool IsSpeed100 => Math.Abs(currentPlaybackSpeed - 1.00) < 0.01;
	public bool IsSpeed125 => Math.Abs(currentPlaybackSpeed - 1.25) < 0.01;
	public bool IsSpeed150 => Math.Abs(currentPlaybackSpeed - 1.50) < 0.01;
	public bool IsSpeed200 => Math.Abs(currentPlaybackSpeed - 2.00) < 0.01;

	private void RaiseSpeedFlags() {
		Raise(nameof(IsSpeed025));
		Raise(nameof(IsSpeed050));
		Raise(nameof(IsSpeed075));
		Raise(nameof(IsSpeed100));
		Raise(nameof(IsSpeed125));
		Raise(nameof(IsSpeed150));
		Raise(nameof(IsSpeed200));
	}

	public long? AbLoopPointA => abLoopState.PointATicks;
	public long? AbLoopPointB => abLoopState.PointBTicks;
	public bool HasAbLoopPointA => abLoopState.HasPointA;
	public bool IsAbLoopActive => abLoopState.IsActive;

	private void RaiseAbLoopProperties() {
		Raise(nameof(AbLoopPointA));
		Raise(nameof(AbLoopPointB));
		Raise(nameof(HasAbLoopPointA));
		Raise(nameof(IsAbLoopActive));
		clearAbLoopCommand?.RaiseCanExecuteChanged();
	}

	/// <summary>Every video this page opened; their RAM copies are dropped when the page closes.</summary>
	private readonly HashSet<VideoCacheItem> openedVideos = [];
	private bool? publishedPlaying;

	public Player? Player { get; private set; }
	public Config? Config { get; private set; }

	public BitmapImage? PreviewBitmap {
		get;
		private set {
			if (!ReferenceEquals(field, value)) {
				field = value;
				Raise(nameof(PreviewBitmap));
				Raise(nameof(ActivePosterBitmap));
			}
		}
	}

	public BitmapSource? OverlaySnapshotBitmap {
		get;
		private set {
			if (!ReferenceEquals(field, value)) {
				field = value;
				Raise(nameof(OverlaySnapshotBitmap));
				Raise(nameof(ActivePosterBitmap));
			}
		}
	}

	public ImageSource? ActivePosterBitmap => (ImageSource?)OverlaySnapshotBitmap ?? PreviewBitmap;

	internal static bool ComputeOverlayOcclusion(bool hasWindowModalOverlay, DownloadMode downloadMode) =>
		hasWindowModalOverlay || downloadMode != DownloadMode.None;

	internal static bool ShouldPauseOtherPlayer(bool allowSimultaneousPlayback, bool isSameHostWindow) =>
		!allowSimultaneousPlayback || isSameHostWindow;

	private bool IsSimultaneousPlaybackAllowed => VideoControlsParameters?.AllowSimultaneousPlayback == true;

	internal bool IsBlockedByBlacklist => isBlockedByBlacklist;

	public bool IsVideoHostVisible => !AppConfig.SafeMode && !isBlockedByBlacklist && !isOccludedByOverlay;

	public bool ShowPosterImage => !AppConfig.SafeMode && (isBlockedByBlacklist || isOccludedByOverlay || isRestoringSurface || !IsFileReady);

	public VideoDisplayer() {
		LoadingStatus = new BaseFramework.ViewModels.LoadingStatus();
		FlyleafEngine.EnsureStarted();
		InitializeComponent();

		dispatcherTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, Tick, Dispatcher) {
			IsEnabled = false,
		};

		Loaded += VideoDisplayer_Loaded;
		Unloaded += VideoDisplayer_Unloaded;
		IsVisibleChanged += VideoDisplayer_IsVisibleChanged;
		DataContextChanged += VideoDisplayer_DataContextChanged;
		FlyleafHost.SurfaceCreated += FlyleafHost_SurfaceOrOverlayCreated;
		FlyleafHost.OverlayCreated += FlyleafHost_SurfaceOrOverlayCreated;
		FlyleafHost.Loaded += FlyleafHost_Loaded;
	}

	private void FlyleafHost_SurfaceOrOverlayCreated(object? sender, EventArgs e) {
		if (!IsLoaded) {
			return;
		}
		AttachSurfaceHooks();
		if (playbackShown && IsVisible && !isBlockedByBlacklist) {
			ShowSurface();
		}
	}

	private void FlyleafHost_Loaded(object sender, RoutedEventArgs e) {
		AttachSurfaceHooks();
		if (playbackShown && IsVisible && !isBlockedByBlacklist) {
			ShowSurface();
		}
	}

	private void VideoDisplayer_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (IsLoaded) {
			SubscribeOverlaySources();
			RefreshOverlayOcclusionState();
		}
	}

	private void VideoDisplayer_Loaded(object sender, RoutedEventArgs e) {
		if (hookedVideoControlsParameters == null && VideoControlsParameters != null) {
			HookVideoControlsParameters(null, VideoControlsParameters);
		}
		if (Window.GetWindow(this) is { } hostWindow) {
			lastKnownHostWindow = hostWindow;
		}
		SubscribeHostWindow();
		SubscribeTagLists();
		SubscribeOverlaySources();
		RefreshBlacklistState();
		RefreshOverlayOcclusionState();
		LoadPreviewPoster(Post);
		AttachSurfaceHooks();
		if (IsVisible && !isBlockedByBlacklist) {
			ShowPlayback();
		}
	}

	private void SubscribeOverlaySources() {
		PostsViewModel? postsVm = (DataContext as PostDetailViewModel)?.ParentViewModel
			?? VisualHelper.GetParent<PostsView>(this)?.DataContext as PostsViewModel;
		if (!ReferenceEquals(subscribedPostsViewModel, postsVm)) {
			if (subscribedPostsViewModel != null) {
				subscribedPostsViewModel.PropertyChanged -= PostsViewModel_PropertyChanged;
			}
			subscribedPostsViewModel = postsVm;
			if (subscribedPostsViewModel != null) {
				subscribedPostsViewModel.PropertyChanged += PostsViewModel_PropertyChanged;
			}
		}

		E621MainViewModel? mainVm = postsVm?.TabItem.ParentViewModel
			?? VisualHelper.GetParent<E621MainView>(this)?.DataContext as E621MainViewModel;
		if (!ReferenceEquals(subscribedMainViewModel, mainVm)) {
			if (subscribedMainViewModel != null) {
				subscribedMainViewModel.PropertyChanged -= MainViewModel_PropertyChanged;
			}
			subscribedMainViewModel = mainVm;
			if (subscribedMainViewModel != null) {
				subscribedMainViewModel.PropertyChanged += MainViewModel_PropertyChanged;
			}
		}
	}

	private void UnsubscribeOverlaySources() {
		if (subscribedPostsViewModel != null) {
			subscribedPostsViewModel.PropertyChanged -= PostsViewModel_PropertyChanged;
			subscribedPostsViewModel = null;
		}
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged -= MainViewModel_PropertyChanged;
			subscribedMainViewModel = null;
		}
	}

	private void MainViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(E621MainViewModel.HasWindowModalOverlay)
			or nameof(E621MainViewModel.IsTabSwitcherVisible)
			or nameof(E621MainViewModel.IsShortcutCheatSheetVisible)
			or nameof(E621MainViewModel.IsPanicBlurActive)) {
			RefreshOverlayOcclusionState();
		}
	}

	private void PostsViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(PostsViewModel.DownloadMode)) {
			RefreshOverlayOcclusionState();
		}
	}

	private BitmapSource? TryCaptureVideoFrameSnapshot() {
		if (Player == null || !IsFileReady || isBlockedByBlacklist) {
			return null;
		}
		try {
			BitmapSource? snapshot = Player.TakeSnapshotToBitmapSource();
			if (snapshot != null && snapshot.CanFreeze && !snapshot.IsFrozen) {
				snapshot.Freeze();
			}
			return snapshot;
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			return null;
		}
	}

	private void RefreshOverlayOcclusionState() {
		bool hasWindowModal = subscribedMainViewModel?.HasWindowModalOverlay == true;
		DownloadMode downloadMode = subscribedPostsViewModel?.DownloadMode ?? DownloadMode.None;
		bool occluded = ComputeOverlayOcclusion(hasWindowModal, downloadMode);

		if (occluded && !isOccludedByOverlay) {
			if (IsLoaded && IsVisible) {
				BitmapSource? snapshot = TryCaptureVideoFrameSnapshot();
				if (snapshot != null) {
					OverlaySnapshotBitmap = snapshot;
				}
			}
			isRestoringSurface = false;
			isOccludedByOverlay = true;
			ReclaimFocusFromFlyleafIfNeeded();
			Raise(nameof(ShowPosterImage));
			Raise(nameof(IsVideoHostVisible));
			HideSurface();
		} else if (!occluded && isOccludedByOverlay) {
			isOccludedByOverlay = false;
			bool canShowLiveSurface = playbackShown && IsLoaded && IsVisible && !isBlockedByBlacklist && !AppConfig.SafeMode;
			isRestoringSurface = canShowLiveSurface && OverlaySnapshotBitmap != null;
			Raise(nameof(IsVideoHostVisible));
			Raise(nameof(ShowPosterImage));
			if (canShowLiveSurface) {
				ShowSurface();
				_ = Dispatcher.BeginInvoke(() => {
					if (!isOccludedByOverlay) {
						ShowSurface();
						if (isRestoringSurface || OverlaySnapshotBitmap != null) {
							isRestoringSurface = false;
							OverlaySnapshotBitmap = null;
							Raise(nameof(ShowPosterImage));
						}
					}
				}, DispatcherPriority.Loaded);
			} else {
				isRestoringSurface = false;
				OverlaySnapshotBitmap = null;
				Raise(nameof(ShowPosterImage));
			}
		}

		if (subscribedMainViewModel?.IsPanicBlurActive == true) {
			if (!isPausedByPanicBlur && playbackShown && Player != null) {
				bool playing = IsPlayerPlaying(Player);
				if (playing || pendingLoopPlay) {
					isPausedByPanicBlur = true;
					pendingLoopPlay = false;
					if (playing) {
						Player.Pause();
					}
					sawPlaying = false;
					PublishPlaying(false);
					WindowsMediaSession.Update(this, claim: false);
				}
			}
		} else if (isPausedByPanicBlur) {
			isPausedByPanicBlur = false;
			if (playbackShown && IsLoaded && IsVisible && !isBlockedByBlacklist) {
				PlayExclusive();
			} else {
				resumeWhenVisible = true;
			}
		}
	}

	private void SubscribeHostWindow() {
		WindowBase? host = Window.GetWindow(this) as WindowBase;
		if (host != null) {
			lastKnownHostWindow = host;
		}
		if (ReferenceEquals(subscribedHostWindow, host)) {
			return;
		}
		UnsubscribeHostWindow();
		subscribedHostWindow = host;
		if (subscribedHostWindow != null) {
			subscribedHostWindow.FullScreenChanged += HostWindow_FullScreenChanged;
			subscribedHostWindow.ImmersiveFullScreenChanged += HostWindow_FullScreenChanged;
		}
	}

	private void UnsubscribeHostWindow() {
		if (subscribedHostWindow != null) {
			subscribedHostWindow.FullScreenChanged -= HostWindow_FullScreenChanged;
			subscribedHostWindow.ImmersiveFullScreenChanged -= HostWindow_FullScreenChanged;
			subscribedHostWindow = null;
		}
	}

	private void HostWindow_FullScreenChanged(object? sender, bool isFullScreen) {
		AttachSurfaceHooks();
		if (playbackShown && IsLoaded && IsVisible && !isBlockedByBlacklist) {
			ShowSurface();
			_ = Dispatcher.BeginInvoke(ShowSurface, DispatcherPriority.Loaded);
		}
	}

	private void HookVideoControlsParameters(VideoControlsParameters? oldParams, VideoControlsParameters? newParams) {
		if (oldParams != null) {
			oldParams.PropertyChanged -= VideoControlsParameters_PropertyChanged;
		}
		hookedVideoControlsParameters = newParams;
		if (newParams != null) {
			newParams.PropertyChanged += VideoControlsParameters_PropertyChanged;
			ApplyGlobalPlaybackDefaultsToPlayer();
		}
	}

	private void VideoControlsParameters_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (VideoControlsParameters == null) {
			return;
		}
		if (e.PropertyName == nameof(VideoControlsParameters.AllowSimultaneousPlayback)) {
			if (!VideoControlsParameters.AllowSimultaneousPlayback) {
				EnforceSingleActivePlayer();
			}
			return;
		}
		if (syncingVideoDefaults || Player == null) {
			return;
		}
		if (e.PropertyName is nameof(VideoControlsParameters.Volume)
			or nameof(VideoControlsParameters.IsMuted)
			or nameof(VideoControlsParameters.LoopPlayback)
			or nameof(VideoControlsParameters.PlaybackSpeed)) {
			if (VideoControlsParameters.AllowSimultaneousPlayback && VideoControlsParameters.IsUpdatingFromPlayerInstance) {
				return;
			}
			ApplyGlobalPlaybackDefaultsToPlayer();
		}
	}

	private void ApplyGlobalPlaybackDefaultsToPlayer() {
		if (Player == null || VideoControlsParameters == null) {
			return;
		}
		syncingVideoDefaults = true;
		try {
			if (Player.LoopPlayback != VideoControlsParameters.LoopPlayback) {
				Player.LoopPlayback = VideoControlsParameters.LoopPlayback;
			}
			int vol = Math.Clamp(VideoControlsParameters.Volume, 0, 100);
			if (Player.Audio.Volume != vol) {
				Player.Audio.Volume = vol;
			}
			if (Player.Audio.Mute != VideoControlsParameters.IsMuted) {
				Player.Audio.Mute = VideoControlsParameters.IsMuted;
			}
			double targetSpeed = VideoAbLoopState.NormalizeSpeed(VideoControlsParameters.PlaybackSpeed);
			if (Math.Abs(Player.Speed - targetSpeed) > 0.005) {
				Player.Speed = targetSpeed;
			}
			CurrentPlaybackSpeed = Player.Speed > 0 ? Player.Speed : targetSpeed;
		} finally {
			syncingVideoDefaults = false;
		}
	}

	private void TryApplyRestoreState() {
		if (Post is not { } post || RestoreState is not { } state || state.PostId != post.ID || consumedRestorePostId == post.ID) {
			return;
		}

		pendingRestorePostId = post.ID;
		pendingRestorePositionMs = state.VideoPositionMs;
		suppressInitialAutoPlay = true;

		// If the video already opened before RestoreState bound, pause and seek to the saved position now.
		if (IsFileReady && Player != null && openedPostId == post.ID) {
			consumedRestorePostId = post.ID;
			suppressInitialAutoPlay = false;
			long? targetMs = pendingRestorePositionMs;
			pendingRestorePositionMs = null;
			pendingLoopPlay = false;
			resumeWhenVisible = false;
			Player.Pause();
			PublishPlaying(false);
			if (targetMs is long ms and > 0) {
				long clampedMs = Player.Duration > 0
					? Math.Clamp(ms, 0, Math.Max(0, (Player.Duration / TimeSpan.TicksPerMillisecond) - 50))
					: ms;
				Player.Seek((int)Math.Min(int.MaxValue, clampedMs), forward: false);
				QuickProgressBar.Value = clampedMs * TimeSpan.TicksPerMillisecond;
			} else {
				Player.Seek(0, forward: false);
				QuickProgressBar.Value = 0;
			}
			WindowsMediaSession.Update(this, claim: false);
		}
	}

	internal long? CapturePositionMs(int postId) {
		if (Post?.ID != postId) {
			return null;
		}
		if (pendingRestorePostId == postId && pendingRestorePositionMs is long pending) {
			return pending;
		}
		if (Player != null && Player.Duration > 0) {
			return Math.Max(0, Player.CurTime / TimeSpan.TicksPerMillisecond);
		}
		if (consumedRestorePostId != postId && RestoreState is { } state && state.PostId == postId) {
			return state.VideoPositionMs;
		}
		return null;
	}

	private void VideoDisplayer_Unloaded(object sender, RoutedEventArgs e) {
		Window? hostWindow = ResolveHostWindow();
		HookVideoControlsParameters(hookedVideoControlsParameters, null);
		UnsubscribeHostWindow();
		UnsubscribeTagLists();
		UnsubscribeOverlaySources();
		isRestoringSurface = false;
		isPausedByPanicBlur = false;
		OverlaySnapshotBitmap = null;
		UnbindPreviewPoster();
		ReleasePlayer(hostWindow);
		lastKnownHostWindow = null;
	}

	private void VideoDisplayer_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (IsVisible && IsLoaded) {
			SubscribeOverlaySources();
			RefreshBlacklistState();
			RefreshOverlayOcclusionState();
			if (!isBlockedByBlacklist) {
				ShowPlayback();
			}
		} else {
			HidePlayback();
		}
	}

	private void OnPostOrModuleChanged() {
		isPausedByPanicBlur = false;
		isRestoringSurface = false;
		OverlaySnapshotBitmap = null;
		if (IsLoaded) {
			SubscribeTagLists();
		}
		RefreshBlacklistState();
		LoadPreviewPoster(Post);
		if (isBlockedByBlacklist) {
			HidePlayback();
			return;
		}
		Update();
	}

	private void SubscribeTagLists() {
		TagListsService? service = ModuleType is { } module ? TagListsService.Get(module) : null;
		if (ReferenceEquals(subscribedTagLists, service)) {
			return;
		}
		UnsubscribeTagLists();
		subscribedTagLists = service;
		if (subscribedTagLists != null) {
			subscribedTagLists.Changed += OnTagListsChanged;
		}
	}

	private void UnsubscribeTagLists() {
		if (subscribedTagLists != null) {
			subscribedTagLists.Changed -= OnTagListsChanged;
			subscribedTagLists = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) {
		bool wasBlocked = isBlockedByBlacklist;
		RefreshBlacklistState();
		if (isBlockedByBlacklist) {
			if (!wasBlocked) {
				HidePlayback();
				WindowsMediaSession.Close(this);
			}
		} else if (wasBlocked && IsLoaded && IsVisible) {
			ShowPlayback();
			if (IsFileReady) {
				PlayExclusive();
			} else if (!LoadingStatus.ShowLoading) {
				Update(Post);
			}
		}
	}

	private void RefreshBlacklistState() {
		bool blocked = false;
		if (Post != null && ModuleType is { } module) {
			TagListsService service = TagListsService.Get(module);
			blocked = service.Evaluate(Post).IsBlacklisted && !service.IsRevealed(Post.ID);
		}
		if (isBlockedByBlacklist != blocked) {
			isBlockedByBlacklist = blocked;
			if (blocked) {
				ReclaimFocusFromFlyleafIfNeeded();
			}
			Raise(nameof(IsVideoHostVisible));
			Raise(nameof(ShowPosterImage));
			if (blocked) {
				WindowsMediaSession.Close(this);
			}
		}
	}

	private void LoadPreviewPoster(E621Post? post) {
		UnbindPreviewPoster();
		if (post is null) {
			PreviewBitmap = null;
			return;
		}

		string? url = post.Sample?.URL.IsNotBlank() == true ? post.Sample.URL : post.Preview?.URL;
		string variant = post.Sample?.URL.IsNotBlank() == true ? E621MediaCacheKeys.Sample : E621MediaCacheKeys.Preview;
		if (url.IsBlank()) {
			PreviewBitmap = null;
			return;
		}

		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, variant, url));
		if (item.IsNull) {
			PreviewBitmap = null;
			return;
		}

		previewCacheItem = item;
		BitmapImage? existing = item.Image ?? item.GifImage?.GetPreviewBitmap();
		if (existing != null) {
			PreviewBitmap = existing;
			return;
		}

		PreviewBitmap = null;
		item.Updated += PreviewPoster_Updated;
		if (!item.HasCompleted && !item.HasError) {
			item.Initialize(MediaDownloadPriority.Visible);
		}
	}

	private void PreviewPoster_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted) {
			return;
		}
		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => PreviewPoster_Updated(sender, args));
			return;
		}
		if (!ReferenceEquals(sender, previewCacheItem)) {
			return;
		}
		PreviewBitmap = sender.Image ?? sender.GifImage?.GetPreviewBitmap();
	}

	private void UnbindPreviewPoster() {
		previewCacheItem?.Updated -= PreviewPoster_Updated;
		previewCacheItem = null;
	}

	private void SetFileReady(bool ready) {
		IsFileReady = ready;
		Raise(nameof(ShowPosterImage));
	}

	private void ShowPlayback() {
		if (isBlockedByBlacklist) {
			return;
		}
		if (playbackShown && Player != null) {
			AttachSurfaceHooks();
			ShowSurface();
			return;
		}

		playbackShown = true;
		bool created = Player == null;
		EnsurePlayer();
		ShowSurface();
		if (!dispatcherTimer.IsEnabled) {
			dispatcherTimer.Start();
		}
		if (created) {
			if (!LoadingStatus.ShowLoading) {
				Update(Post);
			}
			return;
		}

		// The player and its position stay. Resume only when this page was playing before it was hidden.
		if (resumeWhenVisible) {
			PlayExclusive();
		}
		WindowsMediaSession.Update(this, claim: true);
	}

	private void HidePlayback() {
		if (!playbackShown) {
			return;
		}

		SetAutoHideCursor(false);
		playbackShown = false;
		isRestoringSurface = false;
		if (!isOccludedByOverlay) {
			OverlaySnapshotBitmap = null;
		}
		if (isPausedByPanicBlur) {
			resumeWhenVisible = true;
			isPausedByPanicBlur = false;
		}
		if (Player != null) {
			bool playing = IsPlayerPlaying(Player);
			if (playing || pendingLoopPlay || Player.Status is Status.Paused or Status.Ended or Status.Stopped) {
				resumeWhenVisible = resumeWhenVisible || playing || pendingLoopPlay;
			}
			pendingLoopPlay = false;
			if (playing) {
				Player.Pause();
			}
		} else {
			pendingLoopPlay = false;
		}

		dispatcherTimer.Stop();
		PublishPlaying(false);
		sawPlaying = false;
		HideSurface();
		WindowsMediaSession.Update(this, claim: false);
	}

	private void PlayExclusive() {
		if (Player == null || !IsVisible || !IsLoaded || isBlockedByBlacklist) {
			resumeWhenVisible = false;
			return;
		}
		if (subscribedMainViewModel?.IsPanicBlurActive == true) {
			isPausedByPanicBlur = true;
			resumeWhenVisible = true;
			return;
		}

		PauseOthers();
		Player.Play();
		resumeWhenVisible = true;
		PublishPlaying(true);
		WindowsMediaSession.Update(this, claim: true);
	}

	private void PauseOthers() {
		bool allowSimultaneous = IsSimultaneousPlaybackAllowed;
		Window? myWindow = Window.GetWindow(this);
		for (int i = activePlayers.Count - 1; i >= 0; i--) {
			if (!activePlayers[i].TryGetTarget(out VideoDisplayer? other)) {
				activePlayers.RemoveAt(i);
				continue;
			}
			if (ReferenceEquals(other, this) || other.Player == null || !IsPlayerPlaying(other.Player)) {
				continue;
			}
			bool sameWindow = myWindow != null && ReferenceEquals(myWindow, Window.GetWindow(other));
			if (!ShouldPauseOtherPlayer(allowSimultaneous, sameWindow)) {
				continue;
			}
			other.Player.Pause();
			other.sawPlaying = false;
			other.PublishPlaying(false);
		}
	}

	private static void EnforceSingleActivePlayer() {
		List<VideoDisplayer> playing = [];
		for (int i = activePlayers.Count - 1; i >= 0; i--) {
			if (!activePlayers[i].TryGetTarget(out VideoDisplayer? candidate)) {
				activePlayers.RemoveAt(i);
				continue;
			}
			if (candidate.Player != null && IsPlayerPlaying(candidate.Player)) {
				playing.Add(candidate);
			}
		}

		if (playing.Count <= 1) {
			return;
		}

		VideoDisplayer keeper = playing.FirstOrDefault(p => WindowsMediaSession.IsCurrent(p) && Window.GetWindow(p)?.IsActive == true)
			?? playing.FirstOrDefault(p => Window.GetWindow(p)?.IsActive == true)
			?? playing[^1];
		keeper.PauseOthers();
		WindowsMediaSession.Update(keeper, claim: true);
	}

	internal static VideoDisplayer? FindAnyOtherPlaying(VideoDisplayer? except) {
		for (int i = activePlayers.Count - 1; i >= 0; i--) {
			if (!activePlayers[i].TryGetTarget(out VideoDisplayer? other)) {
				activePlayers.RemoveAt(i);
				continue;
			}
			if (ReferenceEquals(other, except)) {
				continue;
			}
			if (other.IsLoaded && other.IsVisible && !other.isBlockedByBlacklist && other.IsMediaPlaying) {
				return other;
			}
		}
		return null;
	}

	private void RegisterPlayer() {
		if (registered) {
			return;
		}
		registered = true;
		activePlayers.Add(new WeakReference<VideoDisplayer>(this));
	}

	private static bool IsPlayerPlaying(Player player) => player.IsPlaying || player.Status == Status.Playing;

	private void EnsurePlayer() {
		if (Player != null) {
			AttachSurfaceHooks();
			return;
		}

		int token = ++playerToken;
		Config = new Config();
		Player player = new(Config) {
			LoopPlayback = VideoControlsParameters?.LoopPlayback ?? true,
			Stats = false,
		};
		player.Audio.Volume = Math.Clamp(VideoControlsParameters?.Volume ?? 100, 0, 100);
		player.Audio.Mute = VideoControlsParameters?.IsMuted ?? false;
		double initialSpeed = VideoAbLoopState.NormalizeSpeed(VideoControlsParameters?.PlaybackSpeed ?? 1.0);
		player.Speed = initialSpeed;
		CurrentPlaybackSpeed = player.Speed > 0 ? player.Speed : initialSpeed;
		Config.Playback.AutoPlay = false;
		Config.Playback.SeekAccurate = false;

		player.OpenCompleted += (o, e) => {
			if (token != playerToken || e.Error.IsBlank()) {
				return;
			}
			Debug.WriteLine("Player.OpenCompleted" + e.Error);
			Dispatcher.BeginInvoke(() => {
				if (token == playerToken) {
					HandleVideoOpenError(e.Error);
				}
			});
		};
		player.BufferingCompleted += (o, e) => {
			if (token == playerToken && e.Error.IsNotBlank()) {
				Debug.WriteLine("Player.BufferingCompleted" + e.Error);
			}
		};
		// Flyleaf's PausedSeekTask only resumes after a loop seek when Config.Playback.AutoPlay is true,
		// which we keep false so background-tab Open() calls do not auto-play. Resume explicitly once
		// the loop seek finishes (and also handle reverse-playback looping, which Flyleaf skips).
		player.PropertyChanged += (o, e) => {
			if (token != playerToken) {
				return;
			}
			if (e.PropertyName == nameof(Player.LoopPlayback)) {
				if (!syncingVideoDefaults && VideoControlsParameters != null && VideoControlsParameters.LoopPlayback != player.LoopPlayback) {
					syncingVideoDefaults = true;
					try {
						using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
							VideoControlsParameters.LoopPlayback = player.LoopPlayback;
						}
					} finally {
						syncingVideoDefaults = false;
					}
				}
				return;
			}
			if (e.PropertyName != nameof(Player.Status)) {
				return;
			}
			if (player.Status == Status.Ended && IsVisible && IsLoaded && !isBlockedByBlacklist) {
				if (abLoopState.IsActive) {
					pendingLoopPlay = true;
					long jumpTicks = player.ReversePlayback ? abLoopState.PointBTicks!.Value : abLoopState.PointATicks!.Value;
					int jumpMs = (int)Math.Min(int.MaxValue, Math.Max(0, jumpTicks / TimeSpan.TicksPerMillisecond));
					lastAbLoopJumpTickMs = Environment.TickCount64;
					player.Seek(jumpMs, forward: false);
					return;
				}
				if (player.LoopPlayback) {
					pendingLoopPlay = true;
					if (player.ReversePlayback) {
						int endMs = (int)Math.Min(int.MaxValue, Math.Max(0, player.Duration / TimeSpan.TicksPerMillisecond));
						player.Seek(endMs, forward: false);
					}
				}
			}
		};
		player.Audio.PropertyChanged += (o, e) => {
			if (token != playerToken || syncingVideoDefaults || VideoControlsParameters == null) {
				return;
			}
			if (e.PropertyName == nameof(player.Audio.Volume)) {
				int vol = Math.Clamp(player.Audio.Volume, 0, 100);
				if (VideoControlsParameters.Volume != vol) {
					syncingVideoDefaults = true;
					try {
						using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
							VideoControlsParameters.Volume = vol;
						}
					} finally {
						syncingVideoDefaults = false;
					}
				}
			} else if (e.PropertyName == nameof(player.Audio.Mute)) {
				if (VideoControlsParameters.IsMuted != player.Audio.Mute) {
					syncingVideoDefaults = true;
					try {
						using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
							VideoControlsParameters.IsMuted = player.Audio.Mute;
						}
					} finally {
						syncingVideoDefaults = false;
					}
				}
			}
		};
		player.SeekResultCompleted += (o, result) => {
			if (token != playerToken || !pendingLoopPlay) {
				return;
			}
			Dispatcher.BeginInvoke(() => {
				if (token != playerToken || !ReferenceEquals(Player, player) || !pendingLoopPlay) {
					return;
				}
				pendingLoopPlay = false;
				if (!result.Cancelled && result.Milliseconds >= 0 && player.LoopPlayback && IsVisible && IsLoaded && !isBlockedByBlacklist) {
					PlayExclusive();
				}
			});
		};

		Player = player;
		FlyleafHost.Player = player;
		RegisterPlayer();
		AttachSurfaceHooks();
		player.Stop();

		Raise(nameof(Config));
		Raise(nameof(Player));
	}

	private void DisposePlayer() {
		Player? player = Player;
		if (player == null) {
			return;
		}

		playerToken++;
		pendingLoopPlay = false;
		Player = null;
		Config = null;
		FlyleafHost.Player = null;
		try {
			player.Stop();
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
		try {
			player.Dispose();
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
		Raise(nameof(Config));
		Raise(nameof(Player));
	}

	internal void ReleasePlayer(Window? hostOverride = null) {
		Window? hostWindow = hostOverride ?? ResolveHostWindow();
		SetAutoHideCursor(false);
		playbackShown = false;
		resumeWhenVisible = false;
		isPausedByPanicBlur = false;
		isRestoringSurface = false;
		OverlaySnapshotBitmap = null;
		sawPlaying = false;
		dispatcherTimer.Stop();
		videoCacheItem?.Updated -= Item_Updated;
		ReclaimFocusFromFlyleafIfNeeded(hostWindow);
		DetachSurfaceHooks();
		PublishPlaying(false);
		DisposePlayer();
		ReleaseVideoPin();
		videoCacheItem = null;
		SetFileReady(false);
		foreach (VideoCacheItem item in openedVideos) {
			item.ReleaseIfUnused();
		}
		openedVideos.Clear();
		HideSurface(hostWindow);
		WindowsMediaSession.Close(this);
	}

	internal static void ReleaseIn(DependencyObject root) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is VideoDisplayer video) {
				video.ReleasePlayer();
			}
			ReleaseIn(child);
		}
	}

	internal static BitmapSource? TryGetTabVideoSnapshot(DependencyObject? root, int expectedPostId) {
		if (root == null || expectedPostId <= 0) {
			return null;
		}
		VideoDisplayer? displayer = FindForPostIn(root, expectedPostId);
		if (displayer == null || displayer.isBlockedByBlacklist) {
			return null;
		}
		return displayer.OverlaySnapshotBitmap ?? displayer.TryCaptureVideoFrameSnapshot() ?? displayer.PreviewBitmap;
	}

	private static VideoDisplayer? FindForPostIn(DependencyObject root, int expectedPostId) {
		if (root is VideoDisplayer match && match.Post?.ID == expectedPostId) {
			return match;
		}
		if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D) {
			return null;
		}
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (FindForPostIn(child, expectedPostId) is { } found) {
				return found;
			}
		}
		return null;
	}

	internal static event Action<Window, KeyEventArgs>? ForwardedKeyDown;
	internal static event Action<Window, KeyEventArgs>? ForwardedKeyUp;
	internal static event Action<Window, MouseButtonEventArgs>? ForwardedMouseDown;
	internal static event Action<Window>? ForwardedPointerActivity;
	internal event EventHandler? ViewportPointerActivity;

	private Window? hookedSurfaceWindow;
	private Window? hookedOverlayWindow;
	private bool isCursorAutoHidden;

	internal void SetAutoHideCursor(bool hidden) {
		if (isCursorAutoHidden == hidden && !hidden) {
			return;
		}
		isCursorAutoHidden = hidden;
		ApplyWindowCursor(this, hidden);
		if (FlyleafHost.Surface is { } surface) {
			ApplyWindowCursor(surface, hidden);
		}
		if (FlyleafHost.Overlay is { } overlay && !ReferenceEquals(overlay, FlyleafHost.Surface)) {
			ApplyWindowCursor(overlay, hidden);
		}
	}

	private static void ApplyWindowCursor(FrameworkElement element, bool hidden) {
		if (hidden) {
			element.ForceCursor = true;
			element.Cursor = Cursors.None;
		} else {
			element.ForceCursor = false;
			element.ClearValue(CursorProperty);
		}
	}

	internal bool IsPointerOverInteractiveOverlay() {
		if (FlyleafHost.Surface?.ContextMenu?.IsOpen == true) {
			return true;
		}
		if (HasHoveredControlInSubtree(this)) {
			return true;
		}
		if (FlyleafHost.Overlay is { IsVisible: true } overlay && HasHoveredControlInSubtree(overlay)) {
			return true;
		}
		return false;
	}

	private static bool HasHoveredControlInSubtree(DependencyObject root) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is PlaybackControl { IsVisible: true, IsMouseOver: true }
				or LoadingProgresControl { IsVisible: true, IsMouseOver: true }) {
				return true;
			}
			if (HasHoveredControlInSubtree(child)) {
				return true;
			}
		}
		return false;
	}

	[DllImport("user32.dll")]
	private static extern nint GetFocus();

	[DllImport("user32.dll")]
	private static extern nint GetActiveWindow();

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	private Window? ResolveHostWindow() =>
		Window.GetWindow(this) ?? subscribedHostWindow ?? lastKnownHostWindow ?? FlyleafHost.Owner;

	private bool DoesFlyleafOwnFocusOrActivation() {
		nint surfaceHwnd = FlyleafHost.SurfaceHandle;
		nint overlayHwnd = FlyleafHost.OverlayHandle;
		bool MatchesFlyleaf(nint target) =>
			target != 0
			&& ((surfaceHwnd != 0 && (target == surfaceHwnd || WindowBase.IsOwnedByOrChildOf(surfaceHwnd, target)))
				|| (overlayHwnd != 0 && (target == overlayHwnd || WindowBase.IsOwnedByOrChildOf(overlayHwnd, target))));

		if (MatchesFlyleaf(GetFocus()) || MatchesFlyleaf(GetActiveWindow()) || MatchesFlyleaf(GetForegroundWindow())) {
			return true;
		}
		return FlyleafHost.Surface?.IsActive == true
			|| FlyleafHost.Overlay?.IsActive == true
			|| FlyleafHost.Surface?.IsKeyboardFocusWithin == true
			|| FlyleafHost.Overlay?.IsKeyboardFocusWithin == true;
	}

	private void ReclaimFocusFromFlyleafIfNeeded(Window? hostOverride = null, bool forceIfNullFocus = false) {
		Window? hostWindow = hostOverride ?? ResolveHostWindow();
		if (hostWindow == null) {
			return;
		}
		nint focusedHwnd = GetFocus();
		bool flyleafOwnsFocus = DoesFlyleafOwnFocusOrActivation();
		bool nullFocus = focusedHwnd == 0 && (forceIfNullFocus || hostWindow.IsActive);
		if (flyleafOwnsFocus || nullFocus) {
			WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
		}
	}

	private void FlyleafWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (sender is Window { IsVisible: false }) {
			ReclaimFocusFromFlyleafIfNeeded(forceIfNullFocus: true);
		}
	}

	private void AttachSurfaceHooks() {
		if ((Window.GetWindow(this) ?? FlyleafHost.Owner) is { } detectedHost) {
			lastKnownHostWindow = detectedHost;
		}

		Window? currentSurface = FlyleafHost.Surface;
		if (!ReferenceEquals(hookedSurfaceWindow, currentSurface)) {
			if (hookedSurfaceWindow != null) {
				ApplyWindowCursor(hookedSurfaceWindow, hidden: false);
				hookedSurfaceWindow.MouseDown -= Surface_MouseDown;
				hookedSurfaceWindow.MouseDoubleClick -= Surface_MouseDoubleClick;
				hookedSurfaceWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
				hookedSurfaceWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
				hookedSurfaceWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
				hookedSurfaceWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
				hookedSurfaceWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
				hookedSurfaceWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
				hookedSurfaceWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
				hookedSurfaceWindow.ContextMenu = null;
				hookedSurfaceWindow = null;
			}
			if (currentSurface != null) {
				hookedSurfaceWindow = currentSurface;
				hookedSurfaceWindow.MouseDown += Surface_MouseDown;
				hookedSurfaceWindow.MouseDoubleClick += Surface_MouseDoubleClick;
				hookedSurfaceWindow.PreviewKeyDown += FlyleafWindow_PreviewKeyDown;
				hookedSurfaceWindow.PreviewKeyUp += FlyleafWindow_PreviewKeyUp;
				hookedSurfaceWindow.PreviewMouseDown += FlyleafWindow_PreviewMouseDown;
				hookedSurfaceWindow.PreviewMouseMove += FlyleafWindow_PreviewMouseMove;
				hookedSurfaceWindow.PreviewMouseWheel += FlyleafWindow_PreviewMouseWheel;
				hookedSurfaceWindow.PreviewTouchDown += FlyleafWindow_PreviewTouchDown;
				hookedSurfaceWindow.IsVisibleChanged += FlyleafWindow_IsVisibleChanged;
				hookedSurfaceWindow.ContextMenu = CreateContextMenu();
				if (isCursorAutoHidden) {
					ApplyWindowCursor(hookedSurfaceWindow, hidden: true);
				}
			}
		}

		Window? currentOverlay = FlyleafHost.Overlay;
		if (ReferenceEquals(currentOverlay, currentSurface)) {
			currentOverlay = null;
		}
		if (!ReferenceEquals(hookedOverlayWindow, currentOverlay)) {
			if (hookedOverlayWindow != null) {
				ApplyWindowCursor(hookedOverlayWindow, hidden: false);
				hookedOverlayWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
				hookedOverlayWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
				hookedOverlayWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
				hookedOverlayWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
				hookedOverlayWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
				hookedOverlayWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
				hookedOverlayWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
				hookedOverlayWindow = null;
			}
			if (currentOverlay != null) {
				hookedOverlayWindow = currentOverlay;
				hookedOverlayWindow.PreviewKeyDown += FlyleafWindow_PreviewKeyDown;
				hookedOverlayWindow.PreviewKeyUp += FlyleafWindow_PreviewKeyUp;
				hookedOverlayWindow.PreviewMouseDown += FlyleafWindow_PreviewMouseDown;
				hookedOverlayWindow.PreviewMouseMove += FlyleafWindow_PreviewMouseMove;
				hookedOverlayWindow.PreviewMouseWheel += FlyleafWindow_PreviewMouseWheel;
				hookedOverlayWindow.PreviewTouchDown += FlyleafWindow_PreviewTouchDown;
				hookedOverlayWindow.IsVisibleChanged += FlyleafWindow_IsVisibleChanged;
				if (isCursorAutoHidden) {
					ApplyWindowCursor(hookedOverlayWindow, hidden: true);
				}
			}
		}
	}

	private void DetachSurfaceHooks() {
		if (hookedSurfaceWindow != null) {
			ApplyWindowCursor(hookedSurfaceWindow, hidden: false);
			hookedSurfaceWindow.MouseDown -= Surface_MouseDown;
			hookedSurfaceWindow.MouseDoubleClick -= Surface_MouseDoubleClick;
			hookedSurfaceWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
			hookedSurfaceWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
			hookedSurfaceWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
			hookedSurfaceWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
			hookedSurfaceWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
			hookedSurfaceWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
			hookedSurfaceWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
			hookedSurfaceWindow.ContextMenu = null;
			hookedSurfaceWindow = null;
		}
		if (hookedOverlayWindow != null) {
			ApplyWindowCursor(hookedOverlayWindow, hidden: false);
			hookedOverlayWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
			hookedOverlayWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
			hookedOverlayWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
			hookedOverlayWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
			hookedOverlayWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
			hookedOverlayWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
			hookedOverlayWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
			hookedOverlayWindow = null;
		}
	}

	private void FlyleafWindow_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (ResolveHostWindow() is { } hostWindow) {
			ForwardedKeyDown?.Invoke(hostWindow, e);
		}
	}

	private void FlyleafWindow_PreviewKeyUp(object sender, KeyEventArgs e) {
		if (ResolveHostWindow() is { } hostWindow) {
			ForwardedKeyUp?.Invoke(hostWindow, e);
		}
	}

	private void NotifyHostPointerActivity() {
		ViewportPointerActivity?.Invoke(this, EventArgs.Empty);
		if (ResolveHostWindow() is { } hostWindow) {
			ForwardedPointerActivity?.Invoke(hostWindow);
		}
	}

	private Point? videoFileDragOrigin;
	private IInputElement? videoFileDragReference;

	private static bool IsInsideInteractiveVideoOverlay(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = RW.Common.WPF.Helpers.ViewHelper.GetParent(current)) {
			if (current is BaseFramework.Controls.PlaybackControl
				or System.Windows.Controls.Primitives.ButtonBase
				or System.Windows.Controls.Primitives.RangeBase
				or System.Windows.Controls.Primitives.Thumb
				or System.Windows.Controls.Primitives.MenuBase
				or Controls.LoadingProgresControl
				or Controls.BlacklistCover) {
				return true;
			}
		}
		return false;
	}

	private void BeginTrackVideoFileDrag(IInputElement reference, MouseButtonEventArgs e) {
		videoFileDragOrigin = null;
		videoFileDragReference = null;

		if (e.ChangedButton != MouseButton.Left
			|| e.StylusDevice != null
			|| e.ClickCount > 1
			|| isBlockedByBlacklist
			|| Post == null
			|| IsInsideInteractiveVideoOverlay(e.OriginalSource as DependencyObject)) {
			return;
		}

		videoFileDragOrigin = e.GetPosition(reference);
		videoFileDragReference = reference;
	}

	private void ContinueTrackVideoFileDrag(IInputElement reference, DependencyObject dragSource, MouseEventArgs e) {
		if (videoFileDragOrigin is not { } origin || !ReferenceEquals(reference, videoFileDragReference)) {
			return;
		}

		if (e.LeftButton != MouseButtonState.Pressed
			|| e.StylusDevice != null
			|| isBlockedByBlacklist
			|| Post is not { } post) {
			videoFileDragOrigin = null;
			videoFileDragReference = null;
			return;
		}

		if ((e.GetPosition(reference) - origin).Length <= PostFileDragHelper.DragThresholdDip) {
			return;
		}

		videoFileDragOrigin = null;
		videoFileDragReference = null;
		PostFileDragHelper.TryBeginDrag(dragSource, [post], ModuleType ?? Enums.ModuleType.E621, ShowDetailToast);
	}

	private void PosterBorder_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (sender is IInputElement reference) {
			BeginTrackVideoFileDrag(reference, e);
		}
	}

	private void PosterBorder_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (sender is IInputElement reference && sender is DependencyObject dragSource) {
			ContinueTrackVideoFileDrag(reference, dragSource, e);
		}
	}

	private void PosterBorder_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		videoFileDragOrigin = null;
		videoFileDragReference = null;
	}

	private void FlyleafWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		NotifyHostPointerActivity();
		if (sender is IInputElement reference) {
			BeginTrackVideoFileDrag(reference, e);
		}
		if (ShortcutGesture.ToShortcutMouseButton(e.ChangedButton) != ShortcutMouseButton.None
			&& ResolveHostWindow() is { } hostWindow) {
			ForwardedMouseDown?.Invoke(hostWindow, e);
		}
	}

	private void FlyleafWindow_PreviewMouseMove(object sender, MouseEventArgs e) {
		NotifyHostPointerActivity();
		if (sender is IInputElement reference && sender is DependencyObject dragSource) {
			ContinueTrackVideoFileDrag(reference, dragSource, e);
		}
	}

	private void FlyleafWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e) =>
		NotifyHostPointerActivity();

	private void FlyleafWindow_PreviewTouchDown(object? sender, TouchEventArgs e) =>
		NotifyHostPointerActivity();

	internal void TogglePlayPause() {
		if (Player is null || isBlockedByBlacklist) {
			return;
		}
		pendingLoopPlay = false;
		Player.TogglePlayPauseEx();
		if (IsPlayerPlaying(Player)) {
			PauseOthers();
			resumeWhenVisible = true;
		} else {
			resumeWhenVisible = false;
		}
		WindowsMediaSession.Update(this, claim: true);
	}

	internal void SeekBySeconds(double deltaSeconds) {
		if (Player is null || isBlockedByBlacklist || Player.Duration <= 0) {
			return;
		}
		pendingLoopPlay = false;
		long curMs = Player.CurTime / TimeSpan.TicksPerMillisecond;
		long maxMs = Math.Max(0, Player.Duration / TimeSpan.TicksPerMillisecond);
		long targetMs = Math.Clamp(curMs + (long)Math.Round(deltaSeconds * 1000.0), 0, maxMs);
		Player.SeekAccurate((int)Math.Min(int.MaxValue, targetMs));
	}

	internal void StepFrame(int delta) {
		if (Player is null || isBlockedByBlacklist) {
			return;
		}
		pendingLoopPlay = false;
		if (delta < 0) {
			Player.Commands.ShowFramePrev?.Execute(null);
		} else if (delta > 0) {
			Player.Commands.ShowFrameNext?.Execute(null);
		}
	}

	internal void AdjustVolume(int delta) {
		if (Player != null) {
			int targetVol = Math.Clamp(Player.Audio.Volume + delta, 0, 100);
			bool unmute = delta > 0 && Player.Audio.Mute;
			syncingVideoDefaults = true;
			try {
				Player.Audio.Volume = targetVol;
				if (unmute) {
					Player.Audio.Mute = false;
				}
				if (VideoControlsParameters != null) {
					using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
						VideoControlsParameters.Volume = targetVol;
						if (unmute) {
							VideoControlsParameters.IsMuted = false;
						}
					}
				}
			} finally {
				syncingVideoDefaults = false;
			}
		} else if (VideoControlsParameters != null) {
			VideoControlsParameters.Volume = Math.Clamp(VideoControlsParameters.Volume + delta, 0, 100);
			if (delta > 0 && VideoControlsParameters.IsMuted) {
				VideoControlsParameters.IsMuted = false;
			}
		}
	}

	internal void ToggleMute() {
		if (Player != null) {
			bool targetMute = !Player.Audio.Mute;
			syncingVideoDefaults = true;
			try {
				Player.Audio.Mute = targetMute;
				if (VideoControlsParameters != null) {
					using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
						VideoControlsParameters.IsMuted = targetMute;
					}
				}
			} finally {
				syncingVideoDefaults = false;
			}
		} else if (VideoControlsParameters != null) {
			VideoControlsParameters.IsMuted = !VideoControlsParameters.IsMuted;
		}
	}

	internal void ToggleLoop() {
		if (Player != null) {
			bool targetLoop = !Player.LoopPlayback;
			syncingVideoDefaults = true;
			try {
				Player.LoopPlayback = targetLoop;
				if (VideoControlsParameters != null) {
					using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
						VideoControlsParameters.LoopPlayback = targetLoop;
					}
				}
			} finally {
				syncingVideoDefaults = false;
			}
		} else if (VideoControlsParameters != null) {
			VideoControlsParameters.LoopPlayback = !VideoControlsParameters.LoopPlayback;
		}
	}

	internal void ToggleReversePlayback() {
		if (Player != null && !isBlockedByBlacklist) {
			Player.ReversePlayback = !Player.ReversePlayback;
		}
	}

	internal void SetPlaybackSpeed(double speed, bool showToast = false) {
		double normalized = VideoAbLoopState.NormalizeSpeed(speed);
		syncingVideoDefaults = true;
		try {
			if (Player != null) {
				Player.Speed = normalized;
				double actual = Player.Speed > 0 ? Player.Speed : normalized;
				CurrentPlaybackSpeed = actual;
				normalized = CurrentPlaybackSpeed;
			} else {
				CurrentPlaybackSpeed = normalized;
			}

			if (VideoControlsParameters != null) {
				using (VideoControlsParameters.BeginPlayerInstanceUpdate()) {
					VideoControlsParameters.PlaybackSpeed = normalized;
				}
			}
		} finally {
			syncingVideoDefaults = false;
		}

		if (showToast) {
			ShowDetailToast(LocalizationService.Instance.Format(LocKeys.Playback_SpeedChangedToast, VideoAbLoopState.FormatSpeed(normalized)));
		}
	}

	internal void AdjustPlaybackSpeed(int stepDelta) {
		double next = VideoAbLoopState.StepSpeed(CurrentPlaybackSpeed, stepDelta);
		SetPlaybackSpeed(next, showToast: true);
	}

	internal void ResetPlaybackSpeed() => SetPlaybackSpeed(1.0, showToast: true);

	internal void CycleAbLoop() {
		if (Player == null || isBlockedByBlacklist || Player.Duration <= 0) {
			return;
		}

		bool wasActive = abLoopState.IsActive;
		bool hadA = abLoopState.HasPointA;
		if (!abLoopState.CycleAt(Player.CurTime, Player.Duration)) {
			return;
		}

		lastAbLoopJumpTickMs = 0;
		RaiseAbLoopProperties();

		LocalizationService loc = LocalizationService.Instance;
		if (abLoopState.IsActive) {
			ShowDetailToast(loc.FormatNamed(
				LocKeys.Playback_AbLoopSetRangeToast,
				("start", VideoAbLoopState.FormatTimestamp(abLoopState.PointATicks!.Value)),
				("end", VideoAbLoopState.FormatTimestamp(abLoopState.PointBTicks!.Value))));
		} else if (abLoopState.HasPointA && !hadA) {
			ShowDetailToast(loc.FormatNamed(
				LocKeys.Playback_AbLoopSetAToast,
				("start", VideoAbLoopState.FormatTimestamp(abLoopState.PointATicks!.Value))));
		} else if (wasActive || hadA) {
			ShowDetailToast(loc.GetString(LocKeys.Playback_AbLoopClearedToast));
		}
	}

	internal void SetAbLoopPointA() {
		if (Player == null || isBlockedByBlacklist || Player.Duration <= 0) {
			return;
		}
		if (abLoopState.SetPointA(Player.CurTime, Player.Duration)) {
			lastAbLoopJumpTickMs = 0;
			RaiseAbLoopProperties();
			ShowDetailToast(LocalizationService.Instance.FormatNamed(
				LocKeys.Playback_AbLoopSetAToast,
				("start", VideoAbLoopState.FormatTimestamp(abLoopState.PointATicks!.Value))));
		}
	}

	internal void SetAbLoopPointB() {
		if (Player == null || isBlockedByBlacklist || Player.Duration <= 0) {
			return;
		}
		if (abLoopState.SetPointB(Player.CurTime, Player.Duration)) {
			lastAbLoopJumpTickMs = 0;
			RaiseAbLoopProperties();
			ShowDetailToast(LocalizationService.Instance.FormatNamed(
				LocKeys.Playback_AbLoopSetRangeToast,
				("start", VideoAbLoopState.FormatTimestamp(abLoopState.PointATicks!.Value)),
				("end", VideoAbLoopState.FormatTimestamp(abLoopState.PointBTicks!.Value))));
		}
	}

	internal void ClearAbLoop(bool showToast = false) {
		bool hadAny = abLoopState.HasPointA || abLoopState.IsActive;
		abLoopState.Clear();
		lastAbLoopJumpTickMs = 0;
		if (hadAny) {
			RaiseAbLoopProperties();
			if (showToast) {
				ShowDetailToast(LocalizationService.Instance.GetString(LocKeys.Playback_AbLoopClearedToast));
			}
		}
	}

	private void ShowDetailToast(string message) =>
		(DataContext as PostDetailViewModel)?.ParentViewModel?.TabItem.ParentViewModel.ShowToast(message);

	private bool IsAnyPlaybackControlScrubbing =>
		DockedPlaybackControl?.IsScrubbing == true || OverlayPlaybackControl?.IsScrubbing == true;

	private void PlaybackControl_SpeedSelected(object? sender, double speed) => SetPlaybackSpeed(speed, showToast: false);

	private void PlaybackControl_AbLoopCycleRequested(object? sender, EventArgs e) => CycleAbLoop();

	private void PlaybackControl_AbLoopClearRequested(object? sender, EventArgs e) => ClearAbLoop(showToast: true);

	private DelegateCommand<string?>? setPlaybackSpeedCommand;
	public IDelegateCommand SetPlaybackSpeedCommand => setPlaybackSpeedCommand ??= new(param => {
		if (double.TryParse(param, NumberStyles.Any, CultureInfo.InvariantCulture, out double speed)) {
			SetPlaybackSpeed(speed, showToast: false);
		}
	});

	private DelegateCommand? speedDownCommand;
	public IDelegateCommand SpeedDownCommand => speedDownCommand ??= new(() => AdjustPlaybackSpeed(-1));

	private DelegateCommand? speedUpCommand;
	public IDelegateCommand SpeedUpCommand => speedUpCommand ??= new(() => AdjustPlaybackSpeed(1));

	private DelegateCommand? speedResetCommand;
	public IDelegateCommand SpeedResetCommand => speedResetCommand ??= new(ResetPlaybackSpeed);

	private DelegateCommand? cycleAbLoopCommand;
	public IDelegateCommand CycleAbLoopCommand => cycleAbLoopCommand ??= new(CycleAbLoop);

	private DelegateCommand? setAbLoopPointACommand;
	public IDelegateCommand SetAbLoopPointACommand => setAbLoopPointACommand ??= new(SetAbLoopPointA);

	private DelegateCommand? setAbLoopPointBCommand;
	public IDelegateCommand SetAbLoopPointBCommand => setAbLoopPointBCommand ??= new(SetAbLoopPointB);

	private DelegateCommand? clearAbLoopCommand;
	public IDelegateCommand ClearAbLoopCommand => clearAbLoopCommand ??= new(() => ClearAbLoop(showToast: true), () => HasAbLoopPointA || IsAbLoopActive);

	internal void ToggleControlsVisibility() {
		ShowControls = !ShowControls;
	}

	internal bool OpenContextMenu() {
		if (FlyleafHost.Surface?.ContextMenu is { } surfaceMenu) {
			surfaceMenu.PlacementTarget = this;
			surfaceMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Center;
			surfaceMenu.IsOpen = true;
			surfaceMenu.Dispatcher.BeginInvoke(() => {
				LeftHandNavigationHelper.TryHandleOpenContextMenu(surfaceMenu, ShortcutActions.NavDown);
			}, DispatcherPriority.Input);
			return true;
		}
		return LeftHandNavigationHelper.TryOpenContextMenu(this, System.Windows.Controls.Primitives.PlacementMode.Center);
	}

	private void ShowSurface() {
		if ((Window.GetWindow(this) ?? FlyleafHost.Owner) is { } detectedHost) {
			lastKnownHostWindow = detectedHost;
		}
		if (!IsLoaded || !IsVisible || isBlockedByBlacklist || isOccludedByOverlay || AppConfig.SafeMode) {
			return;
		}
		try {
			if (FlyleafHost.Surface is { IsVisible: false } surface) {
				surface.Show();
			}
			if (FlyleafHost.Overlay is { IsVisible: false } overlay && !ReferenceEquals(overlay, FlyleafHost.Surface)) {
				overlay.Show();
			}
			FlyleafHost.InvalidateMeasure();
			FlyleafHost.InvalidateVisual();
			if (Player != null && IsFileReady && !IsPlayerPlaying(Player)) {
				Player.RequestRender();
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
	}

	private void HideSurface(Window? hostOverride = null) {
		try {
			Window? hostWindow = hostOverride ?? ResolveHostWindow();
			bool hadFlyleafFocus = DoesFlyleafOwnFocusOrActivation();
			if (hadFlyleafFocus && hostWindow != null) {
				WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
			}
			FlyleafHost.Overlay?.Hide();
			FlyleafHost.Surface?.Hide();
			if (hostWindow != null && (hadFlyleafFocus || DoesFlyleafOwnFocusOrActivation() || GetFocus() == 0)) {
				WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
				_ = hostWindow.Dispatcher.BeginInvoke(() => {
					WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
				}, DispatcherPriority.Input);
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
	}

	private void PlaybackControl_PlaybackToggled(object? sender, EventArgs e) {
		pendingLoopPlay = false;
		if (Player != null && !isBlockedByBlacklist) {
			if (IsPlayerPlaying(Player)) {
				PauseOthers();
				resumeWhenVisible = true;
			} else {
				resumeWhenVisible = false;
			}
			WindowsMediaSession.Update(this, claim: true);
		}
	}

	private void Surface_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (Player is null || isBlockedByBlacklist) {
			return;
		}

		pendingLoopPlay = false;
		Player.TogglePlayPauseEx();
		if (IsPlayerPlaying(Player)) {
			PauseOthers();
			resumeWhenVisible = true;
		} else {
			resumeWhenVisible = false;
		}
		WindowsMediaSession.Update(this, claim: true);

		Dispatcher.BeginInvoke(() => {
			if (Player is null) {
				return;
			}
			if (Player.Status is Status.Playing) {
				ShowControls = false;
			} else {
				ShowControls = true;
			}
		}, DispatcherPriority.Normal);
	}

	private void Surface_MouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is MouseButton.Left) {
			ShowControls = !ShowControls;
			if (Player != null && !isBlockedByBlacklist) {
				WindowsMediaSession.Update(this, claim: true);
			}
		}
	}

	private void Tick(object? sender, EventArgs e) {
		bool playing = Player != null && IsPlayerPlaying(Player);
		if (playing && !sawPlaying) {
			PauseOthers();
		}
		bool stateChanged = playing != sawPlaying;
		sawPlaying = playing;
		PublishPlaying(playing);
		if (IsVisible && Player != null) {
			if (abLoopState.IsActive && playing && !isBlockedByBlacklist && !IsAnyPlaybackControlScrubbing) {
				long nowMs = Environment.TickCount64;
				long elapsed = lastAbLoopJumpTickMs > 0 ? Math.Max(0, nowMs - lastAbLoopJumpTickMs) : long.MaxValue;
				VideoAbLoopAction action = abLoopState.EvaluateLoopAction(
					Player.CurTime,
					Player.ReversePlayback,
					Player.Status == Status.Ended,
					elapsed);
				if (action == VideoAbLoopAction.JumpToA) {
					lastAbLoopJumpTickMs = nowMs;
					int targetMs = (int)Math.Min(int.MaxValue, Math.Max(0, abLoopState.PointATicks!.Value / TimeSpan.TicksPerMillisecond));
					Player.Seek(targetMs, forward: false);
				} else if (action == VideoAbLoopAction.JumpToB) {
					lastAbLoopJumpTickMs = nowMs;
					int targetMs = (int)Math.Min(int.MaxValue, Math.Max(0, abLoopState.PointBTicks!.Value / TimeSpan.TicksPerMillisecond));
					Player.Seek(targetMs, forward: false);
				}
			}

			Raise("Player.CurTime");
			Raise("CurTime");
			QuickProgressBar.Value = Player.CurTime;
			if (stateChanged || mediaTimelineTick >= 10) {
				mediaTimelineTick = 0;
				WindowsMediaSession.Update(this, claim: false);
			} else {
				mediaTimelineTick++;
			}
		}
	}

	internal bool IsMediaPlaying => Player != null && IsPlayerPlaying(Player);

	internal long MediaPosition => Player?.CurTime ?? 0;

	internal long MediaDuration => Player?.Duration ?? 0;

	internal E621Post? MediaPost => Post;

	internal void PlayFromSystem() {
		if (Player == null || !IsLoaded || !IsVisible || isBlockedByBlacklist) {
			return;
		}
		pendingLoopPlay = false;
		PauseOthers();
		if (Player.Status == Status.Ended) {
			Player.ReplayFromEdge();
		} else {
			Player.Play();
		}
		resumeWhenVisible = true;
		sawPlaying = true;
		PublishPlaying(true);
		WindowsMediaSession.Update(this, claim: true);
	}

	internal void PauseFromSystem() {
		if (Player == null) {
			return;
		}
		pendingLoopPlay = false;
		Player.Pause();
		resumeWhenVisible = false;
		sawPlaying = false;
		PublishPlaying(false);
		WindowsMediaSession.Update(this, claim: true);
	}

	internal void SeekFromSystem(TimeSpan position) {
		if (Player == null || Player.Duration <= 0) {
			return;
		}
		long ticks = Math.Clamp(position.Ticks, 0, Player.Duration);
		Player.CurTime = ticks;
		mediaTimelineTick = 0;
		WindowsMediaSession.Update(this, claim: true);
	}

	private void PublishPlaying(bool playing) {
		if (publishedPlaying == playing) {
			return;
		}
		publishedPlaying = playing;
		if (VisualHelper.GetParent<PostDetailView>(this)?.DataContext is PostDetailViewModel detail) {
			detail.ParentViewModel?.SetDetailVideoPlaying(playing);
		}
	}

	private void Update() => Update(Post);

	private void Update(E621Post? post) {
		if (Player is null || isBlockedByBlacklist) {
			return;
		}

		videoCacheItem?.Updated -= Item_Updated;
		videoCacheItem = null;

		ClearVideo();
		ReleaseVideoPin();

		if (post is null || !post.GetFileType().IsVideo()) {
			ClearAbLoop();
			SetFileReady(false);
			LoadingStatus.Done();
			return;
		}

		SetFileReady(false);
		fileSize = post.File?.Size ?? 0;
		if (openedPostId != post.ID) {
			ClearAbLoop();
			openedPostId = post.ID;
			videoOpenRetried = false;
			if (pendingRestorePostId != post.ID) {
				pendingRestorePostId = 0;
				pendingRestorePositionMs = null;
				suppressInitialAutoPlay = false;
			}
		}
		TryApplyRestoreState();

		string? url = post.File?.URL;
		if (url != null && post.File != null) {
			LoadingStatus.Initialize();

			videoCacheItem = VideoCacheService.Get(url, post.File.Size, E621MediaCacheKeys.For(post, E621MediaCacheKeys.File, url));
			if (videoCacheItem.IsNull) {
				LoadingStatus.ErrorClose(LocalizationService.Instance.GetString(LocKeys.E621_Media_InvalidMediaUrl));
				return;
			}
			openedVideos.Add(videoCacheItem);

			// Subscribe BEFORE Initialize so fast synchronous/background completion cannot slip between calls.
			videoCacheItem.Updated += Item_Updated;
			videoCacheItem.Initialize(MediaDownloadPriority.Critical);

			if (videoCacheItem.HasCompleted && !IsFileReady) {
				videoCacheItem.Updated -= Item_Updated;
				OpenCached(videoCacheItem);
				LoadingStatus.Done();
				SetFileReady(true);
			}
		} else {
			LoadingStatus.ErrorClose(LocalizationService.Instance.GetString(LocKeys.E621_Media_NoVideoUrl));
		}
	}

	private void Item_Updated(VideoCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => Item_Updated(sender, args), DispatcherPriority.Loaded);
			return;
		}

		if (Player == null || !ReferenceEquals(sender, videoCacheItem)) {
			return;
		}

		if (args.HasCompleted) {
			sender.Updated -= Item_Updated;
			if (IsFileReady) {
				return;
			}
			LoadingStatus.Done();
			OpenCached(sender);
			SetFileReady(true);
		} else if (args.HasError) {
			LoadingStatus.Error(LocalizationService.Instance.Format(LocKeys.E621_Media_LoadingErrorFormat, args.Exception?.Message ?? string.Empty));
		} else {
			double progress = args.Progress / 100d;
			long downloaded = (long)(fileSize * (args.Progress / 100d));
			string downloadInfo = $"{downloaded.FileSizeToKB()} / {fileSize.FileSizeToKB()}";

			LoadingStatus.SetProgress(progress, downloadInfo);
		}
	}

	private void HandleVideoOpenError(string error) {
		VideoCacheItem? item = videoCacheItem;
		if (item?.LocalPath.IsNotBlank() != true || videoOpenRetried) {
			LoadingStatus.Error(error);
			SetFileReady(false);
			return;
		}

		videoOpenRetried = true;
		item.DiscardDisk();
		Update();
	}

	private void OpenCached(VideoCacheItem item) {
		if (Player == null || isBlockedByBlacklist) {
			return;
		}
		if (item.LocalPath.IsNotBlank()) {
			_ = Player.Open(item.LocalPath);
			AfterMediaOpened();
			return;
		}

		MemoryStream? stream = item.CreateReadStream();
		if (stream != null) {
			ReleaseVideoPin();
			videoPin = item.Pin();
			SetVideo(stream);
		}
	}

	private void ReleaseVideoPin() {
		videoPin?.Dispose();
		videoPin = null;
	}

	private void SetVideo(MemoryStream? memoryStream) {
		if (memoryStream is null || Player == null) {
			return;
		}
		_ = Player.Open(memoryStream);
		AfterMediaOpened();
	}

	private void AfterMediaOpened() {
		if (Player == null) {
			return;
		}

		ApplyGlobalPlaybackDefaultsToPlayer();

		if (suppressInitialAutoPlay && Post?.ID == pendingRestorePostId) {
			consumedRestorePostId = Post.ID;
			suppressInitialAutoPlay = false;
			long? targetMs = pendingRestorePositionMs;
			pendingRestorePositionMs = null;
			pendingLoopPlay = false;
			resumeWhenVisible = false;
			PublishPlaying(false);
			if (targetMs is long ms and > 0) {
				long clampedMs = Player.Duration > 0
					? Math.Clamp(ms, 0, Math.Max(0, (Player.Duration / TimeSpan.TicksPerMillisecond) - 50))
					: ms;
				Player.Seek((int)Math.Min(int.MaxValue, clampedMs), forward: false);
				QuickProgressBar.Value = clampedMs * TimeSpan.TicksPerMillisecond;
			} else {
				Player.Seek(0, forward: false);
				QuickProgressBar.Value = 0;
			}
			WindowsMediaSession.Update(this, claim: false);
			return;
		}

		PlayExclusive();
	}

	private void ClearVideo() {
		pendingLoopPlay = false;
		Player?.Stop();
		PublishPlaying(false);
		//Player?.Open(null);
	}


	private DelegateCommand? reloadCommand;
	public IDelegateCommand ReloadCommand => reloadCommand ??= new(Reload);
	private void Reload() {
		ClearVideo();
		videoOpenRetried = false;
		videoCacheItem?.DiscardDisk();
		Update();
	}


	private DelegateCommand? copyFrameCommand;
	public IDelegateCommand CopyFrameCommand => copyFrameCommand ??= new(() => CopyCurrentFrame(), CanCopyCurrentFrame);
	private bool CanCopyCurrentFrame() => !isBlockedByBlacklist && (Player != null || PreviewBitmap != null);

	internal bool CopyCurrentFrame() {
		if (isBlockedByBlacklist) {
			return false;
		}

		BitmapSource? frame = null;
		bool fromVideoFrame = false;
		try {
			if (Player != null && IsFileReady) {
				frame = Player.TakeSnapshotToBitmapSource();
				fromVideoFrame = frame != null;
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}

		frame ??= PreviewBitmap;
		if (frame == null) {
			return false;
		}

		bool copied = PostImageClipboardHelper.CopyBitmapToClipboard(frame);
		if (copied) {
			(DataContext as PostDetailViewModel)?.ParentViewModel?.TabItem.ParentViewModel.ShowToast(
				LocalizationService.Instance.GetString(fromVideoFrame ? LocKeys.E621_Media_CopiedVideoFrame : LocKeys.E621_Clipboard_CopiedVideoPreview));
		}
		return copied;
	}

	private ContextMenu CreateContextMenu() {
		PostDisplayerContextMenu contextMenu = new() {
			IsVideo = true,
		};

		contextMenu.SetBinding(PostDisplayerContextMenu.DisplayerProperty, new Binding() {
			Source = this,
		});
		contextMenu.SetBinding(PostDisplayerContextMenu.VideoDisplayerProperty, new Binding() {
			Source = this,
		});
		contextMenu.SetBinding(PostDisplayerContextMenu.VideoControlsParametersProperty, new Binding(nameof(VideoControlsParameters)) {
			Source = this,
		});

		return contextMenu;
	}

}
