using System.Globalization;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public readonly record struct WelcomeGreeting(
	string Language,
	string Text,
	bool IsSpecial = false,
	string? Subtitle = null,
	HolidayKind Holiday = HolidayKind.None
);

public static class WelcomeInLanguages {
	private static readonly WelcomeGreeting[] greetings = [
		new("Afrikaans", "Hallo"),
		new("Albanian", "Përshëndetje"),
		new("Amharic", "ሰላም"),
		new("Arabic", "مرحبا"),
		new("Armenian", "Բարեւ"),
		new("Azerbaijani", "Salam"),
		new("Basque", "Kaixo"),
		new("Belarusian", "Добры дзень"),
		new("Bengali", "হ্যালো"),
		new("Bosnian", "Zdravo"),
		new("Bulgarian", "Здравейте"),
		new("Catalan", "Hola"),
		new("Cebuano", "Kumusta"),
		new("Chichewa", "Moni"),
		new("Chinese (Simplified)", "你好"),
		new("Chinese (Traditional)", "您好"),
		new("Corsican", "Bonghjornu"),
		new("Croatian", "Bok"),
		new("Czech", "Ahoj"),
		new("Danish", "Hej"),
		new("Dutch", "Hallo"),
		new("English", "Hello"),
		new("Esperanto", "Saluton"),
		new("Estonian", "Tere"),
		new("Filipino", "Kumusta"),
		new("Finnish", "Hei"),
		new("French", "Bonjour"),
		new("Frisian", "Hoi"),
		new("Galician", "Ola"),
		new("Georgian", "გამარჯობა"),
		new("German", "Hallo"),
		new("Greek", "Γεια σας"),
		new("Gujarati", "નમસ્તે"),
		new("Haitian Creole", "Bonjou"),
		new("Hausa", "Sannu"),
		new("Hawaiian", "Aloha"),
		new("Hebrew", "שלום"),
		new("Hindi", "नमस्ते"),
		new("Hmong", "Nyob zoo"),
		new("Hungarian", "Helló"),
		new("Icelandic", "Halló"),
		new("Igbo", "Ndewo"),
		new("Indonesian", "Halo"),
		new("Irish", "Dia duit"),
		new("Italian", "Ciao"),
		new("Japanese", "こんにちは"),
		new("Javanese", "Halo"),
		new("Kannada", "ನಮಸ್ಕಾರ"),
		new("Kazakh", "Сәлем"),
		new("Khmer", "ជំរាបសួរ"),
		new("Korean", "안녕하세요"),
		new("Kurdish (Kurmanji)", "Silav"),
		new("Kyrgyz", "Салам"),
		new("Lao", "ສະບາຍດີ"),
		new("Latin", "Salve"),
		new("Latvian", "Labdien"),
		new("Lithuanian", "Sveiki"),
		new("Luxembourgish", "Moien"),
		new("Macedonian", "Здраво"),
		new("Malagasy", "Salama"),
		new("Malay", "Helo"),
		new("Malayalam", "നമസ്കാരം"),
		new("Maltese", "Bonġu"),
		new("Maori", "Kia ora"),
		new("Marathi", "नमस्कार"),
		new("Mongolian", "Сайн байна уу"),
		new("Myanmar (Burmese)", "မင်္ဂလာပါ"),
		new("Nepali", "नमस्ते"),
		new("Norwegian", "Hallo"),
		new("Pashto", "سلام"),
		new("Persian", "سلام"),
		new("Polish", "Cześć"),
		new("Portuguese", "Olá"),
		new("Punjabi", "ਸਤ ਸ੍ਰੀ ਅਕਾਲ"),
		new("Romanian", "Salut"),
		new("Russian", "Привет"),
		new("Samoan", "Talofa"),
		new("Scots Gaelic", "Halò"),
		new("Serbian", "Здраво"),
		new("Sesotho", "Lumela"),
		new("Shona", "Mhoro"),
		new("Sindhi", "سلام"),
		new("Sinhala", "ආයුබෝවන්"),
		new("Slovak", "Ahoj"),
		new("Slovenian", "Pozdravljeni"),
		new("Somali", "Salaam"),
		new("Spanish", "Hola"),
		new("Sundanese", "Halo"),
		new("Swahili", "Habari"),
		new("Swedish", "Hallå"),
		new("Tajik", "Салом"),
		new("Tamil", "வணக்கம்"),
		new("Telugu", "నమస్కారం"),
		new("Thai", "สวัสดี"),
		new("Turkish", "Merhaba"),
		new("Ukrainian", "Привіт"),
		new("Urdu", "سلام"),
		new("Uzbek", "Salom"),
		new("Vietnamese", "Xin chào"),
		new("Welsh", "Helo"),
		new("Xhosa", "Sawubona"),
		new("Yiddish", "שלום עליכם"),
		new("Yoruba", "Kaabo"),
		new("Zulu", "Sawubona"),
	];

