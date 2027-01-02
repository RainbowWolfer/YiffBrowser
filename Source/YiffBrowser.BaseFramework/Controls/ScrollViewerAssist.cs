using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Attached helpers for native WPF ScrollViewer (e.g. horizontal mouse-wheel scrolling on filmstrips).
/// </summary>
public static class ScrollViewerAssist {
	public static readonly DependencyProperty WheelScrollsHorizontallyProperty = DependencyProperty.RegisterAttached(
		"WheelScrollsHorizontally",
		typeof(bool),
		typeof(ScrollViewerAssist),
		new PropertyMetadata(false, OnWheelScrollsHorizontallyChanged));

	public static bool GetWheelScrollsHorizontally(DependencyObject obj) => (bool)obj.GetValue(WheelScrollsHorizontallyProperty);
	public static void SetWheelScrollsHorizontally(DependencyObject obj, bool value) => obj.SetValue(WheelScrollsHorizontallyProperty, value);

	private static void OnWheelScrollsHorizontallyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not ScrollViewer scrollViewer) {
			return;
		}

		if (e.NewValue is true) {
			scrollViewer.PreviewMouseWheel += OnPreviewMouseWheel;
		} else {
			scrollViewer.PreviewMouseWheel -= OnPreviewMouseWheel;
		}
	}

	private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		if (sender is not ScrollViewer scrollViewer || e.Handled || scrollViewer.ScrollableWidth <= 0) {
			return;
		}

		double nextOffset = Math.Clamp(scrollViewer.HorizontalOffset - e.Delta * 0.5, 0, scrollViewer.ScrollableWidth);
		scrollViewer.ScrollToHorizontalOffset(nextOffset);
		e.Handled = true;
	}
}
