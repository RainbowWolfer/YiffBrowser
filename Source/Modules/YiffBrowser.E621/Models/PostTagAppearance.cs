using RW.Icons;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;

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
	public string DisplayName {
		get {
			string key = $"E621.TagsManagement.Glyph.{Name}";
			string localized = LocalizationService.Instance.GetString(key);
			return string.Equals(localized, key, StringComparison.Ordinal) ? Name : localized;
		}
	}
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
		new(nameof(IconNameEnum.Premium_Regular), "Diamond"),
		new(nameof(IconNameEnum.Trophy_Regular), "Trophy"),
		new(nameof(IconNameEnum.RibbonStar_Regular), "Ribbon"),
		new(nameof(IconNameEnum.CheckmarkStarburst_Regular), "Verified"),
		new(nameof(IconNameEnum.StarEmphasis_Regular), "Sparkle"),
		new(nameof(IconNameEnum.ThumbLike_Regular), "Like"),
		new(nameof(IconNameEnum.Gift_Regular), "Gift"),
		new(nameof(IconNameEnum.Balloon_Regular), "Balloon"),
		new(nameof(IconNameEnum.Sticker_Regular), "Sticker"),
		new(nameof(IconNameEnum.Target_Regular), "Target"),

		// Animals, Characters & Fun
		new(nameof(IconNameEnum.AnimalCat_Regular), "Cat"),
		new(nameof(IconNameEnum.AnimalDog_Regular), "Dog"),
		new(nameof(IconNameEnum.AnimalRabbit_Regular), "Rabbit"),
		new(nameof(IconNameEnum.AnimalTurtle_Regular), "Turtle"),
		new(nameof(IconNameEnum.Teddy_Regular), "Teddy"),
		new(nameof(IconNameEnum.Bot_Regular), "Bot"),
		new(nameof(IconNameEnum.Bug_Regular), "Bug"),
		new(nameof(IconNameEnum.Games_Regular), "Games"),
		new(nameof(IconNameEnum.Rocket_Regular), "Rocket"),
		new(nameof(IconNameEnum.EmojiLaugh_Regular), "Laugh"),

		// Media, Art & People
		new(nameof(IconNameEnum.Image_Regular), "Image"),
		new(nameof(IconNameEnum.Video_Regular), "Video"),
		new(nameof(IconNameEnum.Gif_Regular), "GIF"),
		new(nameof(IconNameEnum.Camera_Regular), "Camera"),
		new(nameof(IconNameEnum.MusicNote2_Regular), "Music"),
		new(nameof(IconNameEnum.Headphones_Regular), "Audio"),
		new(nameof(IconNameEnum.PaintBrush_Regular), "Art"),
		new(nameof(IconNameEnum.BookOpen_Regular), "Comic"),
		new(nameof(IconNameEnum.Person_Filled), "Person"),
		new(nameof(IconNameEnum.People_Regular), "Group"),

		// Nature, Food & Status
		new(nameof(IconNameEnum.WeatherSunny_Regular), "Sun"),
		new(nameof(IconNameEnum.WeatherMoon_Regular), "Moon"),
		new(nameof(IconNameEnum.WeatherSnowflake_Regular), "Snow"),
		new(nameof(IconNameEnum.LeafTwo_Regular), "Leaf"),
		new(nameof(IconNameEnum.Drop_Regular), "Drop"),
		new(nameof(IconNameEnum.FoodCake_Regular), "Cake"),
		new(nameof(IconNameEnum.DrinkCoffee_Regular), "Coffee"),
		new(nameof(IconNameEnum.EyeOpen), "Eye"),
		new(nameof(IconNameEnum.ShieldBadge_Regular), "Shield"),
		new(nameof(IconNameEnum.LockClosed_Regular), "Lock"),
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
