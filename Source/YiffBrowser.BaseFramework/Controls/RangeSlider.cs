using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Dual-thumb RangeSlider using the Variant C Pro Capsule Handle aesthetic.
/// </summary>
[TemplatePart(Name = ElementTrackArea, Type = typeof(FrameworkElement))]
[TemplatePart(Name = ElementRangeFill, Type = typeof(FrameworkElement))]
[TemplatePart(Name = ElementStartThumb, Type = typeof(Thumb))]
[TemplatePart(Name = ElementEndThumb, Type = typeof(Thumb))]
public class RangeSlider : Control {
	private const string ElementTrackArea = "PART_TrackArea";
	private const string ElementRangeFill = "PART_RangeFill";
	private const string ElementStartThumb = "PART_StartThumb";
	private const string ElementEndThumb = "PART_EndThumb";

	private FrameworkElement? trackArea;
	private FrameworkElement? rangeFill;
	private Thumb? startThumb;
	private Thumb? endThumb;
	private double dragOriginValue;
	private double dragCumulativeDelta;

	static RangeSlider() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(RangeSlider),
			new FrameworkPropertyMetadata(typeof(RangeSlider)));
	}

	public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
		nameof(Minimum),
		typeof(double),
		typeof(RangeSlider),
		new FrameworkPropertyMetadata(0.0, OnLayoutPropertyChanged));

	public double Minimum {
		get => (double)GetValue(MinimumProperty);
		set => SetValue(MinimumProperty, value);
	}

	public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
		nameof(Maximum),
		typeof(double),
		typeof(RangeSlider),
		new FrameworkPropertyMetadata(100.0, OnLayoutPropertyChanged));

	public double Maximum {
		get => (double)GetValue(MaximumProperty);
		set => SetValue(MaximumProperty, value);
	}

	public static readonly DependencyProperty ValueStartProperty = DependencyProperty.Register(
		nameof(ValueStart),
		typeof(double),
		typeof(RangeSlider),
		new FrameworkPropertyMetadata(
			0.0,
			FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			OnLayoutPropertyChanged));

	public double ValueStart {
		get => (double)GetValue(ValueStartProperty);
		set => SetValue(ValueStartProperty, value);
	}

	public static readonly DependencyProperty ValueEndProperty = DependencyProperty.Register(
		nameof(ValueEnd),
		typeof(double),
		typeof(RangeSlider),
		new FrameworkPropertyMetadata(
			100.0,
			FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			OnLayoutPropertyChanged));

	public double ValueEnd {
		get => (double)GetValue(ValueEndProperty);
		set => SetValue(ValueEndProperty, value);
	}

	public static readonly DependencyProperty IntervalProperty = DependencyProperty.Register(
		nameof(Interval),
		typeof(double),
		typeof(RangeSlider),
		new PropertyMetadata(1.0));

	public double Interval {
		get => (double)GetValue(IntervalProperty);
		set => SetValue(IntervalProperty, value);
	}

	public static readonly DependencyProperty IsSnapToTickEnabledProperty = DependencyProperty.Register(
		nameof(IsSnapToTickEnabled),
		typeof(bool),
		typeof(RangeSlider),
		new PropertyMetadata(false));

	public bool IsSnapToTickEnabled {
		get => (bool)GetValue(IsSnapToTickEnabledProperty);
		set => SetValue(IsSnapToTickEnabledProperty, value);
	}

	public static readonly DependencyProperty TickFrequencyProperty = DependencyProperty.Register(
		nameof(TickFrequency),
		typeof(double),
		typeof(RangeSlider),
		new PropertyMetadata(1.0));

	public double TickFrequency {
		get => (double)GetValue(TickFrequencyProperty);
		set => SetValue(TickFrequencyProperty, value);
	}

	public static readonly DependencyProperty TickPlacementProperty = DependencyProperty.Register(
		nameof(TickPlacement),
		typeof(TickPlacement),
		typeof(RangeSlider),
		new PropertyMetadata(TickPlacement.None));

	public TickPlacement TickPlacement {
		get => (TickPlacement)GetValue(TickPlacementProperty);
		set => SetValue(TickPlacementProperty, value);
	}

	private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is RangeSlider slider) {
			slider.UpdateThumbPositions();
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (trackArea is not null) {
			trackArea.SizeChanged -= TrackArea_SizeChanged;
			trackArea.MouseLeftButtonDown -= TrackArea_MouseLeftButtonDown;
		}
		if (startThumb is not null) {
			startThumb.DragStarted -= StartThumb_DragStarted;
			startThumb.DragDelta -= StartThumb_DragDelta;
		}
		if (endThumb is not null) {
			endThumb.DragStarted -= EndThumb_DragStarted;
			endThumb.DragDelta -= EndThumb_DragDelta;
		}

		trackArea = GetTemplateChild(ElementTrackArea) as FrameworkElement;
		rangeFill = GetTemplateChild(ElementRangeFill) as FrameworkElement;
		startThumb = GetTemplateChild(ElementStartThumb) as Thumb;
		endThumb = GetTemplateChild(ElementEndThumb) as Thumb;

		if (trackArea is not null) {
			trackArea.SizeChanged += TrackArea_SizeChanged;
			trackArea.MouseLeftButtonDown += TrackArea_MouseLeftButtonDown;
		}
		if (startThumb is not null) {
			startThumb.DragStarted += StartThumb_DragStarted;
			startThumb.DragDelta += StartThumb_DragDelta;
		}
		if (endThumb is not null) {
			endThumb.DragStarted += EndThumb_DragStarted;
			endThumb.DragDelta += EndThumb_DragDelta;
		}

		UpdateThumbPositions();
	}

	private void TrackArea_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateThumbPositions();

	private void TrackArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (trackArea is null) {
			return;
		}

		double thumbWidth = startThumb?.ActualWidth is > 0 ? startThumb.ActualWidth : 10.0;
		double usableWidth = Math.Max(1.0, trackArea.ActualWidth - thumbWidth);
		Point pos = e.GetPosition(trackArea);
		double ratio = Math.Clamp((pos.X - thumbWidth / 2.0) / usableWidth, 0.0, 1.0);
		double targetValue = SnapValue(Minimum + ratio * Math.Max(0.0, Maximum - Minimum));

		double distStart = Math.Abs(targetValue - ValueStart);
		double distEnd = Math.Abs(targetValue - ValueEnd);
		if (distStart <= distEnd) {
			SetCurrentValue(ValueStartProperty, Math.Clamp(targetValue, Minimum, Math.Min(Maximum, ValueEnd)));
		} else {
			SetCurrentValue(ValueEndProperty, Math.Clamp(targetValue, Math.Max(Minimum, ValueStart), Maximum));
		}
		e.Handled = true;
	}

	private void StartThumb_DragStarted(object sender, DragStartedEventArgs e) {
		dragOriginValue = ValueStart;
		dragCumulativeDelta = 0.0;
	}

	private void StartThumb_DragDelta(object sender, DragDeltaEventArgs e) {
		if (trackArea is null) {
			return;
		}

		double thumbWidth = startThumb?.ActualWidth is > 0 ? startThumb.ActualWidth : 10.0;
		double usableWidth = Math.Max(1.0, trackArea.ActualWidth - thumbWidth);
		double range = Math.Max(0.0, Maximum - Minimum);
		if (range <= 0) {
			return;
		}

		dragCumulativeDelta += e.HorizontalChange;
		double candidate = SnapValue(dragOriginValue + (dragCumulativeDelta / usableWidth) * range);
		double clamped = Math.Clamp(candidate, Minimum, Math.Min(Maximum, ValueEnd));
		SetCurrentValue(ValueStartProperty, clamped);
	}

	private void EndThumb_DragStarted(object sender, DragStartedEventArgs e) {
		dragOriginValue = ValueEnd;
		dragCumulativeDelta = 0.0;
	}

	private void EndThumb_DragDelta(object sender, DragDeltaEventArgs e) {
		if (trackArea is null) {
			return;
		}

		double thumbWidth = endThumb?.ActualWidth is > 0 ? endThumb.ActualWidth : 10.0;
		double usableWidth = Math.Max(1.0, trackArea.ActualWidth - thumbWidth);
		double range = Math.Max(0.0, Maximum - Minimum);
		if (range <= 0) {
			return;
		}

		dragCumulativeDelta += e.HorizontalChange;
		double candidate = SnapValue(dragOriginValue + (dragCumulativeDelta / usableWidth) * range);
		double clamped = Math.Clamp(candidate, Math.Max(Minimum, ValueStart), Maximum);
		SetCurrentValue(ValueEndProperty, clamped);
	}

	private double SnapValue(double value) {
		double step = IsSnapToTickEnabled && TickFrequency > 0 ? TickFrequency : (Interval > 0 ? Interval : 0.0);
		if (step > 0) {
			value = Minimum + Math.Round((value - Minimum) / step) * step;
		}
		return Math.Clamp(value, Minimum, Math.Max(Minimum, Maximum));
	}

	private void UpdateThumbPositions() {
		if (trackArea is null || startThumb is null || endThumb is null) {
			return;
		}

		double totalWidth = trackArea.ActualWidth;
		if (totalWidth <= 0) {
			return;
		}

		double thumbWidth = startThumb.Width > 0 && !double.IsNaN(startThumb.Width) ? startThumb.Width : 10.0;
		double usableWidth = Math.Max(0.0, totalWidth - thumbWidth);
		double range = Maximum - Minimum;

		double startRatio = range > 0 ? Math.Clamp((ValueStart - Minimum) / range, 0.0, 1.0) : 0.0;
		double endRatio = range > 0 ? Math.Clamp((ValueEnd - Minimum) / range, 0.0, 1.0) : 1.0;
		if (endRatio < startRatio) {
			endRatio = startRatio;
		}

		double startLeft = startRatio * usableWidth;
		double endLeft = endRatio * usableWidth;

		Canvas.SetLeft(startThumb, startLeft);
		Canvas.SetLeft(endThumb, endLeft);

		if (rangeFill is not null) {
			double halfThumb = thumbWidth / 2.0;
			Canvas.SetLeft(rangeFill, startLeft + halfThumb);
			rangeFill.Width = Math.Max(0.0, endLeft - startLeft);
		}
	}
}
