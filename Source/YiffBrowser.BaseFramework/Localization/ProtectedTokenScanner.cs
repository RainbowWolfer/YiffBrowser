using System.Text;

namespace YiffBrowser.BaseFramework.Localization;

public static class ProtectedTokenScanner {
	private static readonly string[] ProtectedLiterals = [
		"Yiff Browser",
		"YiffBrowser.exe",
		"AppSettings.json",
		"AppProfile.json",
		"MediaCache",
		"UserData",
		"LocalAppData",
		"AppData",
		"Floofgens",
		"Blep.art",
		"Windows",
		"FFmpeg",
		"DText",
		"E621",
		"E926",
		"e621",
		"e926",
		"HTTP",
		"JSON",
		"ZIP",
		"GIF",
		"RAM",
		"API",
		"Ctrl",
		"Shift",
		"Alt",
		"Esc",
		"MB",
		"GB",
		"FPS",
		"px",
		".zip",
		".json",
		".exe",
	];

	public static string TransformPreservingTokens(
		string input,
		Func<string, string> transformPlainText
	) {
		if (string.IsNullOrEmpty(input)) {
			return input;
		}

		StringBuilder result = new(input.Length + 16);
		StringBuilder plain = new();

		void FlushPlain() {
			if (plain.Length > 0) {
				result.Append(transformPlainText(plain.ToString()));
				plain.Clear();
			}
		}

		int i = 0;
		while (i < input.Length) {
			// Escaped braces
			if (input[i] == '{' && i + 1 < input.Length && input[i + 1] == '{') {
				FlushPlain();
				result.Append("{{");
				i += 2;
				continue;
			}
			if (input[i] == '}' && i + 1 < input.Length && input[i + 1] == '}') {
				FlushPlain();
				result.Append("}}");
				i += 2;
				continue;
			}

			// Format placeholder or plural expression
			if (input[i] == '{') {
				int close = LocFormatter.FindMatchingBrace(input, i);
				if (close > i) {
					FlushPlain();
					string inner = input.Substring(i + 1, close - i - 1);
					if (LocFormatter.TryParsePluralExpression(inner, out string argName, out Dictionary<string, string> branches)) {
						result.Append('{').Append(argName).Append(", plural,");
						foreach (KeyValuePair<string, string> branch in branches) {
							result.Append(' ').Append(branch.Key).Append(" {");
							result.Append(TransformPluralBranch(branch.Value, transformPlainText));
							result.Append('}');
						}
						result.Append('}');
					} else {
						result.Append(input, i, close - i + 1);
					}
					i = close + 1;
					continue;
				}
			}

			// Angle-bracket macro e.g. <id>, <artist>
			if (input[i] == '<' && TryMatchMacro(input, i, out int macroEnd)) {
				FlushPlain();
				result.Append(input, i, macroEnd - i);
				i = macroEnd;
				continue;
			}

			// Environment variable e.g. %LocalAppData%
			if (input[i] == '%' && TryMatchEnvVar(input, i, out int envEnd)) {
				FlushPlain();
				result.Append(input, i, envEnd - i);
				i = envEnd;
				continue;
			}

			// URL e.g. https://...
			if (TryMatchUrl(input, i, out int urlEnd)) {
				FlushPlain();
				result.Append(input, i, urlEnd - i);
				i = urlEnd;
				continue;
			}

			// Protected technical/brand literals on word boundaries
			if (TryMatchProtectedLiteral(input, i, out int litLen)) {
				FlushPlain();
				result.Append(input, i, litLen);
				i += litLen;
				continue;
			}

			plain.Append(input[i]);
			i++;
		}

		FlushPlain();
		return result.ToString();
	}

	private static string TransformPluralBranch(string branch, Func<string, string> transformPlainText) {
		StringBuilder sb = new(branch.Length);
		int start = 0;
		for (int i = 0; i < branch.Length; i++) {
			if (branch[i] == '#') {
				if (i > start) {
					sb.Append(TransformPreservingTokens(branch[start..i], transformPlainText));
				}
				sb.Append('#');
				start = i + 1;
			}
		}
		if (start < branch.Length) {
			sb.Append(TransformPreservingTokens(branch[start..], transformPlainText));
		}
		return sb.ToString();
	}

	private static bool TryMatchMacro(string text, int start, out int end) {
		end = start;
		int i = start + 1;
		if (i >= text.Length || !IsMacroStart(text[i])) {
			return false;
		}
		i++;
		while (i < text.Length && IsMacroChar(text[i])) {
			i++;
		}
		if (i < text.Length && text[i] == '>') {
			end = i + 1;
			return true;
		}
		return false;
	}

	private static bool TryMatchEnvVar(string text, int start, out int end) {
		end = start;
		int i = start + 1;
		if (i >= text.Length || !char.IsLetter(text[i])) {
			return false;
		}
		while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) {
			i++;
		}
		if (i < text.Length && text[i] == '%') {
			end = i + 1;
			return true;
		}
		return false;
	}

	private static bool TryMatchUrl(string text, int start, out int end) {
		end = start;
		bool isHttp = string.Compare(text, start, "http://", 0, 7, StringComparison.OrdinalIgnoreCase) == 0;
		bool isHttps = !isHttp && string.Compare(text, start, "https://", 0, 8, StringComparison.OrdinalIgnoreCase) == 0;
		if (!isHttp && !isHttps) {
			return false;
		}
		int i = start + (isHttps ? 8 : 7);
		while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '"' && text[i] != '\'' && text[i] != ')') {
			i++;
		}
		end = i;
		return true;
	}

	private static bool TryMatchProtectedLiteral(string text, int start, out int length) {
		length = 0;
		foreach (string literal in ProtectedLiterals) {
			if (start + literal.Length > text.Length) {
				continue;
			}
			if (string.Compare(text, start, literal, 0, literal.Length, StringComparison.Ordinal) != 0) {
				continue;
			}
			bool needsLeftBoundary = char.IsLetterOrDigit(literal[0]);
			bool needsRightBoundary = char.IsLetterOrDigit(literal[^1]);
			bool leftOk = !needsLeftBoundary || start == 0 || !char.IsLetterOrDigit(text[start - 1]);
			bool rightOk = !needsRightBoundary || start + literal.Length >= text.Length || !char.IsLetterOrDigit(text[start + literal.Length]);
			if (leftOk && rightOk) {
				length = literal.Length;
				return true;
			}
		}
		return false;
	}

	private static bool IsMacroStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
	private static bool IsMacroChar(char c) => IsMacroStart(c) || (c >= '0' && c <= '9') || c == '-';
}
