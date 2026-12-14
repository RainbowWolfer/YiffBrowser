using Xunit;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class TagMatcherTests {
	private static HashSet<string> Tags(params string[] tags) => new(tags, StringComparer.OrdinalIgnoreCase);

	[Fact]
	public void Line_Requires_All_Tokens() {
		HashSet<string> tags = Tags("feet", "cum", "male");
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Explicit, "feet cum"));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Explicit, "feet diapers"));
	}

	[Fact]
	public void Lines_Are_Or() {
		HashSet<string> tags = Tags("gore");
		Assert.True(TagMatcher.MatchesBlacklistLines(tags, E621Rating.Explicit, ["scat", "gore"]));
		Assert.False(TagMatcher.MatchesBlacklistLines(tags, E621Rating.Explicit, ["scat", "diapers"]));
	}

	[Fact]
	public void Negated_Tag_Must_Be_Absent() {
		HashSet<string> withComic = Tags("gore", "comic");
		HashSet<string> withoutComic = Tags("gore");
		Assert.False(TagMatcher.MatchesBlacklistLine(withComic, E621Rating.Explicit, "gore -comic"));
		Assert.True(TagMatcher.MatchesBlacklistLine(withoutComic, E621Rating.Explicit, "gore -comic"));
	}

	[Theory]
	[InlineData("rating:e", E621Rating.Explicit, true)]
	[InlineData("rating:explicit", E621Rating.Explicit, true)]
	[InlineData("rating:s", E621Rating.Explicit, false)]
	[InlineData("rating:safe", E621Rating.Safe, true)]
	[InlineData("rating:q", E621Rating.Questionable, true)]
	public void Rating_Tokens(string token, E621Rating rating, bool expected) => Assert.Equal(expected, TagMatcher.MatchesBlacklistLine(Tags("wolf"), rating, token));

	[Fact]
	public void Empty_And_Whitespace_Lines_Do_Not_Match() {
		HashSet<string> tags = Tags("wolf");
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "   "));
		Assert.False(TagMatcher.MatchesBlacklistLines(tags, E621Rating.Safe, ["", "  "]));
	}

	[Fact]
	public void Matching_Is_Case_Insensitive() => Assert.True(TagMatcher.MatchesBlacklistLine(Tags("Feet"), E621Rating.Safe, "FEET"));

	[Fact]
	public void Highlight_Requires_Every_Tag() {
		HashSet<string> tags = Tags("feet", "cum", "male");
		Assert.True(TagMatcher.MatchesAllTags(tags, ["feet", "cum"]));
		Assert.False(TagMatcher.MatchesAllTags(tags, ["feet", "diapers"]));
		Assert.False(TagMatcher.MatchesAllTags(tags, Array.Empty<string>()));
	}

	[Fact]
	public void SplitLines_Trims_And_Drops_Blanks() {
		string[] lines = TagMatcher.SplitLines("feet\r\n\ncum  \n");
		Assert.Equal(["feet", "cum"], lines);
	}

	[Fact]
	public void Meta_Score_And_Favcount_Compare_Against_Post() {
		E621Post post = new() {
			Rating = E621Rating.Safe,
			FavCount = 8,
			Score = new Score { Total = 12 },
			Tags = new Tags { General = ["wolf"] },
		};
		HashSet<string> tags = post.Tags.GetAllTags();
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:>=10", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:<10", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "favcount:>5", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "favcount:<=5", post));
	}

	[Fact]
	public void Meta_User_Id_Size_And_Type() {
		E621Post post = new() {
			ID = 42,
			UploaderId = 7,
			UploaderName = "Alice",
			Rating = E621Rating.Explicit,
			File = new YiffBrowser.E621.Models.E621.File { Width = 1920, Height = 1080, Ext = "jpeg" },
			Tags = new Tags { General = ["wolf"] },
		};
		HashSet<string> tags = post.Tags.GetAllTags();
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "user:alice", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "user:bob", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "userid:7 id:42", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "width:>=1000 height:<2000", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "type:jpg", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "ext:jpeg", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "type:webm", post));
	}

	[Fact]
	public void Meta_Without_Post_Does_Not_Fall_Through_As_Tag() {
		HashSet<string> tags = Tags("score:>=10");
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "score:>=10"));
	}

	[Fact]
	public void Meta_Negated_User_Requires_Absence() {
		E621Post post = new() {
			UploaderName = "Alice",
			Rating = E621Rating.Safe,
			Tags = new Tags { General = ["wolf"] },
		};
		HashSet<string> tags = post.Tags.GetAllTags();
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "wolf -user:alice", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "wolf -user:bob", post));
	}

	[Fact]
	public void Bare_Dash_Does_Not_Match_Everything() {
		HashSet<string> tags = Tags("wolf");
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "-"));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "wolf -"));
	}

	[Fact]
	public void Negated_Meta_Without_Post_Returns_False() {
		HashSet<string> tags = Tags("wolf");
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "-score:>=10"));
	}

	[Fact]
	public void Numeric_Range_Syntax_Matches_Inclusive_And_Open_Bounds() {
		E621Post post = new() {
			Rating = E621Rating.Safe,
			Score = new Score { Total = 25 },
			FavCount = 10,
			Tags = new Tags { General = ["wolf"] },
		};
		HashSet<string> tags = post.Tags.GetAllTags();
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:10..50", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:30..50", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:20..", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:..30", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "score:..20", post));
	}

	[Fact]
	public void Extended_Metatags_Match_Status_Pool_Parent_Duration_Filesize_And_Tagcount() {
		E621Post post = new() {
			ID = 100,
			Rating = E621Rating.Safe,
			Flags = new Flags { pending = true },
			Pools = [42, 99],
			Relationships = new Relationships { ParentId = 55 },
			Duration = "12.5",
			File = new YiffBrowser.E621.Models.E621.File { Size = 2 * 1024 * 1024, Ext = "webm" },
			Tags = new Tags { General = ["wolf", "forest", "solo"] },
		};
		HashSet<string> tags = post.Tags.GetAllTags();
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "status:pending", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "status:flagged", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "pool:42", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "pool:any", post));
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "pool:none", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "parent:55", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "parent:any", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "duration:10..20", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "filesize:>=1mb", post));
		Assert.True(TagMatcher.MatchesBlacklistLine(tags, post.Rating, "tagcount:3", post));
	}

	[Theory]
	[InlineData("wolf | fox", new[] { "wolf" }, true)]
	[InlineData("wolf | fox", new[] { "fox" }, true)]
	[InlineData("wolf | fox", new[] { "cat" }, false)]
	[InlineData("wolf || fox", new[] { "fox" }, true)]
	[InlineData("wolf OR fox", new[] { "wolf" }, true)]
	[InlineData("wolf or fox", new[] { "cat" }, false)]
	[InlineData("wolf AND fox", new[] { "wolf", "fox" }, true)]
	[InlineData("wolf AND fox", new[] { "wolf" }, false)]
	[InlineData("wolf && fox", new[] { "wolf", "fox" }, true)]
	[InlineData("wolf&fox", new[] { "wolf", "fox" }, true)]
	[InlineData("wolf fox | cat", new[] { "cat" }, true)]
	[InlineData("wolf fox | cat", new[] { "wolf", "fox" }, true)]
	[InlineData("wolf fox | cat", new[] { "wolf" }, false)]
	[InlineData("(wolf | fox) anthro", new[] { "fox", "anthro" }, true)]
	[InlineData("(wolf | fox) anthro", new[] { "fox" }, false)]
	[InlineData("(wolf|fox)&anthro", new[] { "wolf", "anthro" }, true)]
	[InlineData("wolf !feral", new[] { "wolf" }, true)]
	[InlineData("wolf !feral", new[] { "wolf", "feral" }, false)]
	[InlineData("wolf NOT feral", new[] { "wolf" }, true)]
	[InlineData("wolf -(feral | cub)", new[] { "wolf", "anthro" }, true)]
	[InlineData("wolf -(feral | cub)", new[] { "wolf", "feral" }, false)]
	[InlineData("wolf !(feral | cub)", new[] { "wolf", "cub" }, false)]
	[InlineData("NOT (feral OR cub)", new[] { "wolf" }, true)]
	[InlineData("~wolf ~fox anthro", new[] { "wolf", "anthro" }, true)]
	[InlineData("~wolf ~fox anthro", new[] { "fox", "anthro" }, true)]
	[InlineData("~wolf ~fox anthro", new[] { "cat", "anthro" }, false)]
	[InlineData("~wolf ~fox anthro", new[] { "wolf" }, false)]
	[InlineData("(~wolf ~fox) (~male ~female)", new[] { "fox", "female" }, true)]
	[InlineData("(~wolf ~fox) (~male ~female)", new[] { "fox" }, false)]
	[InlineData("~(wolf fox) ~cat", new[] { "cat" }, true)]
	[InlineData("~(wolf fox) ~cat", new[] { "wolf", "fox" }, true)]
	[InlineData("~(wolf fox) ~cat", new[] { "wolf" }, false)]
	public void Boolean_Expressions_Evaluate_Correctly(string expression, string[] postTags, bool expected) {
		HashSet<string> tags = Tags(postTags);
		Assert.Equal(expected, TagMatcher.MatchesExpression(tags, expression));
		Assert.Equal(expected, TagMatcher.MatchesAllTags(tags, TagMatcher.SplitTokens(expression)));
	}

	[Fact]
	public void Tags_With_Internal_Parentheses_And_Hyphens_Are_Preserved() {
		HashSet<string> tags = Tags("link_(legend_of_zelda)", "sci-fi");
		Assert.True(TagMatcher.MatchesExpression(tags, "(link_(legend_of_zelda) | zelda_(legend_of_zelda)) sci-fi -comic"));
		Assert.False(TagMatcher.MatchesExpression(tags, "(link_(legend_of_zelda) | zelda_(legend_of_zelda)) -sci-fi"));
	}

	[Fact]
	public void Metatags_Work_Inside_Boolean_Expressions() {
		E621Post webmHigh = new() {
			Rating = E621Rating.Safe,
			Score = new Score { Total = 150 },
			File = new YiffBrowser.E621.Models.E621.File { Ext = "webm" },
			Tags = new Tags { General = ["wolf"] },
		};
		E621Post pngLow = new() {
			Rating = E621Rating.Safe,
			Score = new Score { Total = 20 },
			File = new YiffBrowser.E621.Models.E621.File { Ext = "png" },
			Tags = new Tags { General = ["wolf"] },
		};

		const string expr = "(type:webm | type:gif) score:>=100";
		Assert.True(TagMatcher.MatchesExpression(webmHigh.Tags.GetAllTags(), expr, webmHigh));
		Assert.False(TagMatcher.MatchesExpression(pngLow.Tags.GetAllTags(), expr, pngLow));
	}

	[Theory]
	[InlineData("(wolf | fox")]
	[InlineData("wolf | fox)")]
	[InlineData("()")]
	[InlineData("wolf |")]
	[InlineData("| wolf")]
	[InlineData("wolf AND")]
	[InlineData("wolf -")]
	[InlineData("wolf ~")]
	public void Invalid_Boolean_Expressions_Fail_Validation_And_Never_Match(string invalid) {
		Assert.False(TagMatcher.ValidateExpression(invalid, out string? error));
		Assert.False(string.IsNullOrWhiteSpace(error));
		Assert.False(TagMatcher.MatchesExpression(Tags("wolf", "fox"), invalid));
	}

	[Fact]
	public void ToE621SearchTokens_Converts_Boolean_Expressions_When_Possible() {
		string[] converted = TagMatcher.ToE621SearchTokens(["(wolf", "|", "fox)", "anthro", "!feral"]);
		Assert.Equal(["~wolf", "~fox", "anthro", "-feral"], converted);
	}

	[Fact]
	public void TagAutocompleteTextHelper_Extracts_Tokens_Across_Boolean_Operators() {
		TagTokenSpan? afterParen = TagAutocompleteTextHelper.GetCurrentToken("(wol", 4);
		Assert.NotNull(afterParen);
		Assert.Equal("", afterParen.Value.Prefix);
		Assert.Equal("wol", afterParen.Value.Query);

		TagTokenSpan? afterPipe = TagAutocompleteTextHelper.GetCurrentToken("wolf|fo", 7);
		Assert.NotNull(afterPipe);
		Assert.Equal("", afterPipe.Value.Prefix);
		Assert.Equal("fo", afterPipe.Value.Query);

		TagTokenSpan? negated = TagAutocompleteTextHelper.GetCurrentToken("(wolf | -fer)", 12);
		Assert.NotNull(negated);
		Assert.Equal("-", negated.Value.Prefix);
		Assert.Equal("fer", negated.Value.Query);

		TagTokenSpan? internalParen = TagAutocompleteTextHelper.GetCurrentToken("(link_(zel", 10);
		Assert.NotNull(internalParen);
		Assert.Equal("link_(zel", internalParen.Value.Query);

		Assert.Null(TagAutocompleteTextHelper.GetCurrentToken("wolf OR", 7));
		Assert.Null(TagAutocompleteTextHelper.GetCurrentToken("wolf AND", 8));
	}

	[Fact]
	public void TagAutocompleteTextHelper_Replaces_Token_Preserving_Operators_And_Prefixes() {
		TagTokenSpan span = TagAutocompleteTextHelper.GetCurrentToken("(wolf | -fer)", 12)!.Value;
		(string text, int caret) = TagAutocompleteTextHelper.ReplaceToken("(wolf | -fer)", span, "feral");
		Assert.Equal("(wolf | -feral)", text);
		Assert.Equal(14, caret);

		TagTokenSpan endSpan = TagAutocompleteTextHelper.GetCurrentToken("wolf | fo", 9)!.Value;
		(string endText, int endCaret) = TagAutocompleteTextHelper.ReplaceToken("wolf | fo", endSpan, "fox");
		Assert.Equal("wolf | fox ", endText);
		Assert.Equal(endText.Length, endCaret);

		TagTokenSpan metaSpan = TagAutocompleteTextHelper.GetCurrentToken("sco", 3)!.Value;
		(string metaText, _) = TagAutocompleteTextHelper.ReplaceToken("sco", metaSpan, "score:>=");
		Assert.Equal("score:>=", metaText);
	}

	[Fact]
	public void Large_Blacklist_Above_Old_Cache_Limit_Evaluates_Quickly() {
		List<string> rules = [];
		for (int i = 0; i < 900; i++) {
			rules.Add(i % 10 == 0 ? $"(rule_a_{i} | rule_b_{i}) -safe_{i}" : $"blocked_tag_{i}");
		}

		HashSet<string> postTags = Tags("wolf", "fox", "anthro", "solo", "hi_res");
		System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
		for (int p = 0; p < 200; p++) {
			Assert.False(TagMatcher.MatchesBlacklistLines(postTags, E621Rating.Safe, rules));
		}
		sw.Stop();
		Assert.True(sw.ElapsedMilliseconds < 500, $"Expected <500ms, took {sw.ElapsedMilliseconds}ms");
	}

	[Fact]
	public void Deeply_Nested_Parentheses_And_Negations_Fail_Safely_Without_StackOverflow() {
		string validNested = new string('(', 16) + "wolf" + new string(')', 16);
		Assert.True(TagMatcher.ValidateExpression(validNested, out string? validErr));
		Assert.Null(validErr);
		Assert.True(TagMatcher.MatchesExpression(Tags("wolf"), validNested));

		string deepParens = new string('(', 5000) + "wolf" + new string(')', 5000);
		Assert.False(TagMatcher.ValidateExpression(deepParens, out string? parensErr));
		Assert.Contains("too deep", parensErr, StringComparison.OrdinalIgnoreCase);
		Assert.False(TagMatcher.MatchesExpression(Tags("wolf"), deepParens));

		string deepNot = new string('!', 5000) + "wolf";
		Assert.False(TagMatcher.ValidateExpression(deepNot, out string? notErr));
		Assert.Contains("too deep", notErr, StringComparison.OrdinalIgnoreCase);
		Assert.False(TagMatcher.MatchesExpression(Tags("wolf"), deepNot));
	}

	[Fact]
	public void Quoted_Literals_Escape_Operators_Emoticons_Keywords_And_Metatags() {
		Assert.True(TagMatcher.MatchesExpression(Tags("-_-", "wolf"), "wolf \"-_-\""));
		Assert.False(TagMatcher.MatchesExpression(Tags("wolf"), "wolf \"-_-\""));
		Assert.True(TagMatcher.MatchesExpression(Tags("(-_-)"), "(\"-_-\" | \"(-_-)\")"));

		// Boolean keywords inside quotes act as literal tags, not operators.
		Assert.True(TagMatcher.MatchesExpression(Tags("or", "and"), "\"or\" AND \"and\""));
		Assert.False(TagMatcher.MatchesExpression(Tags("or"), "\"or\" AND \"and\""));

		// Escaped quotes and backslashes inside quoted literals.
		Assert.True(TagMatcher.MatchesExpression(Tags("a\"b"), "\"a\\\"b\""));
		Assert.True(TagMatcher.MatchesExpression(Tags("a\\b"), "\"a\\\\b\""));

		// Quoted metatag-like string matches literal tag directly without requiring post metadata.
		Assert.True(TagMatcher.MatchesExpression(Tags("score:>=10"), "\"score:>=10\""));

		// ExtractPositivePlainTags keeps positive quoted tags and skips negated ones.
		string[] extracted = [.. TagMatcher.ExtractPositivePlainTags("\"-_-\" -\"(-_-)\" \"3:3\"")];
		Assert.Equal(["-_-", "3:3"], extracted);
	}

	[Theory]
	[InlineData("\"unterminated")]
	[InlineData("wolf \"unterminated")]
	[InlineData("\"\"")]
	public void Invalid_Quoted_Literals_Fail_Validation_And_Never_Match(string expr) {
		Assert.False(TagMatcher.ValidateExpression(expr, out string? error));
		Assert.False(string.IsNullOrWhiteSpace(error));
		Assert.False(TagMatcher.MatchesExpression(Tags("wolf", "unterminated"), expr));
	}

	[Fact]
	public void Precompiled_Metatag_Rules_Evaluate_Quickly_At_Scale() {
		E621Post post = new() {
			ID = 42,
			UploaderId = 7,
			UploaderName = "Alice",
			Rating = E621Rating.Safe,
			FavCount = 120,
			CommentCount = 15,
			Score = new Score { Total = 250 },
			Flags = new Flags { pending = false },
			Pools = [42],
			Relationships = new Relationships { ParentId = 10 },
			Duration = "15.5",
			File = new YiffBrowser.E621.Models.E621.File { Width = 1920, Height = 1080, Size = 3 * 1024 * 1024, Ext = "webm" },
			Tags = new Tags { General = ["wolf", "anthro"] },
		};
		HashSet<string> postTags = post.Tags.GetAllTags();

		List<string> rules = [];
		for (int i = 0; i < 400; i++) {
			rules.Add($"(score:>={1000 + i} | favcount:>={500 + i} | filesize:>={10 + i}mb | duration:{30 + i}..{60 + i} | user:nobody_{i} | type:png)");
		}

		System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
		for (int p = 0; p < 200; p++) {
			Assert.False(TagMatcher.MatchesBlacklistLines(postTags, post.Rating, rules, post));
		}
		sw.Stop();
		Assert.True(sw.ElapsedMilliseconds < 500, $"Expected <500ms, took {sw.ElapsedMilliseconds}ms");
	}
}
