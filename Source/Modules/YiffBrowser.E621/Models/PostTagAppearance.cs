using System.Windows.Media;

namespace YiffBrowser.E621.Models;

public sealed class PostTagAppearance {
	public static PostTagAppearance Empty { get; } = new();

	public bool IsBlacklisted { get; init; }
	public string Hint { get; init; } = string.Empty;
	public IReadOnlyList<HighlightBadge> Highlights { get; init; } = [];
}

public sealed class HighlightBadge {
	public string Name { get; init; } = string.Empty;
	public string Glyph { get; init; } = "\uE753";
	public string Color { get; init; } = "#FF9800";

	public Brush Brush {
		get {
			try {
				return (Brush)new BrushConverter().ConvertFromString(Color)!;
			} catch {
				return Brushes.Orange;
			}
		}
	}
}

public sealed class HighlightGlyphOption(string glyph, string name) {
	public string Glyph { get; } = glyph;
	public string Name { get; } = name;
}

public static class TagListDefaults {
	public const string AccountGroupId = "account";
	public const string FollowGroupId = "follow";
	public const string DefaultColor = "#FF9800";
	public const string DefaultGlyph = "\uE753";

	public static readonly HighlightGlyphOption[] Glyphs = [
		new("\uE753", "Cloud"),
		new("\uE734", "Star"),
		new("\uEB52", "Heart"),
		new("\uE7C1", "Flag"),
		new("\uE7BA", "Warning"),
		new("\uE8A5", "Bookmark"),
		new("\uE945", "Incident"),
		new("\uEA80", "Light"),
		new("\uE19F", "Pin"),
		new("\uE8F1", "Tag"),
	];

	public static readonly string[] Colors = [
		"#FF9800",
		"#E91E63",
		"#9C27B0",
		"#3F51B5",
		"#03A9F4",
		"#009688",
		"#8BC34A",
		"#FFC107",
		"#FF5722",
		"#ECEFF1",
	];
}
