using DevExpress.Mvvm;
using FlyleafLib.MediaPlayer;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Controls;

public class PlaybackControl : ContentControl, INotifyPropertyChanged {
	private const long PreviewSeekMinIntervalMs = 40;

	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public Player? Player {
		get => (Player?)GetValue(PlayerProperty);
		set => SetValue(PlayerProperty, value);
	}

	public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register(
		nameof(Player),
		typeof(Player),
		typeof(PlaybackControl),
		new PropertyMetadata(null, OnPlayerChanged)
	);

	private static void OnPlayerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PlaybackControl control) {
			control.positionSlider?.CancelScrub();
			control.isScrubbing = false;
			control.wasPlayingBeforeDrag = false;
			control.lastPreviewSeekMs = -1;
			control.NotifyCurTimeFromPlayer();
		}
	}

	public VideoControlsParameters VideoControlsParameters {
		get => (VideoControlsParameters)GetValue(VideoControlsParametersProperty);
		set => SetValue(VideoControlsParametersProperty, value);
	}

	public static readonly DependencyProperty VideoControlsParametersProperty = DependencyProperty.Register(
		nameof(VideoControlsParameters),
		typeof(VideoControlsParameters),
		typeof(PlaybackControl),
		new PropertyMetadata(null)
	);

	public double PlaybackSpeed {
		get => (double)GetValue(PlaybackSpeedProperty);
		set => SetValue(PlaybackSpeedProperty, value);
	}

	public static readonly DependencyProperty PlaybackSpeedProperty = DependencyProperty.Register(
		nameof(PlaybackSpeed),
		typeof(double),
		typeof(PlaybackControl),
		new PropertyMetadata(1.0, OnPlaybackSpeedChanged)
	);

	private static void OnPlaybackSpeedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PlaybackControl control) {
			control.Raise(nameof(PlaybackSpeedText));
			control.Raise(nameof(IsNonDefaultSpeed));
			control.Raise(nameof(IsSpeed025));
			control.Raise(nameof(IsSpeed050));
			control.Raise(nameof(IsSpeed075));
			control.Raise(nameof(IsSpeed100));
			control.Raise(nameof(IsSpeed125));
			control.Raise(nameof(IsSpeed150));
			control.Raise(nameof(IsSpeed200));
		}
	}

	public long? AbLoopPointA {
		get => (long?)GetValue(AbLoopPointAProperty);
		set => SetValue(AbLoopPointAProperty, value);
	}

	public static readonly DependencyProperty AbLoopPointAProperty = DependencyProperty.Register(
		nameof(AbLoopPointA),
		typeof(long?),
		typeof(PlaybackControl),
		new PropertyMetadata(null, OnAbLoopChanged)
	);

	public long? AbLoopPointB {
		get => (long?)GetValue(AbLoopPointBProperty);
		set => SetValue(AbLoopPointBProperty, value);
	}

	public static readonly DependencyProperty AbLoopPointBProperty = DependencyProperty.Register(
		nameof(AbLoopPointB),
		typeof(long?),
		typeof(PlaybackControl),
		new PropertyMetadata(null, OnAbLoopChanged)
	);

	private static void OnAbLoopChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PlaybackControl control) {
			control.Raise(nameof(HasAbLoopPointA));
			control.Raise(nameof(IsAbLoopActive));
			control.Raise(nameof(AbLoopButtonText));
			control.Raise(nameof(AbLoopToolTip));
			control.UpdateAbLoopMarkers();
		}
	}

	public string PlaybackSpeedText => VideoAbLoopState.FormatSpeed(PlaybackSpeed);
	public bool IsNonDefaultSpeed => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 1.0) > 0.005;
	public bool IsSpeed025 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 0.25) < 0.005;
	public bool IsSpeed050 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 0.5) < 0.005;
	public bool IsSpeed075 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 0.75) < 0.005;
	public bool IsSpeed100 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 1.0) < 0.005;
	public bool IsSpeed125 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 1.25) < 0.005;
	public bool IsSpeed150 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 1.5) < 0.005;
	public bool IsSpeed200 => Math.Abs(VideoAbLoopState.NormalizeSpeed(PlaybackSpeed) - 2.0) < 0.005;
	public bool HasAbLoopPointA => AbLoopPointA.HasValue;
	public bool IsAbLoopActive => AbLoopPointA.HasValue && AbLoopPointB.HasValue && AbLoopPointB.Value > AbLoopPointA.Value;
	public string AbLoopButtonText => HasAbLoopPointA && !IsAbLoopActive ? "A-" : "A-B";

	public string AbLoopToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			if (IsAbLoopActive) {
				return loc.FormatNamed(
					LocKeys.Playback_AbLoopActiveToolTip,
					("start", VideoAbLoopState.FormatTimestamp(AbLoopPointA!.Value)),
					("end", VideoAbLoopState.FormatTimestamp(AbLoopPointB!.Value)));
			}
			if (HasAbLoopPointA) {
				return loc.FormatNamed(
					LocKeys.Playback_AbLoopPointAToolTip,
					("start", VideoAbLoopState.FormatTimestamp(AbLoopPointA!.Value)));
			}
			return loc.GetString(LocKeys.Playback_AbLoopToolTip);
		}
	}

	public bool IsScrubbing => isScrubbing;

	public event EventHandler<double>? SpeedSelected;
	public event EventHandler? AbLoopCycleRequested;
	public event EventHandler? AbLoopClearRequested;

	private DelegateCommand<string?>? selectSpeedCommand;
	public IDelegateCommand SelectSpeedCommand => selectSpeedCommand ??= new(param => {
		if (double.TryParse(param, NumberStyles.Any, CultureInfo.InvariantCulture, out double speed)) {
			SpeedSelected?.Invoke(this, VideoAbLoopState.NormalizeSpeed(speed));
		}
	});

	private DelegateCommand? cycleAbLoopCommand;
	public IDelegateCommand CycleAbLoopCommand => cycleAbLoopCommand ??= new(() => AbLoopCycleRequested?.Invoke(this, EventArgs.Empty));

	private DelegateCommand? clearAbLoopCommand;
	public IDelegateCommand ClearAbLoopCommand => clearAbLoopCommand ??= new(() => AbLoopClearRequested?.Invoke(this, EventArgs.Empty));

	public bool IsPlaying => Player != null && Player.IsPlaying;

	public long CurTime {
		get => isScrubbing ? pendingScrubTicks : (Player?.CurTime ?? 0);
		set {
			// Guard against TwoWay Slider coercion / rounding writing back during timer refreshes
			// or outside an active user scrub gesture.
			if (syncingCurTimeFromPlayer || !isScrubbing || Player == null) {
				return;
			}

			long clampedTicks = ClampTicksToDuration(value);
			pendingScrubTicks = clampedTicks;
			UpdatePlayTimeText();
			TryPreviewSeekDuringScrub(clampedTicks);
		}
	}

	public event EventHandler? PlaybackToggled;

	private SliderEx? positionSlider;
	private Border? playTimeBorder;
	private ButtonBase? playButton;
	private ButtonBase? abLoopButton;
	private TextBlock? playTimeText;
	private Canvas? abLoopCanvas;
	private FrameworkElement? abRangeHighlight;
	private FrameworkElement? abMarkerA;
	private FrameworkElement? abMarkerB;

	private bool wasPlayingBeforeDrag;
	private bool isScrubbing;
	private bool syncingCurTimeFromPlayer;
	private long pendingScrubTicks;
	private int lastPreviewSeekMs = -1;
	private long lastPreviewSeekTimestamp;
	private bool? publishedPlaying;

	private readonly DispatcherTimer dispatcherTimer;

	public PlaybackControl() {
		dispatcherTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, Tick, Dispatcher) {
			IsEnabled = false,
		};
		Loaded += (_, _) => dispatcherTimer.IsEnabled = IsVisible;
		Unloaded += (_, _) => {
			positionSlider?.CancelScrub();
			dispatcherTimer.Stop();
		};
		IsVisibleChanged += (_, _) => {
			if (!IsVisible) {
				positionSlider?.CancelScrub();
			}
			dispatcherTimer.IsEnabled = IsVisible;
		};
	}

	private void Tick(object? sender, EventArgs e) {
		if (!IsVisible || Player == null) {
			return;
		}

		bool playing = Player.IsPlaying;
		if (publishedPlaying != playing) {
			publishedPlaying = playing;
			Raise(nameof(IsPlaying));
		}
		if (!isScrubbing) {
			NotifyCurTimeFromPlayer();
		}
		UpdatePlayTimeText();
		UpdateAbLoopMarkers();
	}

	private void NotifyCurTimeFromPlayer() {
		syncingCurTimeFromPlayer = true;
		try {
			Raise(nameof(CurTime));
			Raise("Player.CurTime");
		} finally {
			syncingCurTimeFromPlayer = false;
		}
	}

	public override void OnApplyTemplate() {
		if (positionSlider != null) {
			positionSlider.ScrubStarted -= Slider_ScrubStarted;
			positionSlider.ScrubProgressed -= Slider_ScrubProgressed;
			positionSlider.ScrubCompleted -= Slider_ScrubCompleted;
		}
		if (playTimeBorder != null) {
			playTimeBorder.PreviewMouseDown -= PlayTimeBorder_PreviewMouseDown;
		}
		if (playButton != null) {
			playButton.Click -= PlayButton_Click;
		}
		if (abLoopButton != null) {
			abLoopButton.MouseRightButtonUp -= AbLoopButton_MouseRightButtonUp;
		}
		if (abLoopCanvas != null) {
			abLoopCanvas.SizeChanged -= AbLoopCanvas_SizeChanged;
		}

		base.OnApplyTemplate();

		positionSlider = GetTemplateChild("PositionSlider") as SliderEx;
		if (positionSlider != null) {
			positionSlider.ScrubStarted += Slider_ScrubStarted;
			positionSlider.ScrubProgressed += Slider_ScrubProgressed;
			positionSlider.ScrubCompleted += Slider_ScrubCompleted;
		}

		playTimeBorder = GetTemplateChild("PlayTimeBorder") as Border;
		if (playTimeBorder != null) {
			playTimeBorder.PreviewMouseDown += PlayTimeBorder_PreviewMouseDown;
		}

		playTimeText = GetTemplateChild("PlayTimeText") as TextBlock;
		UpdatePlayTimeText();

		playButton = GetTemplateChild("PlayButton") as ButtonBase;
		if (playButton != null) {
			playButton.Click += PlayButton_Click;
		}

		abLoopButton = GetTemplateChild("AbLoopButton") as ButtonBase;
		if (abLoopButton != null) {
			abLoopButton.MouseRightButtonUp += AbLoopButton_MouseRightButtonUp;
		}

		abLoopCanvas = GetTemplateChild("PART_AbLoopCanvas") as Canvas;
		abRangeHighlight = GetTemplateChild("PART_AbRangeHighlight") as FrameworkElement;
		abMarkerA = GetTemplateChild("PART_AbMarkerA") as FrameworkElement;
		abMarkerB = GetTemplateChild("PART_AbMarkerB") as FrameworkElement;
		if (abLoopCanvas != null) {
			abLoopCanvas.SizeChanged += AbLoopCanvas_SizeChanged;
		}
		UpdateAbLoopMarkers();
	}

	private void AbLoopButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (HasAbLoopPointA || IsAbLoopActive) {
			AbLoopClearRequested?.Invoke(this, EventArgs.Empty);
			e.Handled = true;
		}
	}

	private void AbLoopCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateAbLoopMarkers();

	private void UpdateAbLoopMarkers() {
		if (abLoopCanvas == null || abRangeHighlight == null || abMarkerA == null || abMarkerB == null) {
			return;
		}

		long duration = Player?.Duration ?? 0;
		double trackWidth = abLoopCanvas.ActualWidth;
		if (duration <= 0 || trackWidth < 2 || !AbLoopPointA.HasValue) {
			abRangeHighlight.Visibility = Visibility.Collapsed;
			abMarkerA.Visibility = Visibility.Collapsed;
			abMarkerB.Visibility = Visibility.Collapsed;
			return;
		}

		double ratioA = Math.Clamp(AbLoopPointA.Value / (double)duration, 0, 1);
		double xA = ratioA * trackWidth;
		Canvas.SetLeft(abMarkerA, Math.Clamp(xA - 1, 0, Math.Max(0, trackWidth - 2)));
		abMarkerA.Visibility = Visibility.Visible;

		if (AbLoopPointB is long b && b > AbLoopPointA.Value) {
			double ratioB = Math.Clamp(b / (double)duration, 0, 1);
			double xB = ratioB * trackWidth;
			Canvas.SetLeft(abMarkerB, Math.Clamp(xB - 1, 0, Math.Max(0, trackWidth - 2)));
			abMarkerB.Visibility = Visibility.Visible;

			Canvas.SetLeft(abRangeHighlight, xA);
			abRangeHighlight.Width = Math.Max(2, xB - xA);
			abRangeHighlight.Visibility = Visibility.Visible;
		} else {
			abMarkerB.Visibility = Visibility.Collapsed;
			abRangeHighlight.Visibility = Visibility.Collapsed;
		}
	}

	private void PlayButton_Click(object sender, RoutedEventArgs e) {
		if (Player == null) {
			return;
		}
		Player.TogglePlayPauseEx();
		PlaybackToggled?.Invoke(this, EventArgs.Empty);
	}

	private void PlayTimeBorder_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is MouseButton.Left && VideoControlsParameters != null) {
			TimeProgressFormat[] values = Enum.GetValues<TimeProgressFormat>();
			int index = Array.IndexOf(values, VideoControlsParameters.TimeProgressFormat);
			VideoControlsParameters.TimeProgressFormat = values[(index + 1) % values.Length];
			UpdatePlayTimeText();
			e.Handled = true;
		}
	}

	private void UpdatePlayTimeText() {
		if (playTimeText is null) {
			return;
		}

		long cur = isScrubbing ? pendingScrubTicks : (Player?.CurTime ?? 0);
		long duration = Player?.Duration ?? 0;
		TimeProgressFormat format = VideoControlsParameters?.TimeProgressFormat ?? TimeProgressFormat.Time_Total;

		string text = format switch {
			TimeProgressFormat.Time_Ramaining => $"{FormatTime(cur)} / -{FormatTime(Math.Max(0, duration - cur))}",
			TimeProgressFormat.Frame_Total => $"{FormatFrame(cur)} / {FormatFrame(duration)}",
			TimeProgressFormat.Frame_Ramaining => $"{FormatFrame(cur)} / -{FormatFrame(Math.Max(0, duration - cur))}",
			_ => $"{FormatTime(cur)} / {FormatTime(duration)}",
		};
		if (playTimeText.Text != text) {
			playTimeText.Text = text;
		}
	}

	private static string FormatTime(long ticks) {
		TimeSpan timeSpan = TimeSpan.FromTicks(Math.Max(0, ticks));
		return $"{timeSpan:mm\\:ss}";
	}

	// Approximate frame index from time using 30fps when decoder fps is unavailable.
	private static string FormatFrame(long ticks) {
		double seconds = TimeSpan.FromTicks(Math.Max(0, ticks)).TotalSeconds;
		return $"{(int)Math.Round(seconds * 30)}";
	}

	private void Slider_ScrubStarted(object? sender, EventArgs e) {
		if (Player is null || isScrubbing) {
			return;
		}

		isScrubbing = true;
		pendingScrubTicks = ClampTicksToDuration(Player.CurTime);
		lastPreviewSeekMs = -1;
		lastPreviewSeekTimestamp = 0;
		wasPlayingBeforeDrag = Player.IsPlaying;
		if (wasPlayingBeforeDrag) {
			Player.Pause();
		}
	}

	private void Slider_ScrubProgressed(object? sender, double targetValue) {
		if (!isScrubbing || Player is null) {
			return;
		}

		long clampedTicks = ClampTicksToDuration((long)Math.Round(targetValue));
		pendingScrubTicks = clampedTicks;
		UpdatePlayTimeText();
		TryPreviewSeekDuringScrub(clampedTicks);
	}

	private void Slider_ScrubCompleted(object? sender, double finalValue) {
		if (!isScrubbing) {
			return;
		}

		bool shouldResume = wasPlayingBeforeDrag;
		wasPlayingBeforeDrag = false;
		long finalTicks = ClampTicksToDuration((long)Math.Round(finalValue));
		pendingScrubTicks = finalTicks;
		isScrubbing = false;

		if (Player is null) {
			return;
		}

		if (Player.Duration > 0) {
			int milliseconds = TicksToSeekMilliseconds(finalTicks);
			Player.SeekAccurate(milliseconds);
		}

		NotifyCurTimeFromPlayer();
		UpdatePlayTimeText();

		if (shouldResume) {
			Player.Play();
		}
		PlaybackToggled?.Invoke(this, EventArgs.Empty);
	}

	private void TryPreviewSeekDuringScrub(long targetTicks) {
		if (Player is null || Player.Duration <= 0) {
			return;
		}

		int targetMs = TicksToSeekMilliseconds(targetTicks);
		if (targetMs == lastPreviewSeekMs) {
			return;
		}

		long now = Stopwatch.GetTimestamp();
		long elapsedMs = lastPreviewSeekTimestamp == 0
			? PreviewSeekMinIntervalMs
			: (now - lastPreviewSeekTimestamp) * 1000 / Stopwatch.Frequency;
		if (elapsedMs < PreviewSeekMinIntervalMs) {
			return;
		}

		lastPreviewSeekMs = targetMs;
		lastPreviewSeekTimestamp = now;
		Player.CurTime = targetTicks;
	}

	private long ClampTicksToDuration(long ticks) {
		long duration = Math.Max(0, Player?.Duration ?? 0);
		return duration > 0 ? Math.Clamp(ticks, 0, duration) : Math.Max(0, ticks);
	}

	private static int TicksToSeekMilliseconds(long ticks) =>
		(int)Math.Min(int.MaxValue, Math.Max(0, ticks / TimeSpan.TicksPerMillisecond));
}
