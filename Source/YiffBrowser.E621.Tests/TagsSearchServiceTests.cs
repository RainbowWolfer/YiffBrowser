using Xunit;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class TagsSearchServiceTests {

	[Fact]
	public void PrefillTags_joins_tags_and_puts_caret_at_end() {
		TagsSearchService service = new();
		service.PrefillTags(["ruaidri", "female", "solo"]);

		Assert.Equal("ruaidri female solo", service.SearchText);
		Assert.Equal("ruaidri female solo".Length, service.SearchTextSelectionStart);
	}

	[Fact]
	public void PrefillTags_empty_clears_text_and_caret() {
		TagsSearchService service = new();
		service.SearchText = "old tags";
		service.PrefillTags([]);

		Assert.Equal(string.Empty, service.SearchText);
		Assert.Equal(0, service.SearchTextSelectionStart);
	}
}
