using System.Globalization;
using System.Text;

namespace YiffBrowser.BaseFramework.Localization;

public static class LocFormatter {
	public static string FormatPositional(string template, ReadOnlySpan<object?> args, CultureInfo? culture = null) {
		if (args.Length == 0 || template.IndexOf('{') < 0) {
			return template;
		}

		Dictionary<string, object?> map = new(args.Length, StringComparer.Ordinal);
		for (int i = 0; i < args.Length; i++) {
			map[i.ToString(CultureInfo.InvariantCulture)] = args[i];
		}
		return FormatInternal(template, map, culture ?? CultureInfo.InvariantCulture);
	}

	public static string FormatNamed(string template, ReadOnlySpan<(string Name, object? Value)> args, CultureInfo? culture = null) {
		if (args.Length == 0 || template.IndexOf('{') < 0) {
			return template;
		}

		Dictionary<string, object?> map = new(args.Length, StringComparer.Ordinal);
		for (int i = 0; i < args.Length; i++) {
			map[args[i].Name] = args[i].Value;
		}
		return FormatInternal(template, map, culture ?? CultureInfo.InvariantCulture);
	}

	public static string FormatDictionary(string template, IReadOnlyDictionary<string, object?> args, CultureInfo? culture = null) {
		if (args.Count == 0 || template.IndexOf('{') < 0) {
			return template;
		}
		return FormatInternal(template, args, culture ?? CultureInfo.InvariantCulture);
	}

	public static HashSet<string> ExtractPlaceholders(string template) {
		HashSet<string> names = new(StringComparer.Ordinal);
		ExtractPlaceholdersRecursive(template, names);
		return names;
	}

	public static HashSet<string> ExtractMacros(string template) {
		HashSet<string> macros = new(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(template)) {
			return macros;
		}

		int i = 0;
		while (i < template.Length) {
			if (template[i] != '<') {
				i++;
				continue;
			}
			int end = i + 1;
			if (end < template.Length && IsMacroStartChar(template[end])) {
				end++;
				while (end < template.Length && IsMacroChar(template[end])) {
					end++;
				}
				if (end < template.Length && template[end] == '>') {
					macros.Add(template.Substring(i, end - i + 1));
					i = end + 1;
					continue;
				}
			}
			i++;
		}
		return macros;
	}

