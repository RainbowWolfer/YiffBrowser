using DevExpress.Mvvm;
using RW.Base.WPF.Interfaces;
using System.ComponentModel;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser.BaseFramework.Services;

public interface IVideoControlsService {
	VideoControlsParameters Parameters { get; }
}

internal class VideoControlsService(IAppProfileService appProfileService) : IVideoControlsService, IAppInitialize {
	public string Description => "";
	public int Priority => IntPriority.Normal;

	public VideoControlsParameters Parameters { get; } = new();


	public void AppInitialize(IStatusReport statusReport) {
		Parameters.Apply(appProfileService.Model.VideoControls);
		Parameters.PropertyChanged += Parameters_PropertyChanged;
	}

	private void Parameters_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		Parameters.WriteTo(appProfileService.Model.VideoControls);
		appProfileService.ScheduleSave();
	}

}

public class VideoControlsParameters : BindableBase {

	public VideoControlsParameters() => Apply(new VideoControlsState());

	public void Apply(VideoControlsState state) {
		AlwaysShowControls = state.AlwaysShowControls;
		ControlLocation = state.ControlLocation;
		ShowScrubberBar = state.ShowScrubberBar;
		ScrubberBarLocation = state.ScrubberBarLocation;
		ScrubberBarHeight = Enum.IsDefined(state.ScrubberBarHeight) ? state.ScrubberBarHeight : ScrubberBarHeight.Px1;
		TimeProgressFormat = state.TimeProgressFormat;
		ShowTimeDisplay = state.ShowTimeDisplay;
		NextPreviousFrameButton = state.NextPreviousFrameButton;
		LoopButton = state.LoopButton;
		ReversePlaybackButton = state.ReversePlaybackButton;
		SpeedButton = state.SpeedButton;
		VolumeButton = state.VolumeButton;
		Volume = Math.Clamp(state.Volume, 0, 100);
		IsMuted = state.IsMuted;
		LoopPlayback = state.LoopPlayback;
		PlaybackSpeed = VideoAbLoopState.NormalizeSpeed(state.PlaybackSpeed);
		AllowSimultaneousPlayback = state.AllowSimultaneousPlayback;
	}

	public void WriteTo(VideoControlsState state) {
		state.AlwaysShowControls = AlwaysShowControls;
		state.ControlLocation = ControlLocation;
		state.ShowScrubberBar = ShowScrubberBar;
		state.ScrubberBarLocation = ScrubberBarLocation;
		state.ScrubberBarHeight = ScrubberBarHeight;
		state.TimeProgressFormat = TimeProgressFormat;
		state.ShowTimeDisplay = ShowTimeDisplay;
		state.NextPreviousFrameButton = NextPreviousFrameButton;
		state.LoopButton = LoopButton;
		state.ReversePlaybackButton = ReversePlaybackButton;
		state.SpeedButton = SpeedButton;
		state.VolumeButton = VolumeButton;
		state.Volume = Volume;
		state.IsMuted = IsMuted;
		state.LoopPlayback = LoopPlayback;
		state.PlaybackSpeed = PlaybackSpeed;
		state.AllowSimultaneousPlayback = AllowSimultaneousPlayback;
	}

	public bool AlwaysShowControls {
		get => GetProperty(() => AlwaysShowControls);
		set => SetProperty(() => AlwaysShowControls, value);
	}

	public VerticalPlacement ControlLocation {
		get => GetProperty(() => ControlLocation);
		set => SetProperty(() => ControlLocation, value);
	}

	public bool ShowScrubberBar {
		get => GetProperty(() => ShowScrubberBar);
		set => SetProperty(() => ShowScrubberBar, value);
	}

	public VerticalPlacement ScrubberBarLocation {
		get => GetProperty(() => ScrubberBarLocation);
		set => SetProperty(() => ScrubberBarLocation, value);
	}

	public ScrubberBarHeight ScrubberBarHeight {
		get => GetProperty(() => ScrubberBarHeight);
		set {
			ScrubberBarHeight normalized = Enum.IsDefined(value) ? value : ScrubberBarHeight.Px1;
			if (SetProperty(() => ScrubberBarHeight, normalized)) {
				RaisePropertyChanged(() => ScrubberBarPixelHeight);
			}
		}
	}

	public double ScrubberBarPixelHeight => (double)ScrubberBarHeight;

	public TimeProgressFormat TimeProgressFormat {
		get => GetProperty(() => TimeProgressFormat);
		set => SetProperty(() => TimeProgressFormat, value);
	}

	public bool ShowTimeDisplay {
		get => GetProperty(() => ShowTimeDisplay);
		set => SetProperty(() => ShowTimeDisplay, value);
	}

	public bool NextPreviousFrameButton {
		get => GetProperty(() => NextPreviousFrameButton);
		set => SetProperty(() => NextPreviousFrameButton, value);
	}

	public bool LoopButton {
		get => GetProperty(() => LoopButton);
		set => SetProperty(() => LoopButton, value);
	}

	public bool ReversePlaybackButton {
		get => GetProperty(() => ReversePlaybackButton);
		set => SetProperty(() => ReversePlaybackButton, value);
	}

	public bool SpeedButton {
		get => GetProperty(() => SpeedButton);
		set => SetProperty(() => SpeedButton, value);
	}

	public bool VolumeButton {
		get => GetProperty(() => VolumeButton);
		set => SetProperty(() => VolumeButton, value);
	}

	public int Volume {
		get => GetProperty(() => Volume);
		set => SetProperty(() => Volume, Math.Clamp(value, 0, 100));
	}

	public bool IsMuted {
		get => GetProperty(() => IsMuted);
		set => SetProperty(() => IsMuted, value);
	}

	public bool LoopPlayback {
		get => GetProperty(() => LoopPlayback);
		set => SetProperty(() => LoopPlayback, value);
	}

	public double PlaybackSpeed {
		get => GetProperty(() => PlaybackSpeed);
		set => SetProperty(() => PlaybackSpeed, VideoAbLoopState.NormalizeSpeed(value));
	}

	public bool AllowSimultaneousPlayback {
		get => GetProperty(() => AllowSimultaneousPlayback);
		set => SetProperty(() => AllowSimultaneousPlayback, value);
	}

	private int playerLocalUpdateDepth;

	public bool IsUpdatingFromPlayerInstance => Volatile.Read(ref playerLocalUpdateDepth) > 0;

	public IDisposable BeginPlayerInstanceUpdate() {
		Interlocked.Increment(ref playerLocalUpdateDepth);
		return new PlayerInstanceUpdateScope(this);
	}

	private sealed class PlayerInstanceUpdateScope(VideoControlsParameters owner) : IDisposable {
		private VideoControlsParameters? target = owner;

		public void Dispose() {
			if (Interlocked.Exchange(ref target, null) is { } t) {
				Interlocked.Decrement(ref t.playerLocalUpdateDepth);
			}
		}
	}

}