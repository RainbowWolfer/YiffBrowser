using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.Localization;

[MarkupExtensionReturnType(typeof(string))]
public sealed class TrFmtExtension : MarkupExtension {
	[ConstructorArgument("key")]
	public string Key { get; set; } = string.Empty;

	public BindingBase? Arg0 { get; set; }
	public BindingBase? Arg1 { get; set; }
	public BindingBase? Arg2 { get; set; }
	public BindingBase? Arg3 { get; set; }

	public TrFmtExtension() { }

	public TrFmtExtension(string key) => Key = key;

	public override object ProvideValue(IServiceProvider serviceProvider) {
		MultiBinding multiBinding = new() {
			Mode = BindingMode.OneWay,
			Converter = new FormatConverter(Key),
		};

		multiBinding.Bindings.Add(new Binding(nameof(TranslationSource.Version)) {
			Source = TranslationSource.Instance,
			Mode = BindingMode.OneWay,
		});

		if (Arg0 != null) {
			multiBinding.Bindings.Add(Arg0);
		}
		if (Arg1 != null) {
			multiBinding.Bindings.Add(Arg1);
		}
		if (Arg2 != null) {
			multiBinding.Bindings.Add(Arg2);
		}
		if (Arg3 != null) {
			multiBinding.Bindings.Add(Arg3);
		}

		return multiBinding.ProvideValue(serviceProvider);
	}

	private sealed class FormatConverter(string key) : IMultiValueConverter {
		public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) {
			if (values.Length <= 1) {
				return LocalizationService.Instance.GetString(key);
			}

			object?[] args = new object?[values.Length - 1];
			for (int i = 1; i < values.Length; i++) {
				object v = values[i];
				args[i - 1] = ReferenceEquals(v, DependencyProperty.UnsetValue) ? string.Empty : v;
			}
			return LocalizationService.Instance.Format(key, args);
		}

		public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
			throw new NotSupportedException();
	}
}
