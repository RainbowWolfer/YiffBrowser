using DevExpress.Mvvm;
using Newtonsoft.Json;

namespace YiffBrowser.BaseFramework.Localization;

[JsonObject]
public sealed class LanguageMetadata {
	[JsonProperty("code")]
	public string Code { get; set; } = string.Empty;

	[JsonProperty("nativeName")]
	public string NativeName { get; set; } = string.Empty;

	[JsonProperty("englishName")]
	public string EnglishName { get; set; } = string.Empty;

	[JsonProperty("author")]
	public string Author { get; set; } = string.Empty;

	[JsonProperty("isRightToLeft")]
	public bool IsRightToLeft { get; set; }

	public string GetDropdownDisplay() {
		if (string.IsNullOrWhiteSpace(NativeName)) {
			return string.IsNullOrWhiteSpace(EnglishName) ? Code : EnglishName;
		}
		if (string.IsNullOrWhiteSpace(EnglishName)
			|| string.Equals(NativeName, EnglishName, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(Code, AppLanguageCodes.Furry, StringComparison.OrdinalIgnoreCase)) {
			return NativeName;
		}
		return $"{NativeName} ({EnglishName})";
	}
}

public sealed class LanguageOptionItem : BindableBase {
	public string Code { get; }
	public LanguageKind Kind { get; }

	public string DisplayName {
		get => GetProperty(() => DisplayName);
		set => SetProperty(() => DisplayName, value);
	}

	public LanguageOptionItem(string code, LanguageKind kind, string displayName) {
		Code = code;
		Kind = kind;
		DisplayName = displayName;
	}

	public override string ToString() => DisplayName;
}
