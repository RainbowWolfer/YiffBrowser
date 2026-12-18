using HandyControl.Controls;
using RW.Common.WPF.Extensions;
using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser;

public static class CustomInitialize {
	private static readonly DependencyProperty VisibilityHookedProperty = DependencyProperty.RegisterAttached(
		"VisibilityHooked",
		typeof(bool),
		typeof(CustomInitialize),
		new PropertyMetadata(false)
	);

	public static void Initialize() => ProgressBarExtension.OnProgressChangedHandler += ProgressBarExtension_OnProgressChangedHandler;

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
