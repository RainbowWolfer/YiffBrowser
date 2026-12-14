using RW.Icons;
using System.Windows.Media;

namespace YiffBrowser.E621.Models;

public sealed class PostTagAppearance {
	public static PostTagAppearance Empty { get; } = new();

	public bool IsBlacklisted { get; init; }
	public string Hint { get; init; } = string.Empty;
	public IReadOnlyList<string> MatchedBlockLines { get; init; } = [];
	public IReadOnlyList<HighlightBadge> Highlights { get; init; } = [];
}

public sealed class HighlightBadge {
	private static readonly SolidColorBrush DarkInk = CreateFrozenBrush(System.Windows.Media.Color.FromRgb(0x1E, 0x1E, 0x22));

	public string RuleId { get; init; } = string.Empty;
	public string GroupId { get; init; } = string.Empty;
	public string GroupName { get; init; } = string.Empty;
	public bool IsFollow { get; init; }
	public string Name { get; init; } = string.Empty;
	public string TagsSummary { get; init; } = string.Empty;
	public IReadOnlyList<string> Tags { get; init; } = [];
	public string Glyph { get; init; } = "\uE753";
	public string Color { get; init; } = "#FF9800";

	public bool HasDistinctSubtitle => !string.IsNullOrWhiteSpace(TagsSummary)
		&& !string.Equals(Name, TagsSummary, StringComparison.OrdinalIgnoreCase);

	public bool HasSearchableTags => Tags.Count > 0;

	public string ToolTipText {
		get {
			string core = string.IsNullOrWhiteSpace(TagsSummary)
				|| string.Equals(Name, TagsSummary, StringComparison.OrdinalIgnoreCase)
				? Name
				: $"{Name} ({TagsSummary})";
			return string.IsNullOrWhiteSpace(GroupName) ? core : $"{core} · {GroupName}";
		}
	}

	public Brush Brush => field ??= CreateBrush(Color);

	public Brush ForegroundBrush => field ??= CreateContrastForeground(Color);

	public static Brush CreateBrush(string? colorString) {
		System.Windows.Media.Color color = ParseColor(colorString);
		return CreateFrozenBrush(color);
	}

	public static Brush CreateContrastForeground(string? colorString) {
		System.Windows.Media.Color color = ParseColor(colorString);
		double luminance = (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B);
		return luminance > 175 ? DarkInk : Brushes.White;
	}

	public static System.Windows.Media.Color ParseColor(string? colorString) {
		if (!string.IsNullOrWhiteSpace(colorString)) {
			try {
				if (ColorConverter.ConvertFromString(colorString) is System.Windows.Media.Color parsed) {
					return parsed;
				}
			} catch {
			}
		}

		return Colors.Orange;
	}

	private static SolidColorBrush CreateFrozenBrush(System.Windows.Media.Color color) {
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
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
		// Core (original 10 preserved with legacy Unicode glyph codes for profile compatibility)
		new("\uE753", "Cloud"),
		new("\uE734", "Star"),
		new("\uEB52", "Heart"),
		new("\uE7C1", "Flag"),
		new("\uE7BA", "Warning"),
		new("\uE8A5", "Bookmark"),
		new("\uE945", "Flash"),
		new("\uEA80", "Light"),
		new("\uE19F", "Pin"),
		new("\uE8F1", "Tag"),

		// Awards, Emphasis & Badges
		new(nameof(IconNameEnum.Premium), "Diamond"),
		new(nameof(IconNameEnum.Trophy), "Trophy"),
		new(nameof(IconNameEnum.RibbonStar), "Ribbon"),
		new(nameof(IconNameEnum.CheckmarkStarburst), "Verified"),
		new(nameof(IconNameEnum.StarEmphasis), "Sparkle"),
		new(nameof(IconNameEnum.ThumbLike), "Like"),
		new(nameof(IconNameEnum.Gift), "Gift"),
		new(nameof(IconNameEnum.Balloon), "Balloon"),
		new(nameof(IconNameEnum.Sticker), "Sticker"),
		new(nameof(IconNameEnum.Target), "Target"),

		// Animals, Characters & Fun
		new(nameof(IconNameEnum.AnimalCat), "Cat"),
		new(nameof(IconNameEnum.AnimalDog), "Dog"),
		new(nameof(IconNameEnum.AnimalRabbit), "Rabbit"),
		new(nameof(IconNameEnum.AnimalTurtle), "Turtle"),
		new(nameof(IconNameEnum.Teddy), "Teddy"),
		new(nameof(IconNameEnum.Bot), "Bot"),
		new(nameof(IconNameEnum.Bug), "Bug"),
		new(nameof(IconNameEnum.Games), "Games"),
		new(nameof(IconNameEnum.Rocket), "Rocket"),
		new(nameof(IconNameEnum.EmojiLaugh), "Laugh"),

		// Media, Art & People
		new(nameof(IconNameEnum.Image), "Image"),
		new(nameof(IconNameEnum.Video), "Video"),
		new(nameof(IconNameEnum.Gif), "GIF"),
		new(nameof(IconNameEnum.Camera), "Camera"),
		new(nameof(IconNameEnum.MusicNote2), "Music"),
		new(nameof(IconNameEnum.Headphones), "Audio"),
		new(nameof(IconNameEnum.PaintBrush), "Art"),
		new(nameof(IconNameEnum.BookOpen), "Comic"),
		new(nameof(IconNameEnum.PersonFilled), "Person"),
		new(nameof(IconNameEnum.People), "Group"),

		// Nature, Food & Status
		new(nameof(IconNameEnum.WeatherSunny), "Sun"),
		new(nameof(IconNameEnum.WeatherMoon), "Moon"),
		new(nameof(IconNameEnum.WeatherSnowflake), "Snow"),
		new(nameof(IconNameEnum.LeafTwo), "Leaf"),
		new(nameof(IconNameEnum.Drop), "Drop"),
		new(nameof(IconNameEnum.FoodCake), "Cake"),
		new(nameof(IconNameEnum.DrinkCoffee), "Coffee"),
		new(nameof(IconNameEnum.EyeOpen), "Eye"),
		new(nameof(IconNameEnum.ShieldBadge), "Shield"),
		new(nameof(IconNameEnum.LockClosed), "Lock"),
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
