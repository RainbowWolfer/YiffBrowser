namespace YiffBrowser.E621.Enums;

public enum ModuleType {
	E621 = 0,
	E6AI = 1,
	E926 = 2,
	Floofgens = 3,
	BlepArt = 4,
}

public static class ModuleTypeExtensions {
	public static string GetDisplayName(this ModuleType type) => type switch {
		ModuleType.E621 => "E621",
		ModuleType.E926 => "E926",
		ModuleType.E6AI => "E6AI",
		ModuleType.Floofgens => "Floofgens",
		ModuleType.BlepArt => "Blep.art",
		_ => type.ToString(),
	};
}
