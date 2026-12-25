using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.Localization;

[MarkupExtensionReturnType(typeof(string))]
public sealed class EnumTextExtension : MarkupExtension {
	[ConstructorArgument("value")]
	public BindingBase? Value { get; set; }

	public string? Path { get; set; }

	public EnumTextExtension() { }

	public EnumTextExtension(BindingBase value) => Value = value;

	public EnumTextExtension(string path) => Path = path;

	public override object ProvideValue(IServiceProvider serviceProvider) {
		MultiBinding multiBinding = new() {
			Mode = BindingMode.OneWay,
			Converter = EnumTextConverter.Instance,
		};

		multiBinding.Bindings.Add(new Binding(nameof(TranslationSource.Version)) {
			Source = TranslationSource.Instance,
			Mode = BindingMode.OneWay,
		});

		if (Value != null) {
			multiBinding.Bindings.Add(Value);
		} else if (!string.IsNullOrWhiteSpace(Path)) {
			multiBinding.Bindings.Add(new Binding(Path) {
				Mode = BindingMode.OneWay,
			});
		}

		return multiBinding.ProvideValue(serviceProvider);
	}

	private sealed class EnumTextConverter : IMultiValueConverter {
		public static EnumTextConverter Instance { get; } = new();

		public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) {
			if (values.Length < 2 || values[1] is null || ReferenceEquals(values[1], DependencyProperty.UnsetValue)) {
				return string.Empty;
			}
			if (values[1] is Enum enumValue) {
				return LocalizationService.Instance.GetEnumDisplay(enumValue);
			}
			return values[1].ToString() ?? string.Empty;
		}

		public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
			throw new NotSupportedException();
	}
}
