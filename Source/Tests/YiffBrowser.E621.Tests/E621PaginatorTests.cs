using Xunit;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class E621PaginatorTests {

	[Theory]
	[InlineData(0, 75, 0)]
	[InlineData(1, 75, 1)]
	[InlineData(75, 75, 1)]
	[InlineData(76, 75, 2)]
	[InlineData(240001, 75, E621API.MaxNumberedPages)]
	[InlineData(100, 0, 0)]
	[InlineData(-1, 75, 0)]
	public void ToMaxPage_caps_numbered_pagination(int count, int pageLimit, int expected) {
		Assert.Equal(expected, E621API.ToMaxPage(count, pageLimit));
	}
}
