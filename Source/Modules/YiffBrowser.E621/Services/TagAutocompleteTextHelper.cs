namespace YiffBrowser.E621.Services;

public readonly record struct TagTokenSpan(int TokenStart, int TokenLength, string Prefix, string Query);

public static class TagAutocompleteTextHelper {
	public static TagTokenSpan? GetCurrentToken(string? text, int caretIndex) {
		if (string.IsNullOrEmpty(text)) {
			return null;
		}

		int caret = Math.Clamp(caretIndex, 0, text.Length);

		// Walk left from caret to find start of current tag token.
		int start = caret;
		while (start > 0) {
			char prev = text[start - 1];
			if (char.IsWhiteSpace(prev) || prev == '|' || prev == '&' || prev == ')') {
				break;
			}

			if (prev == '(' && IsGroupingOpenParen(text, start - 1)) {
				break;
			}

			start--;
		}

		// Compute how many tag-internal '(' were opened between start and caret.
		int tagParenDepth = 0;
		for (int i = start; i < caret; i++) {
			if (text[i] == '(') {
				tagParenDepth++;
			} else if (text[i] == ')' && tagParenDepth > 0) {
				tagParenDepth--;
			}
		}

		// Walk right from caret to find end of current tag token.
		int end = caret;
		while (end < text.Length) {
			char ch = text[end];
			if (char.IsWhiteSpace(ch) || ch == '|' || ch == '&') {
				break;
			}

			if (ch == '(') {
				tagParenDepth++;
				end++;
				continue;
			}

			if (ch == ')') {
				if (tagParenDepth > 0) {
					tagParenDepth--;
					end++;
					continue;
				}
				break;
			}

			end++;
		}

		if (end <= start) {
			return null;
		}

		string raw = text[start..end];
		int prefixLen = 0;
		while (prefixLen < raw.Length && raw[prefixLen] is '-' or '~' or '!') {
			prefixLen++;
		}

		string prefix = raw[..prefixLen];
		string query = raw[prefixLen..];
		if (query.Length == 0) {
			return null;
		}

		if (query.Equals("AND", StringComparison.OrdinalIgnoreCase)
			|| query.Equals("OR", StringComparison.OrdinalIgnoreCase)
			|| query.Equals("NOT", StringComparison.OrdinalIgnoreCase)) {
			return null;
		}

		return new TagTokenSpan(start, end - start, prefix, query);
	}

	public static (string Text, int CaretIndex) ReplaceToken(string text, TagTokenSpan span, string replacementTag) {
		text ??= string.Empty;
		string cleanTag = (replacementTag ?? string.Empty).Trim();
		if (cleanTag.Length == 0) {
			return (text, Math.Clamp(span.TokenStart + span.TokenLength, 0, text.Length));
		}

		// Avoid doubling prefix if the completion item already starts with the same prefix.
		string effectivePrefix = span.Prefix;
		if (effectivePrefix.Length > 0 && cleanTag.StartsWith(effectivePrefix, StringComparison.Ordinal)) {
			effectivePrefix = string.Empty;
		}

		string before = text[..span.TokenStart];
		string after = text[(span.TokenStart + span.TokenLength)..];
		string inserted = effectivePrefix + cleanTag;

		bool appendSpace = after.Length == 0 && !cleanTag.EndsWith(':') && !cleanTag.EndsWith('=');
		string spacer = appendSpace ? " " : string.Empty;

		string result = before + inserted + spacer + after;
		int newCaret = before.Length + inserted.Length + spacer.Length;
		return (result, newCaret);
	}

	private static bool IsGroupingOpenParen(string text, int parenIndex) {
		if (parenIndex == 0) {
			return true;
		}

		char before = text[parenIndex - 1];
		return char.IsWhiteSpace(before) || before is '(' or '|' or '&' or '-' or '!' or '~';
	}
}
