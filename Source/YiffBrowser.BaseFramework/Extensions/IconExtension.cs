using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Controls;

namespace YiffBrowser.BaseFramework.Extensions;

public static class IconExtension {
	public static IconNameEnum GetIcon(DependencyObject obj) {
		return (IconNameEnum)obj.GetValue(IconProperty);
	}

	public static void SetIcon(DependencyObject obj, IconNameEnum value) {
		obj.SetValue(IconProperty, value);
	}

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
			if (item.Icon is IconText) {
				item.Icon = null;
			}

			return;
		}

		if (item.Icon is IconText iconText) {
			iconText.Icon = icon;
			return;
		}

		item.Icon = new IconText {
			Icon = icon,
			VerticalAlignment = VerticalAlignment.Center,
		};
	}

	public static Brush GetForeground(DependencyObject obj) {
		return (Brush)obj.GetValue(ForegroundProperty);
	}

	public static void SetForeground(DependencyObject obj, Brush value) {
		obj.SetValue(ForegroundProperty, value);
	}

	public static readonly DependencyProperty ForegroundProperty = DependencyProperty.RegisterAttached(
		"Foreground",
		typeof(Brush),
		typeof(IconExtension),
		new PropertyMetadata(Brushes.Black, OnForegroundChanged)
	);

	private static void OnForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (GetIconText(d) is IconText iconText && e.NewValue is Brush brush) {
			iconText.Foreground = brush;
		}
	}

	private static IconText? GetIconText(DependencyObject obj) {
		return obj is MenuItem { Icon: IconText iconText } ? iconText : null;
	}
}
