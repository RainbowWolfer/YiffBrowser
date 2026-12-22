using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

public class SliderEx : Slider {
	public static readonly DependencyPropertyKey IsScrubbingPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsScrubbing),
		typeof(bool),
		typeof(SliderEx),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsScrubbingProperty = IsScrubbingPropertyKey.DependencyProperty;

	public bool IsScrubbing {
		get => (bool)GetValue(IsScrubbingProperty);
		private set => SetValue(IsScrubbingPropertyKey, value);
	}

	public event EventHandler? ScrubStarted;
	public event EventHandler<double>? ScrubProgressed;
	public event EventHandler<double>? ScrubCompleted;

	private Track? Track { get; set; }
	private Window? subscribedWindow;

	public SliderEx() {
		Loaded += SliderEx_Loaded;
		Unloaded += SliderEx_Unloaded;
		IsVisibleChanged += SliderEx_IsVisibleChanged;
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		Track = GetTemplateChild("PART_Track") as Track;
	}

	public void CancelScrub() {
		if (!IsScrubbing) {
			return;
		}
		EndScrub();
	}

	protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) {
		if (!IsEnabled || Track == null) {
			base.OnPreviewMouseLeftButtonDown(e);
			return;
		}

		e.Handled = true;
		SubscribeHostWindow();

		if (!IsScrubbing) {
			IsScrubbing = true;
			ScrubStarted?.Invoke(this, EventArgs.Empty);
		}

		UpdateValueFromTrackPoint(e.GetPosition(Track), notifyProgress: true);

		// Re-check live pointer state after ScrubStarted (e.g. synchronous Player.Pause) so a fast click
		// released during pause never enters a stuck captured drag state.
		bool pointerStillPressed = e.StylusDevice != null
			? !e.StylusDevice.InAir
			: IsLiveMouseLeftButtonPressed();

		if (!pointerStillPressed || !TryCapturePointer()) {
			EndScrub();
		}
	}

	internal virtual bool IsLiveMouseLeftButtonPressed() => Mouse.LeftButton == MouseButtonState.Pressed;

	internal virtual bool TryCapturePointer() => CaptureMouse();

	protected override void OnMouseMove(MouseEventArgs e) {
		base.OnMouseMove(e);

		if (!IsScrubbing) {
			return;
		}

		if (!IsPrimaryPointerPressed(e) || Track == null) {
			EndScrub();
			return;
		}

		UpdateValueFromTrackPoint(e.GetPosition(Track), notifyProgress: true);
	}

	protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) {
		if (!IsScrubbing) {
			base.OnPreviewMouseLeftButtonUp(e);
			return;
		}

		e.Handled = true;
		if (Track != null) {
			UpdateValueFromTrackPoint(e.GetPosition(Track), notifyProgress: false);
		}
		EndScrub();
	}

	protected override void OnLostMouseCapture(MouseEventArgs e) {
		base.OnLostMouseCapture(e);

		if (IsScrubbing && !ReferenceEquals(Mouse.Captured, this)) {
			EndScrub();
		}
	}

	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
		base.OnPropertyChanged(e);

		if (e.Property == VisibilityProperty && (Visibility)e.NewValue != Visibility.Visible) {
			CancelScrub();
		} else if (e.Property == IsEnabledProperty && e.NewValue is false) {
			CancelScrub();
		}
	}

	private void SliderEx_Loaded(object sender, RoutedEventArgs e) => SubscribeHostWindow();

	private void SliderEx_Unloaded(object sender, RoutedEventArgs e) {
		CancelScrub();
		UnsubscribeHostWindow();
	}

	private void SliderEx_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (!IsVisible) {
			CancelScrub();
		}
	}

	private void SubscribeHostWindow() {
		Window? host = Window.GetWindow(this);
		if (ReferenceEquals(subscribedWindow, host)) {
			return;
		}
		UnsubscribeHostWindow();
		subscribedWindow = host;
		if (subscribedWindow != null) {
			subscribedWindow.Deactivated += HostWindow_Deactivated;
		}
	}

	private void UnsubscribeHostWindow() {
		if (subscribedWindow != null) {
			subscribedWindow.Deactivated -= HostWindow_Deactivated;
			subscribedWindow = null;
		}
	}

	private void HostWindow_Deactivated(object? sender, EventArgs e) => CancelScrub();

	private void UpdateValueFromTrackPoint(Point pointOnTrack, bool notifyProgress) {
		if (Track == null) {
			return;
		}

		double raw = Track.ValueFromPoint(pointOnTrack);
		if (!IsDoubleFinite(raw)) {
			return;
		}

		double clamped = Math.Clamp(raw, Minimum, Math.Max(Minimum, Maximum));
		if (Math.Abs(Value - clamped) > double.Epsilon) {
			SetCurrentValue(ValueProperty, clamped);
		}
		if (notifyProgress) {
			ScrubProgressed?.Invoke(this, clamped);
		}
	}

	private void EndScrub() {
		if (!IsScrubbing) {
			return;
		}

		IsScrubbing = false;
		if (ReferenceEquals(Mouse.Captured, this)) {
			ReleaseMouseCapture();
		}
		ScrubCompleted?.Invoke(this, Value);
	}

	private static bool IsPrimaryPointerPressed(MouseEventArgs e) {
		if (e.LeftButton == MouseButtonState.Pressed) {
			return true;
		}
		if (e.StylusDevice is { InAir: false }) {
			return true;
		}
		return false;
	}

	internal static bool IsDoubleFinite(object o) {
		double d = (double)o;
		return !double.IsInfinity(d) && !double.IsNaN(d);
	}
}
