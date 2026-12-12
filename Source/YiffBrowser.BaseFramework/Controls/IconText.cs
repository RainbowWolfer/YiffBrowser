using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// 单色图标。FontSize 决定边长，Foreground 决定填充色。
/// </summary>
public class IconText : Control {
	static IconText() {
		DefaultStyleKeyProperty.OverrideMetadata(typeof(IconText), new FrameworkPropertyMetadata(typeof(IconText)));
	}

	public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
		nameof(Icon),
		typeof(IconNameEnum),
		typeof(IconText),
		new PropertyMetadata(IconNameEnum.Empty, OnIconChanged)
	);

	public IconNameEnum Icon {
		get => (IconNameEnum)GetValue(IconProperty);
		set => SetValue(IconProperty, value);
	}

	public static readonly DependencyProperty GeometryProperty = DependencyProperty.Register(
		nameof(Geometry),
		typeof(Geometry),
		typeof(IconText)
	);

	public Geometry Geometry {
		get => (Geometry)GetValue(GeometryProperty);
		private set => SetValue(GeometryProperty, value);
	}

	public IconText() {
		Geometry = IconLibrary.GetGeometry(Icon);
	}

	private static void OnIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is IconText self) {
			self.Geometry = IconLibrary.GetGeometry(self.Icon);
		}
	}
}
