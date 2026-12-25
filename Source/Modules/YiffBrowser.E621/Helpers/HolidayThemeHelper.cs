using HandyControl.Controls;
using System.Windows;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public enum HolidayKind {
	None = 0,
	E621Day = 1,
	AccountAnniversary = 2,
	NewYear = 3,
	Halloween = 4,
	Christmas = 5,
}

public sealed class HolidayTheme {
	private readonly string taglineKey;

	public HolidayKind Kind { get; }
	public string BadgeLabel => LocalizationService.Instance.GetEnumDisplay(Kind);
	public string BannerTagline => LocalizationService.Instance.GetString(taglineKey);
	public Brush BannerBackground { get; }
	public SolidColorBrush AccentBrush { get; }
	public SolidColorBrush BorderBrush { get; }
	public SolidColorBrush TitleBrush { get; }
	public SolidColorBrush SubtitleBrush { get; }
	public IReadOnlyList<string> ConfettiColors { get; }

	private HolidayTheme(
		HolidayKind kind,
		string taglineKey,
		Color gradientStart,
		Color gradientEnd,
		Color accent,
		Color border,
		Color title,
		Color subtitle,
		string[] confettiColors
	) {
		Kind = kind;
		this.taglineKey = taglineKey;

		LinearGradientBrush bg = new(gradientStart, gradientEnd, new Point(0, 0), new Point(1, 1));
		bg.Freeze();
		BannerBackground = bg;

		AccentBrush = Freeze(accent);
		BorderBrush = Freeze(border);
		TitleBrush = Freeze(title);
		SubtitleBrush = Freeze(subtitle);
		ConfettiColors = confettiColors;
	}

	private static SolidColorBrush Freeze(Color color) {
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}

	private static Color Hex(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

	public static HolidayTheme E621DayTheme { get; } = new(
		HolidayKind.E621Day,
		LocKeys.E621_Holiday_E621DayTagline,
		Hex(0x0B, 0x2B, 0x54),
		Hex(0x16, 0x55, 0x9C),
		Hex(0xFA, 0xCC, 0x15),
		Hex(0x3B, 0x82, 0xF6),
		Hex(0xFD, 0xE0, 0x47),
		Hex(0xDB, 0xEA, 0xFE),
		["#2589F5", "#FACC15", "#60A5FA", "#FDE047", "#FFFFFF"]
	);

	public static HolidayTheme AccountAnniversaryTheme { get; } = new(
		HolidayKind.AccountAnniversary,
		LocKeys.E621_Holiday_AnniversaryTagline,
		Hex(0x3B, 0x13, 0x6E),
		Hex(0x7E, 0x22, 0xCE),
		Hex(0xF4, 0x72, 0xB6),
		Hex(0xC0, 0x84, 0xFC),
		Hex(0xFD, 0xE6, 0x8A),
		Hex(0xF3, 0xE8, 0xFF),
		["#F472B6", "#A78BFA", "#FACC15", "#38BDF8", "#4ADE80"]
	);

	public static HolidayTheme NewYearTheme { get; } = new(
		HolidayKind.NewYear,
		LocKeys.E621_Holiday_NewYearTagline,
		Hex(0x69, 0x12, 0x18),
		Hex(0xB9, 0x1C, 0x1C),
		Hex(0xFA, 0xCC, 0x15),
		Hex(0xF5, 0x9E, 0x0B),
		Hex(0xFE, 0xF0, 0x8A),
		Hex(0xFE, 0xE2, 0xE2),
		["#EF4444", "#FACC15", "#FDE047", "#FB923C", "#FFFFFF"]
	);

	public static HolidayTheme HalloweenTheme { get; } = new(
		HolidayKind.Halloween,
		LocKeys.E621_Holiday_HalloweenTagline,
		Hex(0x27, 0x10, 0x4E),
		Hex(0x58, 0x1C, 0x87),
		Hex(0xF9, 0x73, 0x16),
		Hex(0xFB, 0x92, 0x3C),
		Hex(0xFD, 0xBA, 0x74),
		Hex(0xE9, 0xD5, 0xFF),
		["#F97316", "#A855F7", "#84CC16", "#FACC15", "#FB923C"]
	);

	public static HolidayTheme ChristmasTheme { get; } = new(
		HolidayKind.Christmas,
		LocKeys.E621_Holiday_ChristmasTagline,
		Hex(0x11, 0x42, 0x26),
		Hex(0x1B, 0x66, 0x3A),
		Hex(0xEF, 0x44, 0x44),
		Hex(0x4A, 0xDE, 0x80),
		Hex(0xFE, 0xF0, 0x8A),
		Hex(0xDC, 0xFC, 0xE7),
		["#EF4444", "#22C55E", "#FACC15", "#FFFFFF", "#F87171"]
	);

	public static HolidayTheme? ForKind(HolidayKind kind) => kind switch {
		HolidayKind.E621Day => E621DayTheme,
		HolidayKind.AccountAnniversary => AccountAnniversaryTheme,
		HolidayKind.NewYear => NewYearTheme,
		HolidayKind.Halloween => HalloweenTheme,
		HolidayKind.Christmas => ChristmasTheme,
		_ => null,
	};

	/// <summary>Fires a themed confetti celebration inside the specified <see cref="ConfettiCannonContainer"/> token.</summary>
	public static void FireCelebration(HolidayKind kind, string? token) {
		HolidayTheme? theme = ForKind(kind);
		List<string> colors = theme != null
			? [.. theme.ConfettiColors]
			: ["#26CCFF", "#A25AFD", "#FF5E7E", "#88FF5A", "#FCFF42"];

		string resolvedToken = token ?? string.Empty;

		if (kind == HolidayKind.Christmas) {
			// Gentle snowy drift from the top + festive burst from center-bottom
			ConfettiCannon.Fire(new ConfettiCannon.Options {
				Token = resolvedToken,
				ParticleCount = 45,
				Angle = 270,
				Spread = 160,
				StartVelocity = 16,
				Gravity = 0.35,
				Drift = 0.25,
				Ticks = 280,
				Origin = new Point(0.5, 0.05),
				Shapes = ["circle"],
				Colors = ["#FFFFFF", "#E0F2FE", "#FEF08A"],
				Scalar = 0.9,
			});
			ConfettiCannon.Fire(new ConfettiCannon.Options {
				Token = resolvedToken,
				ParticleCount = 55,
				Angle = 90,
				Spread = 80,
				StartVelocity = 42,
				Origin = new Point(0.5, 0.95),
				Colors = colors,
			});
			return;
		}

		// Classic dual side cannons meeting in the center
		ConfettiCannon.Fire(new ConfettiCannon.Options {
			Token = resolvedToken,
			ParticleCount = 55,
			Angle = 58,
			Spread = 60,
			StartVelocity = 48,
			Origin = new Point(0.05, 0.85),
			Colors = colors,
		});
		ConfettiCannon.Fire(new ConfettiCannon.Options {
			Token = resolvedToken,
			Angle = 122,
			ParticleCount = 55,
			Spread = 60,
			StartVelocity = 48,
			Origin = new Point(0.95, 0.85),
			Colors = colors,
		});
	}
}
