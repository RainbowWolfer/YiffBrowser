using System.Globalization;

namespace YiffBrowser.BaseFramework.Localization;

public sealed class LanguageChangedEventArgs(
	string requestedCode,
	string effectiveCode,
	CultureInfo uiCulture
) : EventArgs {
	public string RequestedCode { get; } = requestedCode;
	public string EffectiveCode { get; } = effectiveCode;
	public CultureInfo UiCulture { get; } = uiCulture;
}
