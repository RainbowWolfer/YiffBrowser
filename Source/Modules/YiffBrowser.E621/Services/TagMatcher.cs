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

	public static bool MatchesAllTags(ISet<string> tags, IEnumerable<string>? required, E621Post? post = null, E621Rating? rating = null) {
		if (required == null) {
			return false;
		}

		E621Rating? effectiveRating = rating ?? post?.Rating;
		bool any = false;
		foreach (string token in required) {
			string trimmed = token.Trim();
			if (trimmed.Length == 0) {
				continue;
			}

			any = true;
			if (!MatchesToken(tags, effectiveRating, trimmed, post)) {
				return false;
			}
		}

		return any;
	}

	public static string[] SplitTokens(string text) => text
			.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
				// A lone "-" is an incomplete/invalid token; never match every post.
				return false;
			}

			// Without post metadata, a negated metatag cannot be verified as non-matching.
			if (post == null && IsKnownMetaToken(negated)) {
				return false;
			}

			return !MatchesPositiveToken(tags, rating, negated, post);
		}

		return MatchesPositiveToken(tags, rating, token, post);
	}

	private static bool IsKnownMetaToken(string token) {
		int colon = token.IndexOf(':');
		if (colon <= 0) {
			return false;
		}
		string key = token[..colon];
		return key.Equals("user", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("userid", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("id", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("score", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("favcount", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("fav_count", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comm", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comments", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("commentcount", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comment_count", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("width", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("height", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("mpixels", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("type", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("ext", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("filetype", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("status", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("pool", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("parent", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("duration", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("filesize", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("tagcount", StringComparison.OrdinalIgnoreCase);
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

		if (key.Equals("status", StringComparison.OrdinalIgnoreCase)) {
			matched = post != null && MatchesStatus(post, value);
			return true;
		}

		if (key.Equals("pool", StringComparison.OrdinalIgnoreCase)) {
			if (post == null) {
				matched = false;
			} else if (value.Equals("any", StringComparison.OrdinalIgnoreCase)) {
				matched = post.Pools is { Count: > 0 };
			} else if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) {
				matched = post.Pools is not { Count: > 0 };
			} else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int poolId)) {
				matched = post.Pools != null && post.Pools.Contains(poolId);
			}
			return true;
		}

		if (key.Equals("parent", StringComparison.OrdinalIgnoreCase)) {
			if (post == null) {
				matched = false;
			} else if (value.Equals("any", StringComparison.OrdinalIgnoreCase)) {
				matched = post.Relationships?.ParentId is > 0;
			} else if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) {
				matched = post.Relationships?.ParentId is null or <= 0;
			} else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parentId)) {
				matched = post.Relationships?.ParentId == parentId || post.ID == parentId;
			}
			return true;
		}

		if (key.Equals("duration", StringComparison.OrdinalIgnoreCase)) {
			matched = post?.Duration != null
				&& double.TryParse(post.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out double duration)
				&& TryCompareNumber(value, duration);
			return true;
		}

		if (key.Equals("filesize", StringComparison.OrdinalIgnoreCase)) {
			matched = post?.File != null && TryCompareFileSize(value, post.File.Size);
			return true;
		}

		if (key.Equals("tagcount", StringComparison.OrdinalIgnoreCase)) {
			int count = post?.Tags?.GetAllTags().Count ?? 0;
			matched = post != null && TryCompareNumber(value, count);
			return true;
		}

		return false;
	}

	private static bool MatchesStatus(E621Post post, string value) {
		bool pending = post.Flags?.pending == true;
		bool flagged = post.Flags?.flagged == true;
		bool deleted = post.Flags?.deleted == true;
		return value.ToLowerInvariant() switch {
			"pending" => pending,
			"flagged" => flagged,
			"deleted" => deleted,
			"active" => !pending && !deleted,
			"any" => true,
			_ => false,
		};
	}

	private static bool TryCompareFileSize(string value, long actualBytes) {
		string trimmed = value.Trim();
		double multiplier = 1d;
		if (trimmed.EndsWith("mb", StringComparison.OrdinalIgnoreCase)) {
			multiplier = 1024d * 1024d;
			trimmed = trimmed[..^2];
		} else if (trimmed.EndsWith("kb", StringComparison.OrdinalIgnoreCase)) {
			multiplier = 1024d;
			trimmed = trimmed[..^2];
		} else if (trimmed.EndsWith('m') || trimmed.EndsWith('M')) {
			multiplier = 1024d * 1024d;
			trimmed = trimmed[..^1];
		} else if (trimmed.EndsWith('k') || trimmed.EndsWith('K')) {
			multiplier = 1024d;
			trimmed = trimmed[..^1];
		}
		return TryCompareNumber(trimmed, actualBytes / multiplier);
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
		int dots = span.IndexOf("..");
		if (dots >= 0) {
			ReadOnlySpan<char> left = span[..dots].Trim();
			ReadOnlySpan<char> right = span[(dots + 2)..].Trim();
			bool hasLeft = left.Length > 0;
			bool hasRight = right.Length > 0;
			if (!hasLeft && !hasRight) {
				return false;
			}
			double min = double.NegativeInfinity;
			double max = double.PositiveInfinity;
			if (hasLeft && !double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out min)) {
				return false;
			}
			if (hasRight && !double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out max)) {
				return false;
			}
			return actual >= min && actual <= max;
		}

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
