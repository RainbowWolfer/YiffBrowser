using RW.Common.WPF.Extensions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser;

public static class CustomInitialize {
	private static bool initialized;

	private static readonly DependencyProperty VisibilityHookedProperty = DependencyProperty.RegisterAttached(
		"VisibilityHooked",
		typeof(bool),
		typeof(CustomInitialize),
		new PropertyMetadata(false)
	);

	public static void Initialize() {
		if (initialized) {
			return;
		}
		initialized = true;

		ProgressBarExtension.OnProgressChangedHandler += ProgressBarExtension_OnProgressChangedHandler;
		ClippingBorderSync.EnsureRegistered();
		EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ScrollViewer), FrameworkElement.LoadedEvent, new RoutedEventHandler(ScrollViewer_Loaded));
	}

	private static void ScrollViewer_Loaded(object sender, RoutedEventArgs e) {
		if (sender is not System.Windows.Controls.ScrollViewer scrollViewer || scrollViewer.TemplatedParent is TextBoxBase) {
			return;
		}

		if (DependencyPropertyHelper.GetValueSource(scrollViewer, System.Windows.Controls.ScrollViewer.PanningModeProperty).BaseValueSource == BaseValueSource.Default) {
			PanningMode mode;
			if (scrollViewer.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled && scrollViewer.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled) {
				mode = PanningMode.VerticalOnly;
			} else if (scrollViewer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled && scrollViewer.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled) {
				mode = PanningMode.HorizontalOnly;
			} else {
				mode = PanningMode.Both;
			}
			scrollViewer.SetCurrentValue(System.Windows.Controls.ScrollViewer.PanningModeProperty, mode);
		}

		if (DependencyPropertyHelper.GetValueSource(scrollViewer, Stylus.IsFlicksEnabledProperty).BaseValueSource == BaseValueSource.Default) {
			scrollViewer.SetCurrentValue(Stylus.IsFlicksEnabledProperty, false);
		}
	}

	private static void ProgressBarExtension_OnProgressChangedHandler(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is UIElement element && !(bool)d.GetValue(VisibilityHookedProperty)) {
			d.SetValue(VisibilityHookedProperty, true);
			element.IsVisibleChanged += Element_IsVisibleChanged;
		}
		SyncProgressElement(d, e.NewValue);
	}

	private static void Element_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (sender is DependencyObject d) {
			SyncProgressElement(d, ProgressBarExtension.GetProgress(d));
		}
	}

	private static void SyncProgressElement(DependencyObject d, object? progressValue) {
		if (d is CircleProgressBar circleProgressBar) {
			if (progressValue is double value) {
				circleProgressBar.Value = value;
				circleProgressBar.IsIndeterminate = false;
			} else {
				circleProgressBar.Value = 0;
				circleProgressBar.IsIndeterminate = circleProgressBar.IsVisible;
			}
		} else if (d is ProgressBar progressBar) {
			if (progressValue is not double) {
				progressBar.IsIndeterminate = progressBar.IsVisible;
			}
		}
	}
}
