using Xunit;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Tests;

public class TagsSearchServiceTests {

	[Fact]
	public void GetSearchTags_rewrites_numeric_post_id() {
		TagsSearchService service = new() {
			SearchText = "12345"
		};

		Assert.Equal(["id:12345"], service.GetSearchTags());
	}

	[Fact]
	public void GetSearchTags_rewrites_post_url() {
		TagsSearchService service = new() {
			SearchText = "https://e621.net/posts/98765?q=foo"
		};

		Assert.Equal(["id:98765"], service.GetSearchTags());
	}

	[Theory]
	[InlineData("www.e621.net/posts/98765", "id:98765")]
	[InlineData("  e926.net/posts/42  ", "id:42")]
	public void GetSearchTags_rewrites_url_without_scheme(string text, string expected) {
		TagsSearchService service = new() {
			SearchText = text
		};

		Assert.Equal([expected], service.GetSearchTags());
	}

	[Theory]
	[InlineData("wolf 2020")]
	[InlineData("2020 wolf")]
	[InlineData("wolf https://e621.net/posts/98765")]
	public void GetSearchTags_keeps_multi_token_search_as_tags(string text) {
		TagsSearchService service = new() {
			SearchText = text
		};

		Assert.DoesNotContain(service.GetSearchTags(), t => t.StartsWith("id:"));
	}

	[Theory]
	[InlineData("https://example.com/posts/98765")]
	[InlineData("https://e621.net/pools/123")]
	[InlineData("7")]
	public void GetPostSearchResult_ignores_non_post_input(string text) {
		TagsSearchService service = new();

		Assert.Equal(PostSearch.None, service.GetPostSearchResult(text, out _));
	}

	[Fact]
	public void PrefillTags_joins_tags_and_puts_caret_at_end() {
		TagsSearchService service = new();
		service.PrefillTags(["ruaidri", "female", "solo"]);

		Assert.Equal("ruaidri female solo", service.SearchText);
		Assert.Equal("ruaidri female solo".Length, service.SearchTextSelectionStart);
	}

	[Fact]
	public void PrefillTags_empty_clears_text_and_caret() {
		TagsSearchService service = new() {
			SearchText = "old tags"
		};
		service.PrefillTags([]);

		Assert.Equal(string.Empty, service.SearchText);
		Assert.Equal(0, service.SearchTextSelectionStart);
	}

	[Fact]
	public void ReplaceCurrentWord_replaces_last_partial_tag() {
		TagsSearchService service = new() {
			SearchText = "ruaidri cumshot type:we"
		};
		service.SearchTextSelectionStart = service.SearchText.Length;

		service.ReplaceCurrentWord("type:webm");

		Assert.Equal("ruaidri cumshot type:webm", service.SearchText);
		Assert.Equal("ruaidri cumshot type:webm".Length, service.SearchTextSelectionStart);
	}

	[Fact]
	public void ReplaceCurrentWord_replaces_word_at_caret_not_last_word() {
		TagsSearchService service = new() {
			SearchText = "ruaidri cumshot type:webm",
			SearchTextSelectionStart = "ruaidri".Length
		};

		service.ReplaceCurrentWord("male");

		Assert.Equal("male cumshot type:webm", service.SearchText);
		Assert.Equal("male".Length, service.SearchTextSelectionStart);
	}

	[Fact]
	public void First_search_text_change_after_construction_is_not_swallowed() {
		TagsSearchService service = new() {
			SearchText = "12345"
		};

		Assert.Equal("Press Enter to open post 12345", service.AlternativeHintText);
	}

	[Fact]
	public void Meta_replacement_does_not_corrupt_similar_non_meta_tokens() {
		TagsSearchService service = new() {
			SearchText = "border:black -order:score wolf"
		};

		service.SortBy = SortBy.Score;

		Assert.Equal("border:black -order:score wolf order:score", service.SearchText);
	}

	[Fact]
	public void GetCurrentWord_handles_multiple_spaces() {
		TagsSearchService service = new() {
			SearchText = "wolf   fox   cat",
			SearchTextSelectionStart = "wolf   f".Length
		};

		Assert.Equal("fox", service.GetCurrentWord());
	}

	[Theory]
	[InlineData("score:>10", MetaCompare.Greater, 10, 0)]
	[InlineData("score:>=10", MetaCompare.GreaterOrEqual, 10, 0)]
	[InlineData("score:<5", MetaCompare.Less, 5, 0)]
	[InlineData("score:<=5", MetaCompare.LessOrEqual, 5, 0)]
	[InlineData("score:10..50", MetaCompare.Range, 10, 50)]
	[InlineData("score:42", MetaCompare.Equal, 42, 0)]
	public void CountTag_TryParse_preserves_strict_and_inclusive_operators(string token, MetaCompare expectedCompare, int expectedFrom, int expectedTo) {
		Assert.True(CountTag.TryParse(token, "score:", out MetaCompare compare, out int from, out int to));
		Assert.Equal(expectedCompare, compare);
		Assert.Equal(expectedFrom, from);
		Assert.Equal(expectedTo, to);
		Assert.Equal(token, CountTag.Format("score:", compare, from, to));
	}
}
