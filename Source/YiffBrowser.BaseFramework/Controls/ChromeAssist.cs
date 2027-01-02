using System.Windows;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Minimal chrome properties for native WPF controls (CornerRadius, hover/press backgrounds,
/// and optional text overlay on ProgressBar).
/// </summary>
public static class ChromeAssist {
	public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
		"CornerRadius",
		typeof(CornerRadius),
		typeof(ChromeAssist),
		new FrameworkPropertyMetadata(new CornerRadius(4), FrameworkPropertyMetadataOptions.Inherits));

	public static CornerRadius GetCornerRadius(DependencyObject obj) => (CornerRadius)obj.GetValue(CornerRadiusProperty);
	public static void SetCornerRadius(DependencyObject obj, CornerRadius value) => obj.SetValue(CornerRadiusProperty, value);

	public static readonly DependencyProperty MouseHoverBackgroundProperty = DependencyProperty.RegisterAttached(
		"MouseHoverBackground",
		typeof(Brush),
		typeof(ChromeAssist),
		new FrameworkPropertyMetadata(null));

	public static Brush? GetMouseHoverBackground(DependencyObject obj) => (Brush?)obj.GetValue(MouseHoverBackgroundProperty);
	public static void SetMouseHoverBackground(DependencyObject obj, Brush? value) => obj.SetValue(MouseHoverBackgroundProperty, value);

	public static readonly DependencyProperty MouseDownBackgroundProperty = DependencyProperty.RegisterAttached(
		"MouseDownBackground",
		typeof(Brush),
		typeof(ChromeAssist),
		new FrameworkPropertyMetadata(null));

	public static Brush? GetMouseDownBackground(DependencyObject obj) => (Brush?)obj.GetValue(MouseDownBackgroundProperty);
	public static void SetMouseDownBackground(DependencyObject obj, Brush? value) => obj.SetValue(MouseDownBackgroundProperty, value);

	public static readonly DependencyProperty ProgressTextProperty = DependencyProperty.RegisterAttached(
		"ProgressText",
		typeof(string),
		typeof(ChromeAssist),
		new FrameworkPropertyMetadata(string.Empty));

	public static string GetProgressText(DependencyObject obj) => (string)obj.GetValue(ProgressTextProperty);
	public static void SetProgressText(DependencyObject obj, string value) => obj.SetValue(ProgressTextProperty, value);
}
