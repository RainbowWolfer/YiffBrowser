using RW.Icons;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Controls;

namespace YiffBrowser.BaseFramework.MarkupExtensions;

/// <summary>
/// 将 IconNameEnum 轮廓图标生成为 IconText，用于 MenuItem.Icon 等场景。颜色跟 Foreground。
/// </summary>
public class GlyphIconExtension : MarkupExtension {
	[ConstructorArgument("icon")]
	public IconNameEnum Icon { get; set; }

	public double FontSize { get; set; } = 16;

	public Brush? Foreground { get; set; }

	public GlyphIconExtension() { }

	public GlyphIconExtension(IconNameEnum icon) {
		Icon = icon;
	}

	public override object ProvideValue(IServiceProvider serviceProvider) {
		IconText iconText = new() {
			Icon = Icon,
			FontSize = FontSize,
			VerticalAlignment = VerticalAlignment.Center,
		};
		if (Foreground is not null) {
			iconText.Foreground = Foreground;
		}

		return iconText;
	}
}
