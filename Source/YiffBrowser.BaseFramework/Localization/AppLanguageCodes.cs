namespace YiffBrowser.BaseFramework.Localization;

public static class AppLanguageCodes {
	public const string Auto = "auto";
	public const string English = "en";
	public const string ChineseSimplified = "zh-Hans";
	public const string Furry = "furry";
	public const string Pseudo = "qps-ploc";

	public static bool IsSpecialBuiltIn(string? code) =>
		string.Equals(code, Furry, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(code, Pseudo, StringComparison.OrdinalIgnoreCase);

	public static bool IsChinese(string? code) =>
		!string.IsNullOrWhiteSpace(code)
		&& (code.Equals("zh", StringComparison.OrdinalIgnoreCase)
			|| code.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
			|| code.StartsWith("zh_", StringComparison.OrdinalIgnoreCase));
}

public enum LanguageKind {
	Auto,
	BuiltIn,
	External,
	EasterEgg,
	Developer,
}
