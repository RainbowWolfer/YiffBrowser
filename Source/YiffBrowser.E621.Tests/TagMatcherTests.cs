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
}
