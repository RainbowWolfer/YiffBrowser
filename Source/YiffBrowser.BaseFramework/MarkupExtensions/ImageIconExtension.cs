using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.MarkupExtensions;

/// <summary>
/// 将 IconNameEnum 彩色矢量图直接生成为 Image 控件，用于 MenuItem.Icon 等场景。
/// </summary>
public class ImageIconExtension : MarkupExtension {
	[ConstructorArgument("icon")]
	public IconNameEnum Icon { get; set; }

	public double Width { get; set; } = 16;
	public double Height { get; set; } = 16;
	public double Margin { get; set; } = 0;

	public ImageIconExtension() { }

	public ImageIconExtension(IconNameEnum icon) {
		Icon = icon;
	}

	public override object ProvideValue(IServiceProvider serviceProvider) {
		return new Image() {
			Source = Icon.GetImageSource(),
			Width = Width,
			Height = Height,
			Margin = new Thickness(Margin),
		};
	}
}
