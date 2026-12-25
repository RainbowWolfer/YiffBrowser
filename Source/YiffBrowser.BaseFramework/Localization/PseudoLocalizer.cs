using System.Text;

namespace YiffBrowser.BaseFramework.Localization;

public static class PseudoLocalizer {
	private static readonly Dictionary<char, char> AccentMap = new() {
		['A'] = 'Ä', ['B'] = 'ß', ['C'] = 'Ç', ['D'] = 'Ð', ['E'] = 'Ë',
		['F'] = 'Ƒ', ['G'] = 'Ĝ', ['H'] = 'Ħ', ['I'] = 'Ï', ['J'] = 'Ĵ',
		['K'] = 'Ķ', ['L'] = 'Ł', ['M'] = 'Ḿ', ['N'] = 'Ñ', ['O'] = 'Ö',
		['P'] = 'Ƥ', ['Q'] = 'Ǫ', ['R'] = 'Ŕ', ['S'] = 'Š', ['T'] = 'Ŧ',
		['U'] = 'Ü', ['V'] = 'Ṽ', ['W'] = 'Ŵ', ['X'] = 'Ẍ', ['Y'] = 'Ÿ',
		['Z'] = 'Ž',
		['a'] = 'ä', ['b'] = 'ƀ', ['c'] = 'ç', ['d'] = 'ð', ['e'] = 'ë',
		['f'] = 'ƒ', ['g'] = 'ĝ', ['h'] = 'ħ', ['i'] = 'ï', ['j'] = 'ĵ',
		['k'] = 'ķ', ['l'] = 'ł', ['m'] = 'ḿ', ['n'] = 'ñ', ['o'] = 'ö',
		['p'] = 'ƥ', ['q'] = 'ǫ', ['r'] = 'ŕ', ['s'] = 'š', ['t'] = 'ŧ',
		['u'] = 'ü', ['v'] = 'ṽ', ['w'] = 'ŵ', ['x'] = 'ẍ', ['y'] = 'ÿ',
		['z'] = 'ž',
	};

	public static string Transform(string englishText) {
		if (string.IsNullOrEmpty(englishText)) {
			return englishText;
		}

		// File dialog filters ("Label|*.ext|...") must keep the pipe-separated wildcard pattern intact.
		if (englishText.Contains('|') && englishText.Contains("*.")) {
			string[] parts = englishText.Split('|');
			for (int i = 0; i < parts.Length; i += 2) {
				parts[i] = TransformSingleText(parts[i]);
			}
			return string.Join('|', parts);
		}

		return TransformSingleText(englishText);
	}

	private static string TransformSingleText(string text) {
		int letterCount = 0;
		string accented = ProtectedTokenScanner.TransformPreservingTokens(text, segment => {
			StringBuilder sb = new(segment.Length);
			foreach (char c in segment) {
				if (AccentMap.TryGetValue(c, out char mapped)) {
					sb.Append(mapped);
					letterCount++;
				} else {
					sb.Append(c);
				}
			}
			return sb.ToString();
		});

		if (letterCount == 0) {
			return accented;
		}

		int padCount = Math.Max(1, (int)Math.Ceiling(letterCount * 0.35));
		StringBuilder result = new(accented.Length + padCount + 12);
		result.Append("[!! ");
		result.Append(accented);
		result.Append(' ');
		for (int i = 0; i < padCount; i++) {
			if (i > 0 && i % 6 == 0) {
				result.Append(' ');
			}
			result.Append('～');
		}
		result.Append(" !!]");
		return result.ToString();
	}
}
