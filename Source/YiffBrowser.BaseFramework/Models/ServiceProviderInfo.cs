namespace YiffBrowser.BaseFramework.Models;

public sealed record ServiceProviderInfo(
	string Name,
	string Host,
	string Website,
	string Icon,
	bool IsAvailable
) {
	public string Status => IsAvailable ? "Available" : "Coming later";
}
