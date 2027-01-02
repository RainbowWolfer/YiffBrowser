using RW.Common.WPF.Helpers;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Frame-smooth press-and-hold scrolling acceleration for ScrollBar line RepeatButtons.
/// Short clicks keep native single-step precision; holding beyond 150 ms smoothly ramps
/// velocity on <see cref="CompositionTarget.Rendering"/> and unhooks immediately on release.
/// </summary>
public static class ScrollBarRepeatBehavior {
	private const double HoldStartDelaySeconds = 0.15;
	private const double AccelerationRampSeconds = 1.35;
	private const double InitialViewportsPerSecond = 1.45;
	private const double MaxAcceleratedViewportsPerSecond = 5.6;
	private const double LargeRangeProportionalPerSecond = 0.22;

	public static readonly DependencyProperty DirectionProperty = DependencyProperty.RegisterAttached(
		"Direction",
		typeof(int),
		typeof(ScrollBarRepeatBehavior),
		new PropertyMetadata(0, OnDirectionChanged)
	);

	private static readonly DependencyProperty SessionProperty = DependencyProperty.RegisterAttached(
		"Session",
		typeof(HoldScrollSession),
		typeof(ScrollBarRepeatBehavior),
		new PropertyMetadata(null)
	);

	public static int GetDirection(DependencyObject obj) => (int)obj.GetValue(DirectionProperty);

	public static void SetDirection(DependencyObject obj, int value) => obj.SetValue(DirectionProperty, value);

