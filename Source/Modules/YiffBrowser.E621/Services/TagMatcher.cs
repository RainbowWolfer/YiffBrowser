using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public static class TagMatcher {
	public static bool MatchesBlacklistLines(ISet<string> tags, E621Rating rating, IEnumerable<string>? lines) {
		if (lines == null) {
			return false;
		}

		foreach (string line in lines) {
			if (MatchesBlacklistLine(tags, rating, line)) {
				return true;
			}
		}

		return false;
	}

	public static bool MatchesBlacklistLine(ISet<string> tags, E621Rating rating, string? line) {
		if (string.IsNullOrWhiteSpace(line)) {
			return false;
		}

		string[] tokens = SplitTokens(line);
		if (tokens.Length == 0) {
			return false;
		}

		foreach (string token in tokens) {
			if (!MatchesToken(tags, rating, token)) {
				return false;
			}
		}

		return true;
	}

	public static bool MatchesAllTags(ISet<string> tags, IEnumerable<string>? required) {
		if (required == null) {
			return false;
		}

		bool any = false;
		foreach (string token in required) {
			string trimmed = token.Trim();
			if (trimmed.Length == 0) {
				continue;
			}

			any = true;
			if (!MatchesToken(tags, rating: null, trimmed)) {
				return false;
			}
		}

		return any;
	}

	public static string[] SplitTokens(string text) {
		return text
			.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	public static string[] SplitLines(string? text) {
		if (string.IsNullOrWhiteSpace(text)) {
			return [];
		}

		return text
			.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	private static bool MatchesToken(ISet<string> tags, E621Rating? rating, string token) {
		if (token.StartsWith('-')) {
			string negated = token[1..];
			if (negated.Length == 0) {
				return true;
			}

			return !MatchesPositiveToken(tags, rating, negated);
		}

		return MatchesPositiveToken(tags, rating, token);
	}

	private static bool MatchesPositiveToken(ISet<string> tags, E621Rating? rating, string token) {
		if (TryMatchRating(token, out E621Rating required)) {
			return rating.HasValue && rating.Value == required;
		}

		return tags.Contains(token);
	}

	private static bool TryMatchRating(string token, out E621Rating rating) {
		rating = default;
		if (!token.StartsWith("rating:", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		string value = token["rating:".Length..].Trim();
		if (value.Equals("s", StringComparison.OrdinalIgnoreCase) || value.Equals("safe", StringComparison.OrdinalIgnoreCase)) {
			rating = E621Rating.Safe;
			return true;
		}

		if (value.Equals("q", StringComparison.OrdinalIgnoreCase) || value.Equals("questionable", StringComparison.OrdinalIgnoreCase)) {
			rating = E621Rating.Questionable;
			return true;
		}

		if (value.Equals("e", StringComparison.OrdinalIgnoreCase) || value.Equals("explicit", StringComparison.OrdinalIgnoreCase)) {
			rating = E621Rating.Explicit;
			return true;
		}

		return false;
	}
}
