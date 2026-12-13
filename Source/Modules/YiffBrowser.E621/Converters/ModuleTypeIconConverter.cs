using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YiffBrowser.E621.Enums;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Converters;

public class ModuleTypeIconConverter : IValueConverter {
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
		if (value is ModuleType type) {
			return type switch {
				ModuleType.E621 => IconResources.Sites.E621_PNG,
				ModuleType.E6AI => IconResources.Sites.E6AI2_PNG,
				ModuleType.E926 => IconResources.Sites.E621_PNG,
				ModuleType.Floofgens => IconResources.Sites.Floofgens_PNG,
				ModuleType.BlepArt => IconResources.Sites.BlepArt_PNG,
				_ => throw new NotImplementedException(),
			};
		}
		return DependencyProperty.UnsetValue;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
