using System.Text;

namespace YiffBrowser.BaseFramework.Localization;

public static class FurryTextTransformer {
	private static readonly Dictionary<string, string> WordReplacements = new(StringComparer.OrdinalIgnoreCase) {
		["folder"] = "den",
		["folders"] = "dens",
		["directory"] = "den",
		["file"] = "shiny",
		["files"] = "shinies",
		["post"] = "artie",
		["posts"] = "arties",
		["tag"] = "scent",
		["tags"] = "scents",
		["user"] = "floof",
		["users"] = "floofs",
		["account"] = "pack ID",
		["search"] = "sniff",
		["searching"] = "sniffing",
		["searched"] = "sniffed",
		["error"] = "ouchie",
		["errors"] = "ouchies",
		["failed"] = "tripped",
		["cache"] = "hoard",
		["cached"] = "hoarded",
		["loading"] = "sniffing...",
		["download"] = "fetch",
		["downloads"] = "fetchies",
		["downloading"] = "fetching",
		["favorite"] = "fav shiny",
		["favorites"] = "fav shinies",
		["bookmark"] = "stash",
		["bookmarks"] = "stashes",
		["settings"] = "pawferences",
		["shortcut"] = "pawbind",
		["shortcuts"] = "pawbinds",
		["delete"] = "bury",
		["deleted"] = "buried",
		["remove"] = "sweep",
		["removed"] = "swept",
		["conflicts"] = "clashes",
		["conflicting"] = "clashing",
		["click"] = "boop",
		["clicks"] = "boops",
		["hover"] = "boop",
	};

	private static readonly string[] Prefixes = [
		"Woof! ",
		"Meow~ ",
		"Awoo~ ",
		"Yip! ",
		"Chirp~ ",
	];

	private static readonly string[] Suffixes = [
		" *tail wag*",
		" *purr*",
		" *ear twitch*",
		" *boop*",
		" OwO",
	];

	private static readonly string[] ShortSuffixes = [
		"~",
		" OwO",
		" *purr*",
	];

	public static string Transform(string key, string englishText) {
		if (string.IsNullOrEmpty(englishText)) {
			return englishText;
		}

		uint hash = ComputeFnv1a(key);
		string transformed = ProtectedTokenScanner.TransformPreservingTokens(
			englishText,
			segment => TransformPlainSegment(segment, hash));

		if (englishText.Contains('\n') || englishText.Contains('|')) {
			return transformed;
		}

		int wordCount = CountWords(englishText);
		bool isAllCapsHeading = IsAllCapsHeading(englishText);
		if (isAllCapsHeading) {
			return transformed;
		}

		if (wordCount >= 6) {
			string prefix = Prefixes[hash % (uint)Prefixes.Length];
			string suffix = Suffixes[(hash >> 8) % (uint)Suffixes.Length];
			bool usePrefix = ((hash >> 16) & 1) == 0;
			bool useSuffix = ((hash >> 17) & 1) == 0 || !usePrefix;
			if (usePrefix && !transformed.StartsWith(prefix.Trim(), StringComparison.OrdinalIgnoreCase)) {
				transformed = prefix + transformed;
			}
			if (useSuffix && !transformed.EndsWith(suffix.Trim(), StringComparison.OrdinalIgnoreCase)) {
				transformed += suffix;
			}
		} else if (wordCount is >= 3 and <= 5 && ((hash >> 4) % 5) < 2) {
			string suffix = ShortSuffixes[(hash >> 12) % (uint)ShortSuffixes.Length];
			if (!transformed.EndsWith("~", StringComparison.Ordinal) && !transformed.EndsWith("...", StringComparison.Ordinal)) {
				transformed += suffix;
			}
		}

		return transformed;
	}

	private static string TransformPlainSegment(string segment, uint hash) {
		StringBuilder sb = new(segment.Length + 8);
		int i = 0;
		while (i < segment.Length) {
			if (!IsAsciiLetter(segment[i])) {
				sb.Append(segment[i]);
				i++;
				continue;
			}

			int wordStart = i;
			while (i < segment.Length && (IsAsciiLetter(segment[i]) || segment[i] == '\'')) {
				i++;
			}

			string word = segment.Substring(wordStart, i - wordStart);
			if (WordReplacements.TryGetValue(word, out string? replacement)) {
				sb.Append(MatchCase(word, replacement));
			} else if (word.Length >= 5 && !IsAllUpper(word)) {
				sb.Append(ApplyMildOwo(word, hash));
			} else {
				sb.Append(word);
			}
		}
		return sb.ToString();
	}

	private static string ApplyMildOwo(string word, uint hash) {
		StringBuilder sb = new(word.Length + 2);
		int substitutions = 0;
		for (int i = 0; i < word.Length; i++) {
			char c = word[i];
			if (substitutions < 2 && i > 0 && i < word.Length - 1) {
				if ((c == 'n' || c == 'N') && IsVowel(word[i + 1]) && ((hash + (uint)i) % 3 == 0)) {
					sb.Append(c);
					sb.Append(char.IsUpper(c) && char.IsUpper(word[i + 1]) ? 'Y' : 'y');
					substitutions++;
					continue;
				}
				if ((c == 'r' || c == 'l') && IsAsciiLetter(word[i + 1]) && ((hash + (uint)i) % 4 == 0)) {
					sb.Append('w');
					substitutions++;
					continue;
				}
			}
			sb.Append(c);
		}
		return sb.ToString();
	}

	private static string MatchCase(string source, string replacement) {
		if (IsAllUpper(source)) {
			return replacement.ToUpperInvariant();
		}
		if (source.Length > 0 && char.IsUpper(source[0]) && replacement.Length > 0) {
			return char.ToUpperInvariant(replacement[0]) + replacement[1..];
		}
		return replacement;
	}

	private static bool IsAllUpper(string word) {
		int letters = 0;
		foreach (char c in word) {
			if (IsAsciiLetter(c)) {
				letters++;
				if (!char.IsUpper(c)) {
					return false;
				}
			}
		}
		return letters >= 2;
	}

	private static bool IsAllCapsHeading(string text) {
		int letters = 0;
		foreach (char c in text) {
			if (IsAsciiLetter(c)) {
				letters++;
				if (!char.IsUpper(c)) {
					return false;
				}
			}
		}
		return letters >= 3;
	}

	private static int CountWords(string text) {
		int count = 0;
		bool inWord = false;
		foreach (char c in text) {
			if (char.IsLetterOrDigit(c)) {
				if (!inWord) {
					count++;
					inWord = true;
				}
			} else {
				inWord = false;
			}
		}
		return count;
	}

	private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
	private static bool IsVowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u' or 'A' or 'E' or 'I' or 'O' or 'U';

	internal static uint ComputeFnv1a(string text) {
		const uint OffsetBasis = 2166136261u;
		const uint Prime = 16777619u;
		uint hash = OffsetBasis;
		foreach (char c in text) {
			hash ^= c;
			hash *= Prime;
		}
		return hash;
	}
}
