using YiffBrowser.Resources.Icons;

namespace YiffBrowser.BaseFramework.Modules;

public static class SiteModuleIds {
	public const string E621 = "E621";
	public const string E6AI = "E6AI";
	public const string E926 = "E926";
	public const string Floofgens = "Floofgens";
	public const string BlepArt = "BlepArt";
	public const string FurAffinity = "FurAffinity";

	public static IReadOnlyList<string> ActiveModuleIds { get; } = [
		E621,
		E926,
		Floofgens,
		BlepArt,
		FurAffinity,
	];

	public static bool IsRetired(string? moduleId) =>
		string.Equals(moduleId, E6AI, StringComparison.OrdinalIgnoreCase);

	public static bool IsKnownActive(string? moduleId) =>
		moduleId != null && ActiveModuleIds.Contains(moduleId, StringComparer.OrdinalIgnoreCase);

	public static string Normalize(string? moduleId) {
		if (string.IsNullOrWhiteSpace(moduleId)) {
			return E621;
		}

		foreach (string id in ActiveModuleIds) {
			if (string.Equals(id, moduleId, StringComparison.OrdinalIgnoreCase)) {
				return id;
			}
		}

		return IsRetired(moduleId) ? E621 : moduleId.Trim();
	}

	public static string GetDisplayName(string? moduleId) => Normalize(moduleId) switch {
		E621 => "E621",
		E926 => "E926",
		Floofgens => "Floofgens",
		BlepArt => "Blep.art",
		FurAffinity => "FurAffinity",
		_ => moduleId ?? E621,
	};

	public static string GetIconUrl(string? moduleId) => Normalize(moduleId) switch {
		E621 => IconResources.Sites.E621Icon_PNG,
		E926 => IconResources.Sites.E621Icon_PNG,
		Floofgens => IconResources.Sites.Floofgens_PNG,
		BlepArt => IconResources.Sites.BlepArt_PNG,
		FurAffinity => IconResources.Sites.Furaffinity_PNG,
		_ => string.Empty,
	};
}
