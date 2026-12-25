using System.Windows.Data;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.Localization;

[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension {
	[ConstructorArgument("key")]
	public string Key { get; set; } = string.Empty;

	public string? Fallback { get; set; }

	public TrExtension() { }

	public TrExtension(string key) => Key = key;

	public override object ProvideValue(IServiceProvider serviceProvider) {
		if (string.IsNullOrEmpty(Key)) {
			return Fallback ?? string.Empty;
		}

		Binding binding = new($"[{Key}]") {
			Source = TranslationSource.Instance,
			Mode = BindingMode.OneWay,
			FallbackValue = Fallback ?? Key,
		};
		return binding.ProvideValue(serviceProvider);
	}
}