	public static IReadOnlyList<WelcomeGreeting> All => greetings;

	/// <summary>
	/// Returns a special greeting when today is a notable holiday (e621 Day, New Year, Halloween, Christmas)
	/// or the user's account anniversary; otherwise null.
	/// </summary>
	public static WelcomeGreeting? GetSpecialGreeting(DateTime today, DateTime? accountCreatedAt = null) {
		HolidayOverrideMode mode = AppConfig.HolidayOverride;
		bool anyCodeForce = AppConfig.ForceE621Day
			|| AppConfig.ForceAccountAnniversary
			|| AppConfig.ForceNewYear
			|| AppConfig.ForceHalloween
			|| AppConfig.ForceChristmas;

		if (!anyCodeForce && mode == HolidayOverrideMode.Disabled) {
			return null;
		}

		return GetSpecialGreeting(
			today,
			accountCreatedAt,
			forceE621Day: AppConfig.ForceE621Day || mode == HolidayOverrideMode.E621Day,
			forceAnniversary: AppConfig.ForceAccountAnniversary || mode == HolidayOverrideMode.AccountAnniversary,
			forceNewYear: AppConfig.ForceNewYear || mode == HolidayOverrideMode.NewYear,
			forceHalloween: AppConfig.ForceHalloween || mode == HolidayOverrideMode.Halloween,
			forceChristmas: AppConfig.ForceChristmas || mode == HolidayOverrideMode.Christmas);
	}

	internal static WelcomeGreeting? GetSpecialGreeting(
		DateTime today,
		DateTime? accountCreatedAt,
		bool forceE621Day,
		bool forceAnniversary,
		bool forceNewYear,
		bool forceHalloween,
		bool forceChristmas
	) {
		LocalizationService loc = LocalizationService.Instance;

		if (forceE621Day || today is { Month: 6, Day: 21 }) {
			return new WelcomeGreeting(
				loc.GetEnumDisplay(HolidayKind.E621Day),
				loc.GetString(LocKeys.E621_Holiday_E621DayTitle),
				IsSpecial: true,
				Subtitle: loc.GetString(LocKeys.E621_Holiday_E621DaySubtitle),
				Holiday: HolidayKind.E621Day);
		}

		if (IsAccountAnniversary(today, accountCreatedAt, forceAnniversary, out int years)) {
			string yearArg = string.Equals(loc.EffectiveLanguageCode, AppLanguageCodes.ChineseSimplified, StringComparison.OrdinalIgnoreCase)
				? years.ToString(CultureInfo.InvariantCulture)
				: ToOrdinal(years);
			return new WelcomeGreeting(
				loc.GetEnumDisplay(HolidayKind.AccountAnniversary),
				loc.Format(LocKeys.E621_Holiday_AnniversaryTitle, yearArg),
				IsSpecial: true,
				Subtitle: loc.Format(LocKeys.E621_Holiday_AnniversarySubtitle, years),
				Holiday: HolidayKind.AccountAnniversary);
		}

		if (forceNewYear || today is { Month: 1, Day: 1 }) {
			return new WelcomeGreeting(
				loc.GetEnumDisplay(HolidayKind.NewYear),
				loc.GetString(LocKeys.E621_Holiday_NewYearTitle),
				IsSpecial: true,
				Subtitle: loc.Format(LocKeys.E621_Holiday_NewYearSubtitle, today.Year),
				Holiday: HolidayKind.NewYear);
		}

		if (forceHalloween || today is { Month: 10, Day: 31 }) {
			return new WelcomeGreeting(
				loc.GetEnumDisplay(HolidayKind.Halloween),
				loc.GetString(LocKeys.E621_Holiday_HalloweenTitle),
				IsSpecial: true,
				Subtitle: loc.GetString(LocKeys.E621_Holiday_HalloweenSubtitle),
				Holiday: HolidayKind.Halloween);
		}

		if (forceChristmas || today is { Month: 12, Day: 24 or 25 }) {
			return new WelcomeGreeting(
				loc.GetEnumDisplay(HolidayKind.Christmas),
				loc.GetString(LocKeys.E621_Holiday_ChristmasTitle),
				IsSpecial: true,
				Subtitle: loc.GetString(LocKeys.E621_Holiday_ChristmasSubtitle),
				Holiday: HolidayKind.Christmas);
		}

		return null;
	}

