using RW.Icons;
using System.Windows.Markup;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.MarkupExtensions;

[MarkupExtensionReturnType(typeof(ImageSource))]
public class IconEnumExtension : MarkupExtension {
	[ConstructorArgument("icon")]
	public IconNameEnum Icon { get; set; }

	public IconEnumExtension() { }

	public IconEnumExtension(IconNameEnum icon) {
		Icon = icon;
	}

	public override object ProvideValue(IServiceProvider serviceProvider) {
		return Icon.GetImageSource();
	}
}
