using FlyleafLib.MediaPlayer;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;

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
	private TextBlock? playTimeText;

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
