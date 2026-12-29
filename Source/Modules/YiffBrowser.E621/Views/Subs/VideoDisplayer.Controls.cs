using DevExpress.Mvvm;
using FlyleafLib.MediaPlayer;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class VideoDisplayer {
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
