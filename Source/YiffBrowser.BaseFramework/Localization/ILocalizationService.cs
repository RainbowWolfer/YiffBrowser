using RW.Base.WPF.DependencyInjections;
using System.Globalization;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.Localization;

public interface ILocalizationService : ISingletonDependency {
	event EventHandler<LanguageChangedEventArgs>? LanguageChanged;

	string RequestedLanguageCode { get; }
	string EffectiveLanguageCode { get; }
	CultureInfo CurrentUiCulture { get; }
	XmlLanguage CurrentXmlLanguage { get; }
	string ExternalLanguagesFolder { get; }

	IReadOnlyList<LanguageOptionItem> AvailableLanguages { get; }

	void ReloadLanguagePacks();
	string ResolveEffectiveCode(string? requestedCode, CultureInfo? systemCulture = null);
	void ApplyLanguage(string? requestedCode, bool persist);

	string GetString(string key);
	string GetEnglishString(string key);
	string Format(string key, params object?[] args);
	string FormatNamed(string key, params (string Name, object? Value)[] args);
	string GetEnumDisplay(Enum value);
	string GetEnumDisplay(Type enumType, object value);
}
