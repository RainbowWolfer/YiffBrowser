using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace YiffBrowser.E621.Converters;

public class ColorStringToColorConverter : IValueConverter {
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
		if (value is string hex) {
			try {
				if (ColorConverter.ConvertFromString(hex) is Color color) {
					return color;
				}
			} catch {
				// ignored
			}
		}

		return Colors.Orange;
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) {
		throw new NotSupportedException();
	}
}