	private static bool IsMacroStartChar(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
	private static bool IsMacroChar(char c) => IsMacroStartChar(c) || (c >= '0' && c <= '9') || c == '-';

	private static void ExtractPlaceholdersRecursive(string text, HashSet<string> names) {
		int i = 0;
		while (i < text.Length) {
			char c = text[i];
			if (c == '{') {
				if (i + 1 < text.Length && text[i + 1] == '{') {
					i += 2;
					continue;
				}
				int close = FindMatchingBrace(text, i);
				if (close < 0) {
					break;
				}
				string inner = text.Substring(i + 1, close - i - 1);
				if (TryParsePluralExpression(inner, out string argName, out Dictionary<string, string> branches)) {
					names.Add(argName);
					foreach (string branchBody in branches.Values) {
						ExtractPlaceholdersRecursive(branchBody, names);
					}
				} else {
					int sep = inner.IndexOf(':');
					string name = (sep >= 0 ? inner[..sep] : inner).Trim();
					if (name.Length > 0) {
						names.Add(name);
					}
				}
				i = close + 1;
			} else if (c == '}' && i + 1 < text.Length && text[i + 1] == '}') {
				i += 2;
			} else {
				i++;
			}
		}
	}

	private static string FormatInternal(
		string template,
		IReadOnlyDictionary<string, object?> args,
		CultureInfo culture,
		string? hashReplacement = null
	) {
		StringBuilder sb = new(template.Length + 16);
		int i = 0;
		while (i < template.Length) {
			char c = template[i];
			if (c == '#' && hashReplacement != null) {
				sb.Append(hashReplacement);
				i++;
				continue;
			}
			if (c == '{') {
				if (i + 1 < template.Length && template[i + 1] == '{') {
					sb.Append('{');
					i += 2;
					continue;
				}
				int close = FindMatchingBrace(template, i);
				if (close < 0) {
					throw new FormatException($"Unclosed '{{' at position {i} in localization template.");
				}

				string inner = template.Substring(i + 1, close - i - 1);
				if (TryParsePluralExpression(inner, out string argName, out Dictionary<string, string> branches)) {
					if (!args.TryGetValue(argName, out object? rawValue)) {
						throw new FormatException($"Missing plural argument '{argName}'.");
					}
					decimal numeric = ConvertToDecimal(rawValue);
					string category = ResolvePluralCategory(numeric, culture);
					if (!branches.TryGetValue(category, out string? branch)
						&& !branches.TryGetValue("other", out branch)) {
						throw new FormatException($"Plural expression for '{argName}' is missing an 'other' branch.");
					}
					string formattedNumber = FormatValue(rawValue, null, culture);
					sb.Append(FormatInternal(branch, args, culture, formattedNumber));
				} else {
					int sep = inner.IndexOf(':');
					string name = (sep >= 0 ? inner[..sep] : inner).Trim();
					string? format = sep >= 0 ? inner[(sep + 1)..] : null;
					if (!args.TryGetValue(name, out object? rawValue)) {
						throw new FormatException($"Missing format argument '{name}'.");
					}
					sb.Append(FormatValue(rawValue, format, culture));
				}

				i = close + 1;
			} else if (c == '}') {
				if (i + 1 < template.Length && template[i + 1] == '}') {
					sb.Append('}');
					i += 2;
				} else {
					throw new FormatException($"Unmatched '}}' at position {i} in localization template.");
				}
			} else {
				sb.Append(c);
				i++;
			}
		}
		return sb.ToString();
	}

	private static decimal ConvertToDecimal(object? value) {
		if (value is null) {
			return 0m;
		}
		return value switch {
			decimal d => d,
			int i => i,
			long l => l,
			short s => s,
			byte b => b,
			uint ui => ui,
			ulong ul => ul,
			double dbl => Convert.ToDecimal(dbl, CultureInfo.InvariantCulture),
			float f => Convert.ToDecimal(f, CultureInfo.InvariantCulture),
			string str when decimal.TryParse(str, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed) => parsed,
			IConvertible conv => conv.ToDecimal(CultureInfo.InvariantCulture),
			_ => 0m,
		};
	}

	private static string ResolvePluralCategory(decimal count, CultureInfo culture) {
		_ = culture;
		return count == 1m ? "one" : "other";
	}

	private static string FormatValue(object? value, string? format, CultureInfo culture) {
		if (value is null) {
			return string.Empty;
		}
		if (value is IFormattable formattable) {
			return formattable.ToString(format, culture);
		}
		return value.ToString() ?? string.Empty;
	}

	internal static int FindMatchingBrace(string text, int openIndex) {
		int depth = 0;
		for (int i = openIndex; i < text.Length; i++) {
			if (text[i] == '{') {
				depth++;
			} else if (text[i] == '}') {
				depth--;
				if (depth == 0) {
					return i;
				}
			}
		}
		return -1;
	}

	internal static bool TryParsePluralExpression(string inner, out string argName, out Dictionary<string, string> branches) {
		argName = string.Empty;
		branches = [];

		int firstComma = inner.IndexOf(',');
		if (firstComma <= 0) {
			return false;
		}

		int secondComma = inner.IndexOf(',', firstComma + 1);
		if (secondComma <= firstComma) {
			return false;
		}

		string kind = inner.Substring(firstComma + 1, secondComma - firstComma - 1).Trim();
		if (!string.Equals(kind, "plural", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		argName = inner[..firstComma].Trim();
		if (argName.Length == 0) {
			return false;
		}

		int i = secondComma + 1;
		while (i < inner.Length) {
			while (i < inner.Length && char.IsWhiteSpace(inner[i])) {
				i++;
			}
			if (i >= inner.Length) {
				break;
			}

			int keyStart = i;
			while (i < inner.Length && !char.IsWhiteSpace(inner[i]) && inner[i] != '{') {
				i++;
			}
			string selector = inner.Substring(keyStart, i - keyStart).Trim();
			while (i < inner.Length && char.IsWhiteSpace(inner[i])) {
				i++;
			}
			if (selector.Length == 0 || i >= inner.Length || inner[i] != '{') {
				return false;
			}
			int branchEnd = FindMatchingBrace(inner, i);
			if (branchEnd < 0) {
				return false;
			}
			branches[selector] = inner.Substring(i + 1, branchEnd - i - 1);
			i = branchEnd + 1;
		}

		return branches.Count > 0;
	}
}
