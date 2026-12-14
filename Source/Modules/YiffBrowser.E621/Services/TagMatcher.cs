using System.Collections.Concurrent;
using System.Globalization;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public static class TagMatcher {
	private const int MaxCachedExpressions = 8192;
	private static readonly ConcurrentDictionary<string, ParsedExpression> ExpressionCache = new(StringComparer.Ordinal);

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

	public static bool MatchesBlacklistLine(ISet<string> tags, E621Rating rating, string? line, E621Post? post = null) =>
		MatchesExpression(tags, line, post, rating);

	public static bool MatchesAllTags(ISet<string> tags, IEnumerable<string>? required, E621Post? post = null, E621Rating? rating = null) {
		if (required == null) {
			return false;
		}

		if (required is IReadOnlyList<string> list) {
			if (list.Count == 0) {
				return false;
			}
			if (list.Count == 1) {
				return MatchesExpression(tags, list[0], post, rating ?? post?.Rating);
			}
		}

		string expression = JoinTokens(required);
		if (expression.Length == 0) {
			return false;
		}

		return MatchesExpression(tags, expression, post, rating ?? post?.Rating);
	}

	public static bool MatchesExpression(ISet<string> tags, string? expression, E621Post? post = null, E621Rating? rating = null) {
		if (string.IsNullOrWhiteSpace(expression)) {
			return false;
		}

		// Zero-allocation fast path for simple single plain tags (covers the vast majority of blacklist/highlight rules).
		if (IsSimplePlainTag(expression, out string plainTag)) {
			return tags.Contains(plainTag);
		}

		ParsedExpression parsed = GetOrParse(expression);
		if (parsed.Root == null) {
			return false;
		}

		return parsed.Root.Evaluate(tags, rating ?? post?.Rating, post);
	}

	private static bool IsSimplePlainTag(string expression, out string plainTag) {
		ReadOnlySpan<char> span = expression.AsSpan().Trim();
		if (span.Length == 0) {
			plainTag = string.Empty;
			return false;
		}

		char first = span[0];
		if (first is '-' or '!' or '~' or '(' or ')') {
			plainTag = string.Empty;
			return false;
		}

		for (int i = 0; i < span.Length; i++) {
			char c = span[i];
			if (char.IsWhiteSpace(c) || c is '|' or '&' or ':' or '(' or ')') {
				plainTag = string.Empty;
				return false;
			}
		}

		if (span.Equals("AND", StringComparison.OrdinalIgnoreCase)
			|| span.Equals("OR", StringComparison.OrdinalIgnoreCase)
			|| span.Equals("NOT", StringComparison.OrdinalIgnoreCase)) {
			plainTag = string.Empty;
			return false;
		}

		plainTag = span.Length == expression.Length ? expression : span.ToString();
		return true;
	}

	public static bool ValidateExpression(string? expression, out string? error) {
		if (string.IsNullOrWhiteSpace(expression)) {
			error = null;
			return true;
		}

		ParsedExpression parsed = GetOrParse(expression);
		error = parsed.Error;
		return parsed.Error == null;
	}

	public static IEnumerable<string> ExtractPositivePlainTags(IEnumerable<string>? tokens) {
		if (tokens == null) {
			return [];
		}

		return ExtractPositivePlainTags(JoinTokens(tokens));
	}

	public static IEnumerable<string> ExtractPositivePlainTags(string? expression) {
		if (string.IsNullOrWhiteSpace(expression)) {
			return [];
		}

		ParsedExpression parsed = GetOrParse(expression);
		List<string> results = [];
		if (parsed.Root != null) {
			CollectPositivePlainTags(parsed.Root, negated: false, results);
			return results;
		}

		// Graceful fallback for partially typed / invalid expressions.
		foreach (ExprToken token in TokenizeFallback(expression)) {
			if (token.Kind == TokenKind.Tag && !token.Text.Contains(':')) {
				results.Add(token.Text.ToLowerInvariant());
			}
		}
		return results;
	}

	public static string[] NormalizeExpressionTokens(string? text) {
		if (string.IsNullOrWhiteSpace(text)) {
			return [];
		}

		string[] raw = SplitTokens(text);
		for (int i = 0; i < raw.Length; i++) {
			string token = raw[i];
			if (token.Equals("AND", StringComparison.OrdinalIgnoreCase)) {
				raw[i] = "AND";
			} else if (token.Equals("OR", StringComparison.OrdinalIgnoreCase)) {
				raw[i] = "OR";
			} else if (token.Equals("NOT", StringComparison.OrdinalIgnoreCase)) {
				raw[i] = "NOT";
			} else {
				raw[i] = token.ToLowerInvariant();
			}
		}

		return raw;
	}

	/// <summary>
	/// Translates a highlight rule's boolean expression into e621-compatible search tokens where possible
	/// (e.g. "(wolf | fox) anthro -feral" -> ["~wolf", "~fox", "anthro", "-feral"]).
	/// </summary>
	public static string[] ToE621SearchTokens(IEnumerable<string>? tokens) {
		if (tokens == null) {
			return [];
		}

		string expression = JoinTokens(tokens);
		if (expression.Length == 0) {
			return [];
		}

		ParsedExpression parsed = GetOrParse(expression);
		if (parsed.Root != null) {
			List<string> converted = [];
			if (TryEmitE621SearchTokens(parsed.Root, converted)) {
				return [.. converted];
			}
		}

		return [.. ExtractPositivePlainTags(expression).Distinct(StringComparer.OrdinalIgnoreCase)];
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

	private static string JoinTokens(IEnumerable<string> tokens) {
		List<string>? parts = null;
		foreach (string raw in tokens) {
			if (string.IsNullOrWhiteSpace(raw)) {
				continue;
			}
			parts ??= [];
			parts.Add(raw.Trim());
		}

		return parts == null ? string.Empty : string.Join(" ", parts);
	}

	private static ParsedExpression GetOrParse(string expression) {
		string key = expression.Trim();
		if (ExpressionCache.TryGetValue(key, out ParsedExpression? cached)) {
			return cached;
		}

		ParsedExpression parsed = ParseExpression(key);
		if (ExpressionCache.Count >= MaxCachedExpressions) {
			ExpressionCache.Clear();
		}

		ExpressionCache[key] = parsed;
		return parsed;
	}

	private static void CollectPositivePlainTags(ExprNode node, bool negated, List<string> results) {
		switch (node) {
			case TagNode tag:
				if (!negated && !tag.Token.Contains(':')) {
					results.Add(tag.Token.ToLowerInvariant());
				}
				break;
			case NotNode not:
				CollectPositivePlainTags(not.Operand, !negated, results);
				break;
			case AndNode and:
				foreach (ExprNode child in and.Children) {
					CollectPositivePlainTags(child, negated, results);
				}
				break;
			case OrNode or:
				foreach (ExprNode child in or.Children) {
					CollectPositivePlainTags(child, negated, results);
				}
				break;
		}
	}

	private static bool TryEmitE621SearchTokens(ExprNode node, List<string> output) {
		switch (node) {
			case TagNode tag:
				output.Add(tag.Token);
				return true;
			case NotNode { Operand: TagNode innerTag }:
				output.Add("-" + innerTag.Token);
				return true;
			case OrNode or:
				foreach (ExprNode child in or.Children) {
					if (child is TagNode orTag) {
						output.Add("~" + orTag.Token);
					} else {
						return false;
					}
				}
				return true;
			case AndNode and:
				foreach (ExprNode child in and.Children) {
					if (!TryEmitE621SearchTokens(child, output)) {
						return false;
					}
				}
				return true;
			default:
				return false;
		}
	}

	private enum TokenKind {
		LParen,
		RParen,
		Or,
		And,
		Not,
		Tilde,
		Tag,
	}

	private readonly record struct ExprToken(TokenKind Kind, string Text);

	private sealed record ParsedExpression(ExprNode? Root, string? Error);

	private abstract class ExprNode {
		public abstract bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post);
	}

	private sealed class TagNode(string token) : ExprNode {
		public string Token { get; } = token;

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) =>
			MatchesPositiveToken(tags, rating, Token, post);
	}

	private sealed class NotNode(ExprNode operand) : ExprNode {
		public ExprNode Operand { get; } = operand;

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) {
			if (Operand is TagNode tagNode && post == null && IsKnownMetaToken(tagNode.Token)) {
				return false;
			}

			return !Operand.Evaluate(tags, rating, post);
		}
	}

	private sealed class AndNode(ExprNode[] children) : ExprNode {
		public ExprNode[] Children { get; } = children;

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) {
			for (int i = 0; i < Children.Length; i++) {
				if (!Children[i].Evaluate(tags, rating, post)) {
					return false;
				}
			}
			return true;
		}
	}

	private sealed class OrNode(ExprNode[] children) : ExprNode {
		public ExprNode[] Children { get; } = children;

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) {
			for (int i = 0; i < Children.Length; i++) {
				if (Children[i].Evaluate(tags, rating, post)) {
					return true;
				}
			}
			return false;
		}
	}

	private static List<ExprToken> Tokenize(string input) {
		List<ExprToken> tokens = [];
		int i = 0;
		int n = input.Length;

		while (i < n) {
			char c = input[i];
			if (char.IsWhiteSpace(c)) {
				i++;
				continue;
			}

			if (c == '(') {
				tokens.Add(new ExprToken(TokenKind.LParen, "("));
				i++;
				continue;
			}

			if (c == ')') {
				tokens.Add(new ExprToken(TokenKind.RParen, ")"));
				i++;
				continue;
			}

			if (c == '|') {
				if (i + 1 < n && input[i + 1] == '|') {
					tokens.Add(new ExprToken(TokenKind.Or, "||"));
					i += 2;
				} else {
					tokens.Add(new ExprToken(TokenKind.Or, "|"));
					i++;
				}
				continue;
			}

			if (c == '&') {
				if (i + 1 < n && input[i + 1] == '&') {
					tokens.Add(new ExprToken(TokenKind.And, "&&"));
					i += 2;
				} else {
					tokens.Add(new ExprToken(TokenKind.And, "&"));
					i++;
				}
				continue;
			}

			if (c == '-') {
				tokens.Add(new ExprToken(TokenKind.Not, "-"));
				i++;
				continue;
			}

			if (c == '!') {
				tokens.Add(new ExprToken(TokenKind.Not, "!"));
				i++;
				continue;
			}

			if (c == '~') {
				tokens.Add(new ExprToken(TokenKind.Tilde, "~"));
				i++;
				continue;
			}

			int start = i;
			int tagParenDepth = 0;
			while (i < n) {
				char ch = input[i];
				if (char.IsWhiteSpace(ch) || ch == '|' || ch == '&') {
					break;
				}

				if (ch == '(') {
					tagParenDepth++;
					i++;
					continue;
				}

				if (ch == ')') {
					if (tagParenDepth > 0) {
						tagParenDepth--;
						i++;
						continue;
					}
					break;
				}

				i++;
			}

			string word = input[start..i];
			if (word.Equals("OR", StringComparison.OrdinalIgnoreCase)) {
				tokens.Add(new ExprToken(TokenKind.Or, word));
			} else if (word.Equals("AND", StringComparison.OrdinalIgnoreCase)) {
				tokens.Add(new ExprToken(TokenKind.And, word));
			} else if (word.Equals("NOT", StringComparison.OrdinalIgnoreCase)) {
				tokens.Add(new ExprToken(TokenKind.Not, word));
			} else {
				tokens.Add(new ExprToken(TokenKind.Tag, word));
			}
		}

		return tokens;
	}

	private static IEnumerable<ExprToken> TokenizeFallback(string input) {
		List<ExprToken> tokens = Tokenize(input);
		bool skipNextTag = false;
		foreach (ExprToken token in tokens) {
			if (token.Kind == TokenKind.Not) {
				skipNextTag = true;
				continue;
			}

			if (token.Kind == TokenKind.Tag) {
				if (!skipNextTag) {
					yield return token;
				}
				skipNextTag = false;
				continue;
			}

			if (token.Kind != TokenKind.Tilde) {
				skipNextTag = false;
			}
		}
	}

	private static ParsedExpression ParseExpression(string input) {
		List<ExprToken> tokens = Tokenize(input);
		if (tokens.Count == 0) {
			return new ParsedExpression(null, null);
		}

		Parser parser = new(tokens);
		ExprNode? root = parser.ParseOr();
		if (parser.Error != null) {
			return new ParsedExpression(null, parser.Error);
		}

		if (!parser.IsAtEnd) {
			ExprToken extra = parser.Current;
			return new ParsedExpression(null, $"Unexpected '{extra.Text}'");
		}

		return new ParsedExpression(root, null);
	}

	private sealed class Parser(List<ExprToken> tokens) {
		private int index;

		public string? Error { get; private set; }
		public bool IsAtEnd => index >= tokens.Count;
		public ExprToken Current => tokens[index];

		private static bool CanStartItem(TokenKind kind) =>
			kind is TokenKind.Tag or TokenKind.LParen or TokenKind.Not or TokenKind.Tilde;

		public ExprNode? ParseOr() {
			ExprNode? left = ParseAnd();
			if (Error != null || left == null) {
				return null;
			}

			List<ExprNode>? branches = null;
			while (!IsAtEnd && Current.Kind == TokenKind.Or) {
				string opText = Current.Text;
				index++;
				if (IsAtEnd || !CanStartItem(Current.Kind)) {
					Error = $"Expected a tag or '(' after '{opText}'";
					return null;
				}

				ExprNode? right = ParseAnd();
				if (Error != null || right == null) {
					return null;
				}

				branches ??= [left];
				branches.Add(right);
			}

			return branches == null ? left : new OrNode([.. branches]);
		}

		private ExprNode? ParseAnd() {
			(ExprNode? firstNode, bool firstTilde) = ParseAndItem();
			if (Error != null || firstNode == null) {
				return null;
			}

			List<ExprNode> required = [];
			List<ExprNode>? tildeGroup = null;
			if (firstTilde) {
				tildeGroup = [firstNode];
			} else {
				required.Add(firstNode);
			}

			while (!IsAtEnd) {
				if (Current.Kind == TokenKind.And) {
					string opText = Current.Text;
					index++;
					if (IsAtEnd || !CanStartItem(Current.Kind)) {
						Error = $"Expected a tag or '(' after '{opText}'";
						return null;
					}
				} else if (!CanStartItem(Current.Kind)) {
					break;
				}

				(ExprNode? nextNode, bool nextTilde) = ParseAndItem();
				if (Error != null || nextNode == null) {
					return null;
				}

				if (nextTilde) {
					tildeGroup ??= [];
					tildeGroup.Add(nextNode);
				} else {
					required.Add(nextNode);
				}
			}

			if (tildeGroup != null) {
				ExprNode orBranch = tildeGroup.Count == 1 ? tildeGroup[0] : new OrNode([.. tildeGroup]);
				required.Add(orBranch);
			}

			return required.Count == 1 ? required[0] : new AndNode([.. required]);
		}

		private (ExprNode? Node, bool IsTilde) ParseAndItem() {
			if (IsAtEnd) {
				Error = "Unexpected end of expression";
				return (null, false);
			}

			bool isTilde = false;
			if (Current.Kind == TokenKind.Tilde) {
				string opText = Current.Text;
				isTilde = true;
				index++;
				if (IsAtEnd || !CanStartItem(Current.Kind) || Current.Kind == TokenKind.Tilde) {
					Error = $"Expected a tag or '(' after '{opText}'";
					return (null, false);
				}
			}

			ExprNode? node = ParseUnary();
			return (node, isTilde);
		}

		private ExprNode? ParseUnary() {
			if (IsAtEnd) {
				Error = "Unexpected end of expression";
				return null;
			}

			if (Current.Kind == TokenKind.Not) {
				string opText = Current.Text;
				index++;
				if (IsAtEnd || (Current.Kind is not TokenKind.Tag and not TokenKind.LParen and not TokenKind.Not)) {
					Error = $"Expected a tag or '(' after '{opText}'";
					return null;
				}

				ExprNode? operand = ParseUnary();
				if (Error != null || operand == null) {
					return null;
				}

				return new NotNode(operand);
			}

			return ParsePrimary();
		}

		private ExprNode? ParsePrimary() {
			if (IsAtEnd) {
				Error = "Unexpected end of expression";
				return null;
			}

			ExprToken token = Current;
			if (token.Kind == TokenKind.Tag) {
				index++;
				return new TagNode(token.Text);
			}

			if (token.Kind == TokenKind.LParen) {
				index++;
				if (!IsAtEnd && Current.Kind == TokenKind.RParen) {
					Error = "Empty group '()'";
					return null;
				}

				ExprNode? inner = ParseOr();
				if (Error != null || inner == null) {
					return null;
				}

				if (IsAtEnd || Current.Kind != TokenKind.RParen) {
					Error = "Missing closing ')'";
					return null;
				}

				index++;
				return inner;
			}

			Error = $"Unexpected '{token.Text}'";
			return null;
		}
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
