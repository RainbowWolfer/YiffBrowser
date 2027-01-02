using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Converters;

public sealed class Boolean2VisibilityConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is true ? Visibility.Visible : Visibility.Collapsed;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is Visibility.Visible;
}

public sealed class Boolean2VisibilityReConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is true ? Visibility.Collapsed : Visibility.Visible;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is not Visibility.Visible;
}

public sealed class Boolean2BooleanReConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is not true;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is not true;
}

public sealed class BooleanArr2VisibilityConverter : IMultiValueConverter {
	public object Convert(object[]? values, Type targetType, object? parameter, CultureInfo culture) {
		if (values is null || values.Length == 0) {
			return Visibility.Collapsed;
		}
		foreach (object? item in values) {
			if (item is not true) {
				return Visibility.Collapsed;
			}
		}
		return Visibility.Visible;
	}

	public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class String2VisibilityConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is string s && !string.IsNullOrEmpty(s) ? Visibility.Visible : Visibility.Collapsed;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class String2VisibilityReConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is string s && !string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class Object2VisibilityConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is null ? Visibility.Collapsed : Visibility.Visible;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class CornerRadiusSplitConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		if (value is not CornerRadius radius || parameter is not string mask) {
			return value ?? new CornerRadius(0);
		}
		string[] parts = mask.Split(',');
		if (parts.Length != 4) {
			return radius;
		}
		return new CornerRadius(
			parts[0].Trim() == "1" ? radius.TopLeft : 0,
			parts[1].Trim() == "1" ? radius.TopRight : 0,
			parts[2].Trim() == "1" ? radius.BottomRight : 0,
			parts[3].Trim() == "1" ? radius.BottomLeft : 0);
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class DoubleMinConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		double min = 0.0;
		if (parameter is double d) {
			min = d;
		} else if (parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed)) {
			min = parsed;
		}

		if (value is double v && double.IsFinite(v)) {
			return Math.Max(min, v);
		}
		return min;
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class Number2PercentageConverter : IMultiValueConverter {
	public object Convert(object[]? values, Type targetType, object? parameter, CultureInfo culture) {
		if (values is null || values.Length < 2) {
			return 0.0;
		}
		if (values[0] is double val && values[1] is double max && double.IsFinite(val) && double.IsFinite(max) && max > 0) {
			return Math.Clamp(val / max * 100.0, 0.0, 100.0);
		}
		return 0.0;
	}

	public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class TreeViewItemMarginConverter : IValueConverter {
	public double Length { get; set; } = 14.0;

	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		if (value is not TreeViewItem item) {
			return new Thickness(0);
		}
		int depth = 0;
		DependencyObject? current = VisualTreeHelper.GetParent(item);
		while (current is not null && current is not TreeView) {
			if (current is TreeViewItem) {
				depth++;
			}
			current = current is Visual visual ? VisualTreeHelper.GetParent(visual) : LogicalTreeHelper.GetParent(current);
		}
		return new Thickness(depth * Length, 0, 0, 0);
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}
