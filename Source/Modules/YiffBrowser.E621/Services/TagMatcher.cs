using System.Globalization;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public static class TagMatcher {
	public static bool MatchesBlacklistLines(ISet<string> tags, E621Rating rating, IEnumerable<string>? lines, E621Post? post = null) {
		if (lines == null) {
			return false;
		}

		foreach (string line in lines) {
			if (MatchesBlacklistLine(tags, rating, line, post)) {
				return true;
			}
		}

		return false;
	}

	public static bool MatchesBlacklistLine(ISet<string> tags, E621Rating rating, string? line, E621Post? post = null) {
		if (string.IsNullOrWhiteSpace(line)) {
			return false;
		}

		string[] tokens = SplitTokens(line);
		if (tokens.Length == 0) {
			return false;
		}

		foreach (string token in tokens) {
			if (!MatchesToken(tags, rating, token, post)) {
				return false;
			}
		}

		return true;
	}

	public static bool MatchesAllTags(ISet<string> tags, IEnumerable<string>? required, E621Post? post = null) {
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
			if (!MatchesToken(tags, post?.Rating, trimmed, post)) {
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

	private static bool MatchesToken(ISet<string> tags, E621Rating? rating, string token, E621Post? post) {
		if (token.StartsWith('-')) {
			string negated = token[1..];
			if (negated.Length == 0) {
				return true;
			}

			return !MatchesPositiveToken(tags, rating, negated, post);
		}

		return MatchesPositiveToken(tags, rating, token, post);
	}

	private static bool MatchesPositiveToken(ISet<string> tags, E621Rating? rating, string token, E621Post? post) {
		if (TryMatchRating(token, out E621Rating required)) {
			return rating.HasValue && rating.Value == required;
		}

		if (TryMatchMeta(token, post, out bool matched)) {
			return matched;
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

	private static bool TryMatchMeta(string token, E621Post? post, out bool matched) {
		matched = false;
		int colon = token.IndexOf(':');
		if (colon <= 0) {
			return false;
		}

		string key = token[..colon];
		string value = token[(colon + 1)..].Trim().Trim('"');
		if (value.Length == 0) {
			return false;
		}

		if (key.Equals("user", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && string.Equals(post.UploaderName, value, StringComparison.OrdinalIgnoreCase);
			return true;
		}

		if (key.Equals("userid", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && TryCompareNumber(value, post.UploaderId);
			return true;
		}

		if (key.Equals("id", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && TryCompareNumber(value, post.ID);
			return true;
		}

		if (key.Equals("score", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && TryCompareNumber(value, post.Score?.Total ?? 0);
			return true;
		}

		if (key.Equals("favcount", StringComparison.OrdinalIgnoreCase) || key.Equals("fav_count", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && TryCompareNumber(value, post.FavCount);
			return true;
		}

		if (key.Equals("comm", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comments", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("commentcount", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comment_count", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && TryCompareNumber(value, post.CommentCount);
			return true;
		}

		if (key.Equals("width", StringComparison.OrdinalIgnoreCase)) {
			matched = post?.File != null && TryCompareNumber(value, post.File.Width);
			return true;
		}

		if (key.Equals("height", StringComparison.OrdinalIgnoreCase)) {
			matched = post?.File != null && TryCompareNumber(value, post.File.Height);
			return true;
		}

		if (key.Equals("mpixels", StringComparison.OrdinalIgnoreCase)) {
			if (post?.File == null) {
				matched = false;
				return true;
			}

			double mpixels = post.File.Width * (double)post.File.Height / 1_000_000d;
			matched = TryCompareNumber(value, mpixels);
			return true;
		}

		if (key.Equals("type", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("ext", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("filetype", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && MatchesFileType(post, value);
			return true;
		}

		return false;
	}

	private static bool MatchesFileType(E621Post post, string value) {
		string actual = NormalizeExt(post.File?.Ext);
		string wanted = NormalizeExt(value);
		if (actual.Length == 0 || wanted.Length == 0) {
			return false;
		}

		if (IsAnim(actual) && IsAnim(wanted)) {
			return true;
		}

		return actual == wanted;
	}

	private static string NormalizeExt(string? ext) {
		if (string.IsNullOrWhiteSpace(ext)) {
			return string.Empty;
		}

		string value = ext.Trim().TrimStart('.').ToLowerInvariant();
		return value switch {
			"jpeg" => "jpg",
			_ => value,
		};
	}

	private static bool IsAnim(string ext) => ext is "swf" or "anim";

	private static bool TryCompareNumber(string value, double actual) {
		ReadOnlySpan<char> span = value.AsSpan().Trim();
		string op = "=";
		if (span.StartsWith(">=")) {
			op = ">=";
			span = span[2..];
		} else if (span.StartsWith("<=")) {
			op = "<=";
			span = span[2..];
		} else if (span.StartsWith('>')) {
			op = ">";
			span = span[1..];
		} else if (span.StartsWith('<')) {
			op = "<";
			span = span[1..];
		} else if (span.StartsWith('=')) {
			span = span[1..];
		}

		if (!double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out double expected)) {
			return false;
		}

		return op switch {
			">=" => actual >= expected,
			"<=" => actual <= expected,
			">" => actual > expected,
			"<" => actual < expected,
			_ => Math.Abs(actual - expected) < 0.0000001d,
		};
	}
}
