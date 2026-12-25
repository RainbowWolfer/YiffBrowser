using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

public static class TagMatcher {
	private const int MaxCachedExpressions = 8192;
	public const int MaxNestingDepth = 64;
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
		if (first is '-' or '!' or '~' or '(' or ')' or '"') {
			plainTag = string.Empty;
			return false;
		}

		for (int i = 0; i < span.Length; i++) {
			char c = span[i];
			if (char.IsWhiteSpace(c) || c is '|' or '&' or ':' or '(' or ')' or '"') {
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
		error = parsed.Error == null ? null : FormatError(parsed.Error.Value);
		return parsed.Error == null;
	}

	private static string FormatError(TagExpressionError err) {
		LocalizationService loc = LocalizationService.Instance;
		return err.Kind switch {
			TagExpressionErrorKind.UnterminatedQuote => loc.GetString(LocKeys.E621_TagsManagement_TagError_UnterminatedQuote),
			TagExpressionErrorKind.EmptyQuote => loc.GetString(LocKeys.E621_TagsManagement_TagError_EmptyQuote),
			TagExpressionErrorKind.Unexpected => loc.Format(LocKeys.E621_TagsManagement_TagError_Unexpected, err.Arg ?? string.Empty),
			TagExpressionErrorKind.TooDeep => loc.Format(LocKeys.E621_TagsManagement_TagError_TooDeep, MaxNestingDepth),
			TagExpressionErrorKind.ExpectedAfterOp => loc.Format(LocKeys.E621_TagsManagement_TagError_ExpectedAfterOp, err.Arg ?? string.Empty),
			TagExpressionErrorKind.UnexpectedEnd => loc.GetString(LocKeys.E621_TagsManagement_TagError_UnexpectedEnd),
			TagExpressionErrorKind.EmptyGroup => loc.GetString(LocKeys.E621_TagsManagement_TagError_EmptyGroup),
			TagExpressionErrorKind.MissingClosingParen => loc.GetString(LocKeys.E621_TagsManagement_TagError_MissingClosingParen),
			_ => err.Arg ?? string.Empty,
		};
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
				if (!negated && tag.IsPlainTag) {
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

	private readonly record struct ExprToken(TokenKind Kind, string Text, bool IsQuoted = false);

	private enum TagExpressionErrorKind : byte {
		UnterminatedQuote,
		EmptyQuote,
		Unexpected,
		TooDeep,
		ExpectedAfterOp,
		UnexpectedEnd,
		EmptyGroup,
		MissingClosingParen,
	}

	private readonly record struct TagExpressionError(TagExpressionErrorKind Kind, string? Arg = null);

	private sealed record ParsedExpression(ExprNode? Root, TagExpressionError? Error);

	private abstract class ExprNode {
		public abstract bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post);
	}

	private enum MetaKind : byte {
		PlainTag,
		Rating,
		User,
		UserId,
		Id,
		Score,
		FavCount,
		CommentCount,
		Width,
		Height,
		Mpixels,
		FileType,
		Status,
		Pool,
		Parent,
		Duration,
		FileSize,
		TagCount,
	}

	private enum NumberCompareOp : byte {
		Invalid,
		Equal,
		GreaterThan,
		GreaterOrEqual,
		LessThan,
		LessOrEqual,
		Range,
	}

	private enum StatusTarget : byte {
		Invalid,
		Pending,
		Flagged,
		Deleted,
		Active,
		Any,
	}

	private enum RelationTarget : byte {
		Invalid,
		Any,
		None,
		SpecificId,
	}

	private readonly record struct NumberPredicate(NumberCompareOp Op, double Value, double MaxValue = 0d) {
		public bool Matches(double actual) => Op switch {
			NumberCompareOp.Equal => Math.Abs(actual - Value) < 0.0000001d,
			NumberCompareOp.GreaterThan => actual > Value,
			NumberCompareOp.GreaterOrEqual => actual >= Value,
			NumberCompareOp.LessThan => actual < Value,
			NumberCompareOp.LessOrEqual => actual <= Value,
			NumberCompareOp.Range => actual >= Value && actual <= MaxValue,
			_ => false,
		};
	}

	private sealed class TagNode : ExprNode {
		private readonly MetaKind kind;
		private readonly E621Rating ratingTarget;
		private readonly string stringArg;
		private readonly NumberPredicate numberPredicate;
		private readonly double fileSizeMultiplier;
		private readonly bool isAnimType;
		private readonly StatusTarget statusTarget;
		private readonly RelationTarget relationTarget;
		private readonly int relationId;

		public string Token { get; }
		public bool IsQuoted { get; }
		public bool IsPlainTag => kind == MetaKind.PlainTag && (IsQuoted || !Token.Contains(':'));
		public bool RequiresPost => kind is not MetaKind.PlainTag and not MetaKind.Rating;

		public TagNode(string token, bool isQuoted = false) {
			Token = token;
			IsQuoted = isQuoted;
			stringArg = string.Empty;
			fileSizeMultiplier = 1d;

			if (isQuoted) {
				kind = MetaKind.PlainTag;
				return;
			}

			if (TryParseRating(token, out E621Rating parsedRating)) {
				kind = MetaKind.Rating;
				ratingTarget = parsedRating;
				return;
			}

			if (TryCompileMeta(
				token,
				out kind,
				out stringArg,
				out numberPredicate,
				out fileSizeMultiplier,
				out isAnimType,
				out statusTarget,
				out relationTarget,
				out relationId)) {
				return;
			}

			kind = MetaKind.PlainTag;
		}

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) => kind switch {
			MetaKind.PlainTag => tags.Contains(Token),
			MetaKind.Rating => rating.HasValue && rating.Value == ratingTarget,
			MetaKind.User => post != null && string.Equals(post.UploaderName, stringArg, StringComparison.OrdinalIgnoreCase),
			MetaKind.UserId => post != null && numberPredicate.Matches(post.UploaderId),
			MetaKind.Id => post != null && numberPredicate.Matches(post.ID),
			MetaKind.Score => post != null && numberPredicate.Matches(post.Score?.Total ?? 0),
			MetaKind.FavCount => post != null && numberPredicate.Matches(post.FavCount),
			MetaKind.CommentCount => post != null && numberPredicate.Matches(post.CommentCount),
			MetaKind.Width => post?.File != null && numberPredicate.Matches(post.File.Width),
			MetaKind.Height => post?.File != null && numberPredicate.Matches(post.File.Height),
			MetaKind.Mpixels => post?.File != null && numberPredicate.Matches(post.File.Width * (double)post.File.Height / 1_000_000d),
			MetaKind.FileType => post != null && MatchesCompiledFileType(post, stringArg, isAnimType),
			MetaKind.Status => post != null && MatchesCompiledStatus(post, statusTarget),
			MetaKind.Pool => post != null && MatchesCompiledPool(post, relationTarget, relationId),
			MetaKind.Parent => post != null && MatchesCompiledParent(post, relationTarget, relationId),
			MetaKind.Duration => post?.Duration != null
				&& double.TryParse(post.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out double duration)
				&& numberPredicate.Matches(duration),
			MetaKind.FileSize => post?.File != null && numberPredicate.Matches(post.File.Size / fileSizeMultiplier),
			MetaKind.TagCount => post != null && numberPredicate.Matches(post.Tags?.GetAllTags().Count ?? 0),
			_ => false,
		};
	}

	private sealed class NotNode(ExprNode operand) : ExprNode {
		public ExprNode Operand { get; } = operand;

		public override bool Evaluate(ISet<string> tags, E621Rating? rating, E621Post? post) {
			if (Operand is TagNode { RequiresPost: true } && post == null) {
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

	private static List<ExprToken> Tokenize(string input, out TagExpressionError? lexError) {
		lexError = null;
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

			if (c == '"') {
				i++;
				StringBuilder sb = new();
				bool closed = false;
				while (i < n) {
					char ch = input[i++];
					if (ch == '\\' && i < n && input[i] is '"' or '\\') {
						sb.Append(input[i++]);
						continue;
					}

					if (ch == '"') {
						closed = true;
						break;
					}

					sb.Append(ch);
				}

				if (!closed) {
					lexError = new TagExpressionError(TagExpressionErrorKind.UnterminatedQuote);
					return tokens;
				}

				if (sb.Length == 0) {
					lexError = new TagExpressionError(TagExpressionErrorKind.EmptyQuote);
					return tokens;
				}

				tokens.Add(new ExprToken(TokenKind.Tag, sb.ToString(), IsQuoted: true));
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
		List<ExprToken> tokens = Tokenize(input, out _);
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
		List<ExprToken> tokens = Tokenize(input, out TagExpressionError? lexError);
		if (lexError != null) {
			return new ParsedExpression(null, lexError);
		}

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
			return new ParsedExpression(null, new TagExpressionError(TagExpressionErrorKind.Unexpected, extra.Text));
		}

		return new ParsedExpression(root, null);
	}

	private sealed class Parser(List<ExprToken> tokens) {
		private int index;
		private int depth;

		public TagExpressionError? Error { get; private set; }
		public bool IsAtEnd => index >= tokens.Count;
		public ExprToken Current => tokens[index];

		private static bool CanStartItem(TokenKind kind) =>
			kind is TokenKind.Tag or TokenKind.LParen or TokenKind.Not or TokenKind.Tilde;

		private bool EnterDepth() {
			if (++depth > MaxNestingDepth) {
				Error = new TagExpressionError(TagExpressionErrorKind.TooDeep);
				return false;
			}

			return true;
		}

		private void ExitDepth() => depth--;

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
					Error = new TagExpressionError(TagExpressionErrorKind.ExpectedAfterOp, opText);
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
						Error = new TagExpressionError(TagExpressionErrorKind.ExpectedAfterOp, opText);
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
				Error = new TagExpressionError(TagExpressionErrorKind.UnexpectedEnd);
				return (null, false);
			}

			bool isTilde = false;
			if (Current.Kind == TokenKind.Tilde) {
				string opText = Current.Text;
				isTilde = true;
				index++;
				if (IsAtEnd || !CanStartItem(Current.Kind) || Current.Kind == TokenKind.Tilde) {
					Error = new TagExpressionError(TagExpressionErrorKind.ExpectedAfterOp, opText);
					return (null, false);
				}
			}

			ExprNode? node = ParseUnary();
			return (node, isTilde);
		}

		private ExprNode? ParseUnary() {
			if (IsAtEnd) {
				Error = new TagExpressionError(TagExpressionErrorKind.UnexpectedEnd);
				return null;
			}

			if (Current.Kind == TokenKind.Not) {
				string opText = Current.Text;
				index++;
				if (IsAtEnd || (Current.Kind is not TokenKind.Tag and not TokenKind.LParen and not TokenKind.Not)) {
					Error = new TagExpressionError(TagExpressionErrorKind.ExpectedAfterOp, opText);
					return null;
				}

				if (!EnterDepth()) {
					return null;
				}

				try {
					ExprNode? operand = ParseUnary();
					if (Error != null || operand == null) {
						return null;
					}

					return new NotNode(operand);
				} finally {
					ExitDepth();
				}
			}

			return ParsePrimary();
		}

		private ExprNode? ParsePrimary() {
			if (IsAtEnd) {
				Error = new TagExpressionError(TagExpressionErrorKind.UnexpectedEnd);
				return null;
			}

			ExprToken token = Current;
			if (token.Kind == TokenKind.Tag) {
				index++;
				return new TagNode(token.Text, token.IsQuoted);
			}

			if (token.Kind == TokenKind.LParen) {
				index++;
				if (!IsAtEnd && Current.Kind == TokenKind.RParen) {
					Error = new TagExpressionError(TagExpressionErrorKind.EmptyGroup);
					return null;
				}

				if (!EnterDepth()) {
					return null;
				}

				try {
					ExprNode? inner = ParseOr();
					if (Error != null || inner == null) {
						return null;
					}

					if (IsAtEnd || Current.Kind != TokenKind.RParen) {
						Error = new TagExpressionError(TagExpressionErrorKind.MissingClosingParen);
						return null;
					}

					index++;
					return inner;
				} finally {
					ExitDepth();
				}
			}

			Error = new TagExpressionError(TagExpressionErrorKind.Unexpected, token.Text);
			return null;
		}
	}

	private static bool TryParseRating(string token, out E621Rating rating) {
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

	private static bool TryCompileMeta(
		string token,
		out MetaKind kind,
		out string stringArg,
		out NumberPredicate numberPredicate,
		out double fileSizeMultiplier,
		out bool isAnimType,
		out StatusTarget statusTarget,
		out RelationTarget relationTarget,
		out int relationId) {
		kind = MetaKind.PlainTag;
		stringArg = string.Empty;
		numberPredicate = default;
		fileSizeMultiplier = 1d;
		isAnimType = false;
		statusTarget = StatusTarget.Invalid;
		relationTarget = RelationTarget.Invalid;
		relationId = 0;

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
			kind = MetaKind.User;
			stringArg = value;
			return true;
		}

		if (key.Equals("userid", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.UserId;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("id", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Id;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("score", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Score;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("favcount", StringComparison.OrdinalIgnoreCase) || key.Equals("fav_count", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.FavCount;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("comm", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comments", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("commentcount", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("comment_count", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.CommentCount;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("width", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Width;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("height", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Height;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("mpixels", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Mpixels;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("type", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("ext", StringComparison.OrdinalIgnoreCase)
			|| key.Equals("filetype", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.FileType;
			stringArg = NormalizeExt(value);
			isAnimType = IsAnim(stringArg);
			return true;
		}

		if (key.Equals("status", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Status;
			statusTarget = value.ToLowerInvariant() switch {
				"pending" => StatusTarget.Pending,
				"flagged" => StatusTarget.Flagged,
				"deleted" => StatusTarget.Deleted,
				"active" => StatusTarget.Active,
				"any" => StatusTarget.Any,
				_ => StatusTarget.Invalid,
			};
			return true;
		}

		if (key.Equals("pool", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Pool;
			CompileRelationTarget(value, out relationTarget, out relationId);
			return true;
		}

		if (key.Equals("parent", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Parent;
			CompileRelationTarget(value, out relationTarget, out relationId);
			return true;
		}

		if (key.Equals("duration", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.Duration;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		if (key.Equals("filesize", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.FileSize;
			CompileFileSizePredicate(value, out fileSizeMultiplier, out numberPredicate);
			return true;
		}

		if (key.Equals("tagcount", StringComparison.OrdinalIgnoreCase)) {
			kind = MetaKind.TagCount;
			numberPredicate = CompileNumberPredicate(value);
			return true;
		}

		return false;
	}

	private static void CompileRelationTarget(string value, out RelationTarget target, out int id) {
		id = 0;
		if (value.Equals("any", StringComparison.OrdinalIgnoreCase)) {
			target = RelationTarget.Any;
		} else if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) {
			target = RelationTarget.None;
		} else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) {
			target = RelationTarget.SpecificId;
		} else {
			target = RelationTarget.Invalid;
		}
	}

	private static void CompileFileSizePredicate(string value, out double multiplier, out NumberPredicate predicate) {
		string trimmed = value.Trim();
		multiplier = 1d;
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

		predicate = CompileNumberPredicate(trimmed);
	}

	private static NumberPredicate CompileNumberPredicate(string value) {
		ReadOnlySpan<char> span = value.AsSpan().Trim();
		int dots = span.IndexOf("..");
		if (dots >= 0) {
			ReadOnlySpan<char> left = span[..dots].Trim();
			ReadOnlySpan<char> right = span[(dots + 2)..].Trim();
			bool hasLeft = left.Length > 0;
			bool hasRight = right.Length > 0;
			if (!hasLeft && !hasRight) {
				return default;
			}
			double min = double.NegativeInfinity;
			double max = double.PositiveInfinity;
			if (hasLeft && !double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out min)) {
				return default;
			}
			if (hasRight && !double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out max)) {
				return default;
			}
			return new NumberPredicate(NumberCompareOp.Range, min, max);
		}

		NumberCompareOp op = NumberCompareOp.Equal;
		if (span.StartsWith(">=")) {
			op = NumberCompareOp.GreaterOrEqual;
			span = span[2..];
		} else if (span.StartsWith("<=")) {
			op = NumberCompareOp.LessOrEqual;
			span = span[2..];
		} else if (span.StartsWith('>')) {
			op = NumberCompareOp.GreaterThan;
			span = span[1..];
		} else if (span.StartsWith('<')) {
			op = NumberCompareOp.LessThan;
			span = span[1..];
		} else if (span.StartsWith('=')) {
			span = span[1..];
		}

		if (!double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out double expected)) {
			return default;
		}

		return new NumberPredicate(op, expected);
	}

	private static bool MatchesCompiledStatus(E621Post post, StatusTarget target) {
		bool pending = post.Flags?.pending == true;
		bool flagged = post.Flags?.flagged == true;
		bool deleted = post.Flags?.deleted == true;
		return target switch {
			StatusTarget.Pending => pending,
			StatusTarget.Flagged => flagged,
			StatusTarget.Deleted => deleted,
			StatusTarget.Active => !pending && !deleted,
			StatusTarget.Any => true,
			_ => false,
		};
	}

	private static bool MatchesCompiledPool(E621Post post, RelationTarget target, int poolId) => target switch {
		RelationTarget.Any => post.Pools is { Count: > 0 },
		RelationTarget.None => post.Pools is not { Count: > 0 },
		RelationTarget.SpecificId => post.Pools != null && post.Pools.Contains(poolId),
		_ => false,
	};

	private static bool MatchesCompiledParent(E621Post post, RelationTarget target, int parentId) => target switch {
		RelationTarget.Any => post.Relationships?.ParentId is > 0,
		RelationTarget.None => post.Relationships?.ParentId is null or <= 0,
		RelationTarget.SpecificId => post.Relationships?.ParentId == parentId || post.ID == parentId,
		_ => false,
	};

	private static bool MatchesCompiledFileType(E621Post post, string wantedExt, bool wantedIsAnim) {
		if (wantedExt.Length == 0) {
			return false;
		}

		string actual = NormalizeExt(post.File?.Ext);
		if (actual.Length == 0) {
			return false;
		}

		if (wantedIsAnim && IsAnim(actual)) {
			return true;
		}

		return actual == wantedExt;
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
}
