using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Converters;

/// <summary>
/// ImageSourceConverter cannot convert null/empty, which floods the output with Data Error 23.
/// Return UnsetValue so the target (Image.Source / ImageBrush.ImageSource) stays empty.
/// </summary>
public class NullImageSourceConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		if (value is ImageSource) {
			return value;
		}

		if (value is string url && !string.IsNullOrWhiteSpace(url)) {
			return url;
		}

		if (value is Uri) {
			return value;
		}

		return DependencyProperty.UnsetValue;
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
		throw new NotSupportedException();
	}
}
