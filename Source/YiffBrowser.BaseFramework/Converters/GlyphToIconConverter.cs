using RW.Icons;
using System.Globalization;
using System.Windows.Data;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser.BaseFramework.Converters;

public class GlyphToIconConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		return value switch {
			IconNameEnum icon => icon,
			string glyph => FluentGlyphMap.FromGlyph(glyph),
			_ => IconNameEnum.Empty,
		};
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
		throw new NotSupportedException();
	}
}