	public static bool IsAccountAnniversary(DateTime today, DateTime? accountCreatedAt, out int years) {
		if (!AppConfig.ForceAccountAnniversary && AppConfig.HolidayOverride == HolidayOverrideMode.Disabled) {
			years = 0;
			return false;
		}

		return IsAccountAnniversary(
			today,
			accountCreatedAt,
			AppConfig.ForceAccountAnniversary || AppConfig.HolidayOverride == HolidayOverrideMode.AccountAnniversary,
			out years);
	}

	internal static bool IsAccountAnniversary(DateTime today, DateTime? accountCreatedAt, bool forceAnniversary, out int years) {
		years = 0;
		if (forceAnniversary) {
			if (accountCreatedAt is DateTime createdForForce && createdForForce.Year >= 2000) {
				DateTime local = createdForForce.Kind == DateTimeKind.Utc ? createdForForce.ToLocalTime() : createdForForce;
				years = Math.Max(1, today.Year - local.Year);
			} else {
				years = 1;
			}
			return true;
		}

		if (accountCreatedAt is not DateTime created || created.Year < 2000) {
			return false;
		}

		DateTime localCreated = created.Kind == DateTimeKind.Utc ? created.ToLocalTime() : created;
		years = today.Year - localCreated.Year;
		if (years < 1) {
			return false;
		}

		if (today.Month == localCreated.Month && today.Day == localCreated.Day) {
			return true;
		}

		// Handle Feb 29 accounts on non-leap years (celebrate on Feb 28).
		return localCreated is { Month: 2, Day: 29 }
			&& !DateTime.IsLeapYear(today.Year)
			&& today is { Month: 2, Day: 28 };
	}

	public static WelcomeGreeting GetRandom(WelcomeGreeting? exclude = null) {
		if (greetings.Length <= 1 || exclude is null) {
			return greetings[Random.Shared.Next(greetings.Length)];
		}

		for (int i = 0; i < 4; i++) {
			WelcomeGreeting candidate = greetings[Random.Shared.Next(greetings.Length)];
			if (candidate != exclude.Value) {
				return candidate;
			}
		}

		int index = Random.Shared.Next(greetings.Length);
		return greetings[index] == exclude.Value ? greetings[(index + 1) % greetings.Length] : greetings[index];
	}

	private static string ToOrdinal(int value) {
		int mod100 = value % 100;
		if (mod100 is >= 11 and <= 13) {
			return $"{value}th";
		}

		return (value % 10) switch {
			1 => $"{value}st",
			2 => $"{value}nd",
			3 => $"{value}rd",
			_ => $"{value}th",
		};
	}
}
