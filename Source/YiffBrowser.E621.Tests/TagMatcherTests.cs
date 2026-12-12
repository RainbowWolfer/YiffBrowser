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
	public void Rating_Tokens(string token, E621Rating rating, bool expected) {
		Assert.Equal(expected, TagMatcher.MatchesBlacklistLine(Tags("wolf"), rating, token));
	}

	[Fact]
	public void Empty_And_Whitespace_Lines_Do_Not_Match() {
		HashSet<string> tags = Tags("wolf");
		Assert.False(TagMatcher.MatchesBlacklistLine(tags, E621Rating.Safe, "   "));
		Assert.False(TagMatcher.MatchesBlacklistLines(tags, E621Rating.Safe, ["", "  "]));
	}

	[Fact]
	public void Matching_Is_Case_Insensitive() {
		Assert.True(TagMatcher.MatchesBlacklistLine(Tags("Feet"), E621Rating.Safe, "FEET"));
	}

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
}
