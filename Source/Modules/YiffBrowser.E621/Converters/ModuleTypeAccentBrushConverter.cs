using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.Converters;

public class ModuleTypeAccentBrushConverter : IValueConverter {
	public static SolidColorBrush E621Brush { get; } = CreateFrozen(0x25, 0x89, 0xF5);
	public static SolidColorBrush E926Brush { get; } = CreateFrozen(0x22, 0xC5, 0x5E);
	public static SolidColorBrush FloofgensBrush { get; } = CreateFrozen(0xA7, 0x8B, 0xFA);
	public static SolidColorBrush BlepArtBrush { get; } = CreateFrozen(0xF9, 0x73, 0x16);
	public static SolidColorBrush E6AIBrush { get; } = CreateFrozen(0xFA, 0xCC, 0x15);

	private static SolidColorBrush CreateFrozen(byte r, byte g, byte b) {
		SolidColorBrush brush = new(Color.FromRgb(r, g, b));
		brush.Freeze();
		return brush;
	}

	public static SolidColorBrush GetBrush(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => E621Brush,
		ModuleType.E926 => E926Brush,
		ModuleType.Floofgens => FloofgensBrush,
		ModuleType.BlepArt => BlepArtBrush,
		ModuleType.E6AI => E6AIBrush,
		_ => E621Brush,
	};

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is ModuleType moduleType
		? GetBrush(moduleType)
		: E621Brush;

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
