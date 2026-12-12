using Xunit;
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
}
