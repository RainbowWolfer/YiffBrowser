namespace YiffBrowser.E621.Enums;

public enum ModuleType {
	E621 = 0,
	/// <summary>
	/// Retired: e6ai.net shut down in November 2026. The value is kept so saved sessions,
	/// credentials and old links still deserialize, but the app never opens this module.
	/// </summary>
	E6AI = 1,
	E926 = 2,
	Floofgens = 3,
	BlepArt = 4,
}

public static class ModuleTypeExtensions {
	/// <summary>Modules that can be opened, in rail / restore order.</summary>
	public static IReadOnlyList<ModuleType> ActiveModules { get; } = [.. Enum.GetValues<ModuleType>().Where(type => !type.IsRetired())];

	/// <summary>Whether the site behind this module no longer exists and must not be opened.</summary>
	public static bool IsRetired(this ModuleType type) => type == ModuleType.E6AI;

	public static string GetDisplayName(this ModuleType type) => type switch {
		ModuleType.E621 => "E621",
		ModuleType.E926 => "E926",
		ModuleType.E6AI => "E6AI",
		ModuleType.Floofgens => "Floofgens",
		ModuleType.BlepArt => "Blep.art",
		_ => type.ToString(),
	};
}
