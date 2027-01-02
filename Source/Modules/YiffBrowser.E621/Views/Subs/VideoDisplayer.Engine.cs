using FlyleafLib;
using FlyleafLib.MediaPlayer;
using RW.Common.Helpers;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class VideoDisplayer {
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
			videoCacheItem.AttachLocalFileResolver(E621MediaCacheKeys.CreateDownloadedFileResolver(ModuleType, post.ID));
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
			long totalBytes = args.TotalBytes > 0 ? args.TotalBytes : fileSize;
			double? progress = args.Stage == CacheLoadingStage.Downloading && totalBytes > 0
				? (args.BytesReceived > 0
					? Math.Clamp(args.BytesReceived / (double)totalBytes, 0.0, 1.0)
					: args.Progress / 100d)
				: null;
			CacheLoadingModel displayModel = totalBytes > 0 && args.TotalBytes <= 0
				? args with { TotalBytes = totalBytes }
				: args;

			LoadingStatus.SetProgress(progress, displayModel.FormatStageText(includePercent: false));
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
}
