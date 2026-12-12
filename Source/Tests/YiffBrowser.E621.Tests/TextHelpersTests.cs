using Xunit;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Tests;

public class TextHelpersTests {

	[Fact]
	public void NoteText_strips_markup_and_keeps_line_breaks() {
		string text = NoteText.ToPlainText("<p>Hello<br/><b>world</b></p>Tom &amp; Jerry &lt;3");

		Assert.Equal("Hello\nworld\nTom & Jerry <3", text);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void NoteText_blank_is_empty(string? body) {
		Assert.Equal(string.Empty, NoteText.ToPlainText(body));
	}

	[Fact]
	public void JoinTags_drops_blanks_and_escapes_as_one_query() {
		string joined = E621API.JoinTags([" wolf ", "", "c++", "rating:s"]);

		Assert.Equal("wolf c++ rating:s", joined);
		Assert.Equal("wolf%20c%2B%2B%20rating%3As", Uri.EscapeDataString(joined));
	}

	[Fact]
	public void SplitFavoriteTags_normalizes_and_dedupes() {
		string[] tags = TagListsService.SplitFavoriteTags("Wolf  fox\nwolf,\tdragon\r\n");

		Assert.Equal(["wolf", "fox", "dragon"], tags);
	}
}
