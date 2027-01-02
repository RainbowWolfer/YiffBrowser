using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Circular determinate / indeterminate progress indicator.
/// Indeterminate rotation is strictly gated by (IsIndeterminate &amp;&amp; IsVisible) in its template with RemoveStoryboard.
/// </summary>
[TemplatePart(Name = ElementIndicatorArc, Type = typeof(Path))]
[TemplatePart(Name = ElementIndeterminateArc, Type = typeof(Path))]
public class CircleProgressBar : RangeBase {
	private const string ElementIndicatorArc = "PART_IndicatorArc";
	private const string ElementIndeterminateArc = "PART_IndeterminateArc";

	private Path? indicatorArc;
	private Path? indeterminateArc;

	static CircleProgressBar() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(CircleProgressBar),
			new FrameworkPropertyMetadata(typeof(CircleProgressBar)));
		MinimumProperty.OverrideMetadata(typeof(CircleProgressBar), new FrameworkPropertyMetadata(0.0));
		MaximumProperty.OverrideMetadata(typeof(CircleProgressBar), new FrameworkPropertyMetadata(100.0));
	}

	public static readonly DependencyProperty IsIndeterminateProperty = DependencyProperty.Register(
		nameof(IsIndeterminate),
		typeof(bool),
		typeof(CircleProgressBar),
		new FrameworkPropertyMetadata(false, OnVisualPropertyChanged));

	public bool IsIndeterminate {
		get => (bool)GetValue(IsIndeterminateProperty);
		set => SetValue(IsIndeterminateProperty, value);
	}

	public static readonly DependencyProperty ArcThicknessProperty = DependencyProperty.Register(
		nameof(ArcThickness),
		typeof(double),
		typeof(CircleProgressBar),
		new FrameworkPropertyMetadata(4.0, OnVisualPropertyChanged));

	public double ArcThickness {
		get => (double)GetValue(ArcThicknessProperty);
		set => SetValue(ArcThicknessProperty, value);
	}

	public static readonly DependencyProperty ShowTextProperty = DependencyProperty.Register(
		nameof(ShowText),
		typeof(bool),
		typeof(CircleProgressBar),
		new FrameworkPropertyMetadata(true));

	public bool ShowText {
		get => (bool)GetValue(ShowTextProperty);
		set => SetValue(ShowTextProperty, value);
	}

	public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
		nameof(Text),
		typeof(string),
		typeof(CircleProgressBar),
		new FrameworkPropertyMetadata(null));

	public string? Text {
		get => (string?)GetValue(TextProperty);
		set => SetValue(TextProperty, value);
	}

	private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is CircleProgressBar bar) {
			bar.UpdateArcs();
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		indicatorArc = GetTemplateChild(ElementIndicatorArc) as Path;
		indeterminateArc = GetTemplateChild(ElementIndeterminateArc) as Path;
		UpdateArcs();
	}

	protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) {
		base.OnRenderSizeChanged(sizeInfo);
		UpdateArcs();
	}

	protected override void OnValueChanged(double oldValue, double newValue) {
		base.OnValueChanged(oldValue, newValue);
		UpdateArcs();
	}

	protected override void OnMinimumChanged(double oldMinimum, double newMinimum) {
		base.OnMinimumChanged(oldMinimum, newMinimum);
		UpdateArcs();
	}

	protected override void OnMaximumChanged(double oldMaximum, double newMaximum) {
		base.OnMaximumChanged(oldMaximum, newMaximum);
		UpdateArcs();
	}

	private void UpdateArcs() {
		double size = Math.Min(ActualWidth, ActualHeight);
		if (size <= 0) {
			size = Math.Min(
				double.IsNaN(Width) ? 0 : Width,
				double.IsNaN(Height) ? 0 : Height);
		}
		if (size <= 0) {
			return;
		}

		double thickness = Math.Clamp(ArcThickness, 1.0, size / 2.0);
		double radius = Math.Max(0.5, (size - thickness) / 2.0);
		double cx = size / 2.0;
		double cy = size / 2.0;

		if (indeterminateArc is not null) {
			indeterminateArc.Data = BuildArcGeometry(cx, cy, radius, 0.0, 95.0);
		}

		if (indicatorArc is not null) {
			double range = Maximum - Minimum;
			double ratio = range > 0 ? Math.Clamp((Value - Minimum) / range, 0.0, 1.0) : 0.0;
			double sweep = ratio * 360.0;
			indicatorArc.Data = sweep <= 0.01 ? Geometry.Empty : BuildArcGeometry(cx, cy, radius, 0.0, sweep);
		}
	}

	internal static Geometry BuildArcGeometry(double cx, double cy, double radius, double startAngleDeg, double sweepAngleDeg) {
		if (sweepAngleDeg >= 359.9) {
			EllipseGeometry full = new(new Point(cx, cy), radius, radius);
			full.Freeze();
			return full;
		}

		double startRad = (startAngleDeg - 90.0) * Math.PI / 180.0;
		double endRad = (startAngleDeg + sweepAngleDeg - 90.0) * Math.PI / 180.0;

		Point start = new(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
		Point end = new(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

		StreamGeometry geometry = new();
		using (StreamGeometryContext ctx = geometry.Open()) {
			ctx.BeginFigure(start, isFilled: false, isClosed: false);
			ctx.ArcTo(
				end,
				new Size(radius, radius),
				rotationAngle: 0,
				isLargeArc: sweepAngleDeg > 180.0,
				SweepDirection.Clockwise,
				isStroked: true,
				isSmoothJoin: false);
		}
		geometry.Freeze();
		return geometry;
	}
}
