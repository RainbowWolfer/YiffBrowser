using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Extensions;

public static class IconExtension {
	public static IconNameEnum GetIcon(DependencyObject obj) => (IconNameEnum)obj.GetValue(IconProperty);

	public static void SetIcon(DependencyObject obj, IconNameEnum value) => obj.SetValue(IconProperty, value);

	public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached(
		"Icon",
		typeof(IconNameEnum),
		typeof(IconExtension),
		new PropertyMetadata(IconNameEnum.Empty, OnIconChanged)
	);

	private static void OnIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not MenuItem item) {
			return;
		}

		IconNameEnum icon = e.NewValue is IconNameEnum name ? name : IconNameEnum.Empty;
		if (icon == IconNameEnum.Empty) {
			if (item.Icon is IconView) {
				item.Icon = null;
			}

			return;
		}

		if (item.Icon is IconView existingView) {
			existingView.Icon = icon;
			return;
		}

		IconView iconView = new() {
			Icon = icon,
			FontSize = 16.0,
			VerticalAlignment = VerticalAlignment.Center,
		};
		if (item.ReadLocalValue(ForegroundProperty) != DependencyProperty.UnsetValue && GetForeground(item) is Brush brush) {
			iconView.Foreground = brush;
		}

		item.Icon = iconView;
	}

	public static Brush GetForeground(DependencyObject obj) => (Brush)obj.GetValue(ForegroundProperty);

	public static void SetForeground(DependencyObject obj, Brush value) => obj.SetValue(ForegroundProperty, value);

	public static readonly DependencyProperty ForegroundProperty = DependencyProperty.RegisterAttached(
		"Foreground",
		typeof(Brush),
		typeof(IconExtension),
		new PropertyMetadata(Brushes.Black, OnForegroundChanged)
	);

	private static void OnForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (GetIconView(d) is IconView iconView && e.NewValue is Brush brush) {
			iconView.Foreground = brush;
		}
	}

	private static IconView? GetIconView(DependencyObject obj) => obj is MenuItem { Icon: IconView iconView } ? iconView : null;
}
