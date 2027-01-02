using System.IO;
using System.Reflection;

namespace YiffBrowser.FurAffinity.Services;

internal static class FaEnhanceScript {
	private static readonly Lazy<string> CachedText = new(LoadEmbeddedScript);

	public static string Text => CachedText.Value;

	private static string LoadEmbeddedScript() {
		Assembly assembly = typeof(FaEnhanceScript).Assembly;
		string resourceName = assembly
			.GetManifestResourceNames()
			.FirstOrDefault(n => n.EndsWith("fa-enhance.js", StringComparison.OrdinalIgnoreCase))
			?? throw new FileNotFoundException("Embedded resource 'fa-enhance.js' was not found.");

		using Stream stream = assembly.GetManifestResourceStream(resourceName)
			?? throw new FileNotFoundException($"Could not open manifest resource '{resourceName}'.");
		using StreamReader reader = new(stream);
		return reader.ReadToEnd();
	}
}
