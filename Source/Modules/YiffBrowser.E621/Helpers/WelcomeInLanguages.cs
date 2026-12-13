namespace YiffBrowser.E621.Helpers;

public readonly record struct WelcomeGreeting(string Language, string Text);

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
}