	private static void OnDirectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not RepeatButton button) {
			return;
		}

		if (button.GetValue(SessionProperty) is HoldScrollSession oldSession) {
			oldSession.Stop();
			button.ClearValue(SessionProperty);
		}

		button.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnButtonPreviewMouseLeftButtonDown));
		button.RemoveHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnButtonPreviewMouseLeftButtonUp));
		button.RemoveHandler(UIElement.PreviewTouchDownEvent, new EventHandler<TouchEventArgs>(OnButtonPreviewTouchDown));
		button.RemoveHandler(UIElement.PreviewTouchUpEvent, new EventHandler<TouchEventArgs>(OnButtonPreviewTouchUp));
		button.LostMouseCapture -= OnButtonLostMouseCapture;
		button.LostTouchCapture -= OnButtonLostTouchCapture;
		button.Unloaded -= OnButtonUnloaded;
		button.IsVisibleChanged -= OnButtonIsVisibleChanged;

		int dir = (int)e.NewValue;
		if (dir != 0) {
			button.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnButtonPreviewMouseLeftButtonDown), handledEventsToo: true);
			button.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnButtonPreviewMouseLeftButtonUp), handledEventsToo: true);
			button.AddHandler(UIElement.PreviewTouchDownEvent, new EventHandler<TouchEventArgs>(OnButtonPreviewTouchDown), handledEventsToo: true);
			button.AddHandler(UIElement.PreviewTouchUpEvent, new EventHandler<TouchEventArgs>(OnButtonPreviewTouchUp), handledEventsToo: true);
			button.LostMouseCapture += OnButtonLostMouseCapture;
			button.LostTouchCapture += OnButtonLostTouchCapture;
			button.Unloaded += OnButtonUnloaded;
			button.IsVisibleChanged += OnButtonIsVisibleChanged;
		}
	}

	private static void OnButtonPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => StartSessionFor(sender as RepeatButton);

	private static void OnButtonPreviewTouchDown(object? sender, TouchEventArgs e) => StartSessionFor(sender as RepeatButton);

	private static void StartSessionFor(RepeatButton? button) {
		if (button is null || !button.IsEnabled) {
			return;
		}

		int direction = GetDirection(button);
		if (direction == 0) {
			return;
		}

		ScrollBar? scrollBar = FindOwningScrollBar(button);
		if (scrollBar is null) {
			return;
		}

		if (button.GetValue(SessionProperty) is HoldScrollSession existing) {
			existing.Stop();
		}

		HoldScrollSession session = new(button, scrollBar, direction > 0 ? 1 : -1);
		button.SetValue(SessionProperty, session);
		session.Start();
	}

	private static void OnButtonPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => StopSessionFor(sender as RepeatButton);

	private static void OnButtonPreviewTouchUp(object? sender, TouchEventArgs e) => StopSessionFor(sender as RepeatButton);

	private static void OnButtonLostMouseCapture(object sender, MouseEventArgs e) => StopSessionFor(sender as RepeatButton);

	private static void OnButtonLostTouchCapture(object? sender, TouchEventArgs e) => StopSessionFor(sender as RepeatButton);

	private static void OnButtonUnloaded(object sender, RoutedEventArgs e) => StopSessionFor(sender as RepeatButton);

	private static void OnButtonIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (e.NewValue is false) {
			StopSessionFor(sender as RepeatButton);
		}
	}

	private static void StopSessionFor(RepeatButton? button) {
		if (button is null) {
			return;
		}
		if (button.GetValue(SessionProperty) is HoldScrollSession session) {
			session.Stop();
			button.ClearValue(SessionProperty);
		}
	}

	private static ScrollBar? FindOwningScrollBar(DependencyObject start) {
		if (start is FrameworkElement fe && fe.TemplatedParent is ScrollBar templatedBar) {
			return templatedBar;
		}
		return ViewHelper.FindVisualParent<ScrollBar>(start);
	}

	private sealed class HoldScrollSession {
		private readonly RepeatButton button;
		private readonly ScrollBar scrollBar;
		private readonly ScrollViewer? scrollViewer;
		private readonly int sign;
		private long pressStartTick;
		private long lastFrameTick;
		private double fractionalCarry;
		private bool isHooked;

		public HoldScrollSession(RepeatButton button, ScrollBar scrollBar, int sign) {
			this.button = button;
			this.scrollBar = scrollBar;
			scrollViewer = scrollBar.TemplatedParent as ScrollViewer;
			this.sign = sign;
		}

		public void Start() {
			if (isHooked) {
				return;
			}
			pressStartTick = Stopwatch.GetTimestamp();
			lastFrameTick = pressStartTick;
			fractionalCarry = 0.0;
			isHooked = true;
			CompositionTarget.Rendering += OnCompositionTargetRendering;
		}

		public void Stop() {
			if (!isHooked) {
				return;
			}
			isHooked = false;
			CompositionTarget.Rendering -= OnCompositionTargetRendering;
		}

		private void OnCompositionTargetRendering(object? sender, EventArgs e) {
			if (!isHooked) {
				return;
			}

			bool pointerStillActive = Mouse.LeftButton == MouseButtonState.Pressed
				|| button.AreAnyTouchesCaptured
				|| button.AreAnyTouchesOver
				|| button.IsPressed;
			if (!button.IsVisible || !button.IsEnabled || !pointerStillActive) {
				Stop();
				return;
			}

			long nowTick = Stopwatch.GetTimestamp();
			double dt = (double)(nowTick - lastFrameTick) / Stopwatch.Frequency;
			lastFrameTick = nowTick;

			if (dt is <= 0.0 or > 0.25) {
				dt = 1.0 / 60.0;
			}

			if (!button.IsPressed) {
				return;
			}

			double totalHeldSeconds = (double)(nowTick - pressStartTick) / Stopwatch.Frequency;
			if (totalHeldSeconds < HoldStartDelaySeconds) {
				return;
			}

			double min = scrollBar.Minimum;
			double max = scrollBar.Maximum;
			double range = max - min;
			if (double.IsNaN(range) || double.IsInfinity(range) || range <= 0.0) {
				return;
			}

			double viewport = scrollBar.ViewportSize;
			if (double.IsNaN(viewport) || double.IsInfinity(viewport) || viewport <= 0.0) {
				viewport = Math.Max(1.0, range * 0.1);
			}

			double activeHoldSeconds = totalHeldSeconds - HoldStartDelaySeconds;
			double ramp = Math.Clamp(activeHoldSeconds / AccelerationRampSeconds, 0.0, 1.0);
			double smoothRamp = ramp * ramp * (3.0 - (2.0 * ramp));

			double viewportsPerSec = InitialViewportsPerSecond
				+ ((MaxAcceleratedViewportsPerSecond - InitialViewportsPerSecond) * smoothRamp);
			double velocityUnitsPerSec = viewport * viewportsPerSec;

			double proportionalVelocity = range * LargeRangeProportionalPerSecond * smoothRamp;
			if (proportionalVelocity > velocityUnitsPerSec) {
				velocityUnitsPerSec = proportionalVelocity;
			}

			double rawStep = (sign * velocityUnitsPerSec * dt) + fractionalCarry;

			if (scrollViewer is not null) {
				bool isVertical = scrollBar.Orientation == Orientation.Vertical;
				bool isDiscreteItemScroll = scrollViewer.CanContentScroll && viewport < 64.0;

				if (isDiscreteItemScroll) {
					double wholeItems = Math.Truncate(rawStep);
					fractionalCarry = rawStep - wholeItems;
					if (Math.Abs(wholeItems) < 1.0) {
						return;
					}
					if (isVertical) {
						scrollViewer.ScrollToVerticalOffset(Math.Clamp(scrollViewer.VerticalOffset + wholeItems, min, max));
					} else {
						scrollViewer.ScrollToHorizontalOffset(Math.Clamp(scrollViewer.HorizontalOffset + wholeItems, min, max));
					}
				} else {
					fractionalCarry = 0.0;
					if (isVertical) {
						scrollViewer.ScrollToVerticalOffset(Math.Clamp(scrollViewer.VerticalOffset + rawStep, min, max));
					} else {
						scrollViewer.ScrollToHorizontalOffset(Math.Clamp(scrollViewer.HorizontalOffset + rawStep, min, max));
					}
				}
			} else {
				fractionalCarry = 0.0;
				double nextVal = Math.Clamp(scrollBar.Value + rawStep, min, max);
				scrollBar.Value = nextVal;
			}
		}
	}
}
