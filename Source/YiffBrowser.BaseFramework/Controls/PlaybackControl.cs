using FlyleafLib.MediaPlayer;
using System.ComponentModel;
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
		new PropertyMetadata(null)
	);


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
		get => Player?.CurTime ?? 0;
		set => Player?.CurTime = value;
	}

	public event EventHandler? PlaybackToggled;

	private SliderEx? positionSlider;
	private Border? playTimeBorder;
	private ButtonBase? playButton;
	private bool wasPlayingBeforeDrag = false;
	private bool isScrubbing = false;
	private bool? publishedPlaying;

	private TextBlock? playTimeText;
	private readonly DispatcherTimer dispatcherTimer;

	public PlaybackControl() {
		dispatcherTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, Tick, Dispatcher) {
			IsEnabled = false,
		};
		Loaded += (_, _) => dispatcherTimer.IsEnabled = IsVisible;
		Unloaded += (_, _) => dispatcherTimer.Stop();
		IsVisibleChanged += (_, _) => dispatcherTimer.IsEnabled = IsVisible;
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
			Raise(nameof(CurTime));
			Raise("Player.CurTime");
		}
		UpdatePlayTimeText();
	}

	public override void OnApplyTemplate() {
		if (positionSlider != null) {
			positionSlider.PreviewMouseLeftButtonDown2 -= Slider_DragStarted;
			positionSlider.PreviewMouseLeftButtonUp -= Slider_DragCompleted;
			positionSlider.LostMouseCapture -= Slider_LostMouseCapture;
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
			positionSlider.PreviewMouseLeftButtonDown2 += Slider_DragStarted;
			positionSlider.PreviewMouseLeftButtonUp += Slider_DragCompleted;
			positionSlider.LostMouseCapture += Slider_LostMouseCapture;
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

		long cur = Player?.CurTime ?? 0;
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

	private void Slider_DragStarted(object sender, MouseButtonEventArgs e) {
		if (Player is null || isScrubbing) {
			return;
		}
		isScrubbing = true;
		wasPlayingBeforeDrag = Player.IsPlaying;
		if (wasPlayingBeforeDrag) {
			Player.Pause();
		}
	}

	private void Slider_DragCompleted(object sender, MouseButtonEventArgs e) => FinishScrub();

	private void Slider_LostMouseCapture(object sender, MouseEventArgs e) => FinishScrub();

	private void FinishScrub() {
		if (!isScrubbing || Player is null) {
			return;
		}
		isScrubbing = false;
		if (Player.Duration > 0) {
			int milliseconds = (int)Math.Min(int.MaxValue, Math.Max(0, Player.CurTime / TimeSpan.TicksPerMillisecond));
			Player.SeekAccurate(milliseconds);
		}
		if (wasPlayingBeforeDrag) {
			Player.Play();
			PlaybackToggled?.Invoke(this, EventArgs.Empty);
		}
	}

}
