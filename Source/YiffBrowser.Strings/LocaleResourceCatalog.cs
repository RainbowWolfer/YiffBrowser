using System.IO;
using System.Reflection;

namespace YiffBrowser.Strings;

public static class LocaleResourceCatalog {
	private const string LocaleResourcePrefix = "YiffBrowser.Strings.Locales.";

	public static IReadOnlyList<string> EnumerateBuiltInLocales() {
		Assembly assembly = typeof(LocaleResourceCatalog).Assembly;
		List<string> names = [];
		foreach (string name in assembly.GetManifestResourceNames()) {
			if (name.StartsWith(LocaleResourcePrefix, StringComparison.OrdinalIgnoreCase)
				&& name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
				names.Add(name);
			}
		}
		names.Sort(StringComparer.OrdinalIgnoreCase);
		return names;
	}

	public static string ReadBuiltInLocaleJson(string resourceName) {
		Assembly assembly = typeof(LocaleResourceCatalog).Assembly;
		using Stream stream = assembly.GetManifestResourceStream(resourceName)
			?? throw new FileNotFoundException($"Embedded locale resource '{resourceName}' was not found.");
		using StreamReader reader = new(stream);
		return reader.ReadToEnd();
	}

	public static string GetCodeFromResourceName(string resourceName) {
		string trimmed = resourceName;
		if (trimmed.StartsWith(LocaleResourcePrefix, StringComparison.OrdinalIgnoreCase)) {
			trimmed = trimmed[LocaleResourcePrefix.Length..];
		}
		if (trimmed.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
			trimmed = trimmed[..^5];
		}
		return trimmed;
	}
}
