using System.Windows;
using Xunit;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public class DTextParserTests {
	[Fact]
	public void Parse_EmptyOrNull_ReturnsEmptyDocument() {
		Assert.True(DTextParser.Parse(null).IsEmpty);
		Assert.True(DTextParser.Parse(string.Empty).IsEmpty);
	}

	[Fact]
	public void Parse_InlineStylesAndColors_ProducesExpectedAst() {
		DTextDocument doc = DTextParser.Parse(
			"[b]bold[/b] [i]italic[/i] [u]under[/u] [s]strike[/s] [sup]2[/sup] [sub]x[/sub] [tn]note[/tn] [color=#ff5500]hex[/color] [color=artist]art[/color]");

		DTextParagraphBlock paragraph = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));

		DTextSpanInline[] spans = paragraph.Inlines.OfType<DTextSpanInline>().ToArray();
		Assert.Equal(
			[
				DTextStyleKind.Bold,
				DTextStyleKind.Italic,
				DTextStyleKind.Underline,
				DTextStyleKind.Strikethrough,
				DTextStyleKind.Superscript,
				DTextStyleKind.Subscript,
				DTextStyleKind.TranslationNote,
			],
			spans.Select(s => s.Style).ToArray());

		DTextColorInline[] colors = paragraph.Inlines.OfType<DTextColorInline>().ToArray();
		Assert.Equal(2, colors.Length);
		Assert.Equal(DTextColorKind.HexOrNamed, colors[0].Color.Kind);
		Assert.Equal("#ff5500", colors[0].Color.RawValue);
		Assert.Equal(DTextColorKind.TagCategory, colors[1].Color.Kind);
		Assert.Equal(E621TagCategory.Artists, colors[1].Color.Category);
	}

	[Fact]
	public void Parse_SpoilersAndInlineCode_WorkAsExpected() {
		DTextDocument doc = DTextParser.Parse(
			"[spoiler=Secret]hidden[/spoiler] [sp]short[/sp] `inline` [code]bb[/code]");

		DTextParagraphBlock paragraph = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));
		DTextSpoilerInline[] spoilers = paragraph.Inlines.OfType<DTextSpoilerInline>().ToArray();
		Assert.Equal(2, spoilers.Length);
		Assert.Equal("Secret", spoilers[0].CustomTitle);
		Assert.Null(spoilers[1].CustomTitle);

		DTextCodeInline[] codes = paragraph.Inlines.OfType<DTextCodeInline>().ToArray();
		Assert.Equal(["inline", "bb"], codes.Select(c => c.Code).ToArray());
	}

	[Fact]
	public void Parse_NestedAndUnclosedTags_AutoClosesGracefully() {
		DTextDocument doc = DTextParser.Parse("[b][i]hello[/b] world");
		DTextParagraphBlock paragraph = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));
		DTextSpanInline bold = Assert.IsType<DTextSpanInline>(paragraph.Inlines[0]);
		Assert.Equal(DTextStyleKind.Bold, bold.Style);
		DTextSpanInline italic = Assert.IsType<DTextSpanInline>(Assert.Single(bold.Children));
		Assert.Equal(DTextStyleKind.Italic, italic.Style);
		Assert.Equal("hello", Assert.IsType<DTextTextInline>(Assert.Single(italic.Children)).Text);
	}

	[Fact]
	public void Parse_NoDText_PreventsInnerParsing() {
		DTextDocument doc = DTextParser.Parse("[nodtext][b]not bold[/b] post #123 [[wiki]][/nodtext]");
		DTextParagraphBlock paragraph = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));
		DTextTextInline text = Assert.IsType<DTextTextInline>(Assert.Single(paragraph.Inlines));
		Assert.Equal("[b]not bold[/b] post #123 [[wiki]]", text.Text);
	}

	[Fact]
	public void Parse_Sections_RespectExpandedAndCollapsedAndNesting() {
		string input = """
			[section=Image Metadata]
			[i]Note[/i]
			- [b][u]Prompts[/u][/b]: night sky
			[section,expanded=Nested]
			Inner paragraph
			[/section]
			[/section]
			""";
		DTextDocument doc = DTextParser.Parse(input);
		DTextSectionBlock outer = Assert.IsType<DTextSectionBlock>(Assert.Single(doc.Blocks));
		Assert.Equal("Image Metadata", outer.Title);
		Assert.False(outer.IsExpandedByDefault);

		Assert.IsType<DTextParagraphBlock>(outer.Children[0]);
		DTextListBlock list = Assert.IsType<DTextListBlock>(outer.Children[1]);
		Assert.Single(list.Items);
		DTextSpanInline bold = Assert.IsType<DTextSpanInline>(list.Items[0].Inlines[0]);
		Assert.Equal(DTextStyleKind.Bold, bold.Style);
		DTextSpanInline underline = Assert.IsType<DTextSpanInline>(Assert.Single(bold.Children));
		Assert.Equal(DTextStyleKind.Underline, underline.Style);

		DTextSectionBlock nested = Assert.IsType<DTextSectionBlock>(outer.Children[2]);
		Assert.Equal("Nested", nested.Title);
		Assert.True(nested.IsExpandedByDefault);
		Assert.Single(nested.Children);
	}

	[Fact]
	public void Parse_QuoteCodeHeadersAndHr_ProducesExpectedBlocks() {
		string input = """
			h1. Title
			h4#meta. Sub Title

			---

			[quote=Alice]
			[quote]
			Nested quote
			[/quote]
			[/quote]

			[code]
			line 1
			[b]literal[/b]
			[/code]
			""";
		DTextDocument doc = DTextParser.Parse(input);
		Assert.Equal(5, doc.Blocks.Count);

		DTextHeaderBlock h1 = Assert.IsType<DTextHeaderBlock>(doc.Blocks[0]);
		Assert.Equal(1, h1.Level);
		DTextHeaderBlock h4 = Assert.IsType<DTextHeaderBlock>(doc.Blocks[1]);
		Assert.Equal(4, h4.Level);
		Assert.IsType<DTextHorizontalRuleBlock>(doc.Blocks[2]);

		DTextQuoteBlock outerQuote = Assert.IsType<DTextQuoteBlock>(doc.Blocks[3]);
		Assert.Equal("Alice", outerQuote.Author);
		Assert.IsType<DTextQuoteBlock>(Assert.Single(outerQuote.Children));

		DTextCodeBlock code = Assert.IsType<DTextCodeBlock>(doc.Blocks[4]);
		Assert.Equal("line 1\n[b]literal[/b]", code.Code);
	}

	[Fact]
	public void Parse_Tables_SupportsBbCodeAndPipeFormats() {
		string bbTable = """
			[table]
			[tr][th align=center colspan=2]Header[/th][/tr]
			[tr][td align=left]A[/td][td align=right]B[/td][/tr]
			[/table]
			""";
		DTextTableBlock bb = Assert.IsType<DTextTableBlock>(Assert.Single(DTextParser.Parse(bbTable).Blocks));
		Assert.Equal(2, bb.Rows.Count);
		Assert.True(bb.Rows[0].IsHeader);
		Assert.Equal(2, bb.Rows[0].Cells[0].ColSpan);
		Assert.Equal(TextAlignment.Center, bb.Rows[0].Cells[0].Alignment);
		Assert.Equal(TextAlignment.Right, bb.Rows[1].Cells[1].Alignment);

		string pipeTable = """
			[table]
			| Name | Score |
			| :--- | ---: |
			| Ammy | 100 |
			[/table]
			""";
		DTextTableBlock pipe = Assert.IsType<DTextTableBlock>(Assert.Single(DTextParser.Parse(pipeTable).Blocks));
		Assert.Equal(2, pipe.Rows.Count);
		Assert.True(pipe.Rows[0].IsHeader);
		Assert.False(pipe.Rows[1].IsHeader);
		Assert.Equal(TextAlignment.Right, pipe.Rows[1].Cells[1].Alignment);
	}

	[Fact]
	public void Parse_StarAndDashNestedLists_ComputesDepth() {
		string input = """
			* Root
			** Child
			*** Grandchild
			""";
		DTextListBlock list = Assert.IsType<DTextListBlock>(Assert.Single(DTextParser.Parse(input).Blocks));
		Assert.Equal([1, 2, 3], list.Items.Select(i => i.Depth).ToArray());

		string dashInput = """
			- Root
			  - Child
			""";
		DTextListBlock dashList = Assert.IsType<DTextListBlock>(Assert.Single(DTextParser.Parse(dashInput).Blocks));
		Assert.Equal([1, 2], dashList.Items.Select(i => i.Depth).ToArray());
	}

	[Fact]
	public void Parse_LinksAndBalancedUrls_ClassifiesCorrectly() {
		DTextDocument doc = DTextParser.Parse(
			"\"Wiki\":https://e621.net/wiki_pages/amaterasu_(okami), \"Post\":[/posts/12345] [url=https://example.com]Ex[/url] <https://example.org/a> https://e621.net/wiki_pages/wolf_(species).");

		DTextParagraphBlock p = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));
		DTextLinkInline[] links = p.Inlines.OfType<DTextLinkInline>().ToArray();
		Assert.Equal(5, links.Length);

		Assert.Equal(DTextLinkKind.Wiki, links[0].Target.Kind);
		Assert.Equal(["amaterasu_(okami)"], links[0].Target.Tags);

		Assert.Equal(DTextLinkKind.Post, links[1].Target.Kind);
		Assert.Equal(12345, links[1].Target.TargetId);

		Assert.Equal(DTextLinkKind.ExternalUrl, links[2].Target.Kind);
		Assert.Equal("https://example.com", links[2].Target.DisplayUrl);

		Assert.Equal(DTextLinkKind.ExternalUrl, links[3].Target.Kind);
		Assert.Equal("https://example.org/a", links[3].Target.DisplayUrl);

		Assert.Equal(DTextLinkKind.Wiki, links[4].Target.Kind);
		Assert.Equal("https://e621.net/wiki_pages/wolf_(species)", links[4].Target.DisplayUrl);
	}

	[Fact]
	public void Parse_WikiSearchShortcodesAndMentions_RespectsBoundaries() {
		DTextDocument doc = DTextParser.Parse(
			"[[amaterasu_(okami)|]] [[canine|dog]] {{feral rating:s}} post #10 e6#11 thumb #12 pool #13 set #14 comment #15 user #16 @Cool_User test@example.com");

		DTextParagraphBlock p = Assert.IsType<DTextParagraphBlock>(Assert.Single(doc.Blocks));

		DTextThumbInline thumb = Assert.Single(p.Inlines.OfType<DTextThumbInline>());
		Assert.Equal(12, thumb.PostId);

		DTextLinkInline[] links = p.Inlines.OfType<DTextLinkInline>().ToArray();
		Assert.Equal(10, links.Length);

		// Pipe trick: [[amaterasu_(okami)|]] -> "amaterasu"
		Assert.Equal(DTextLinkKind.Wiki, links[0].Target.Kind);
		Assert.Equal("amaterasu", Assert.IsType<DTextTextInline>(Assert.Single(links[0].Children)).Text);
		Assert.Equal(["amaterasu_(okami)"], links[0].Target.Tags);

		// [[canine|dog]]
		Assert.Equal(DTextLinkKind.Wiki, links[1].Target.Kind);
		Assert.Equal("dog", Assert.IsType<DTextTextInline>(Assert.Single(links[1].Children)).Text);

		// {{feral rating:s}}
		Assert.Equal(DTextLinkKind.TagSearch, links[2].Target.Kind);
		Assert.Equal(["feral", "rating:s"], links[2].Target.Tags);

		// post #10, e6#11, pool #13, set #14, comment #15, user #16, @Cool_User
		Assert.Equal(DTextLinkKind.Post, links[3].Target.Kind);
		Assert.Equal(10, links[3].Target.TargetId);
		Assert.Equal(DTextLinkKind.Post, links[4].Target.Kind);
		Assert.Equal(11, links[4].Target.TargetId);
		Assert.Equal(DTextLinkKind.Pool, links[5].Target.Kind);
		Assert.Equal(13, links[5].Target.TargetId);
		Assert.Equal(DTextLinkKind.Set, links[6].Target.Kind);
		Assert.Equal(14, links[6].Target.TargetId);
		Assert.Equal(DTextLinkKind.SiteRelativeWeb, links[7].Target.Kind);
		Assert.Equal("/comments/15", links[7].Target.RelativePath);
		Assert.Equal(DTextLinkKind.SiteRelativeWeb, links[8].Target.Kind);
		Assert.Equal("/users/16", links[8].Target.RelativePath);
		Assert.Equal(DTextLinkKind.SiteRelativeWeb, links[9].Target.Kind);
		Assert.Equal("/users?name=Cool_User", links[9].Target.RelativePath);

		// Ensure email address was NOT turned into a @example mention.
		Assert.Contains(p.Inlines.OfType<DTextTextInline>(), t => t.Text.Contains("test@example.com"));
	}

	[Theory]
	[InlineData("https://e621.net/posts/1234", DTextLinkKind.Post, 1234)]
	[InlineData("https://e926.net/posts/5678", DTextLinkKind.Post, 5678)]
	[InlineData("https://e6ai.net/pools/42", DTextLinkKind.Pool, 42)]
	[InlineData("https://floofgens.net/post_sets/7", DTextLinkKind.Set, 7)]
	[InlineData("https://blep.art/posts/161714", DTextLinkKind.Post, 161714)]
	[InlineData("/post/show/999", DTextLinkKind.Post, 999)]
	[InlineData("https://example.com/posts/123", DTextLinkKind.ExternalUrl, 0)]
	public void ClassifyUrl_RecognizesSupportedHostsAndPaths(string url, DTextLinkKind expectedKind, int expectedId) {
		DTextLinkTarget target = DTextUrlClassifier.ClassifyUrl(url);
		Assert.Equal(expectedKind, target.Kind);
		Assert.Equal(expectedId, target.TargetId);
	}

	[Fact]
	public void ResolveWebUrl_UsesCurrentSiteHost() {
		DTextLinkTarget postTarget = new(DTextLinkKind.Post, "/posts/161714", TargetId: 161714);
		Assert.Equal("https://blep.art/posts/161714", postTarget.ResolveWebUrl(ModuleType.BlepArt));
		Assert.Equal("https://e621.net/posts/161714", postTarget.ResolveWebUrl(ModuleType.E621));
	}

	[Fact]
	public void Parse_AngleBracketQuoteLines_ProducesQuoteBlockWithoutMatchingTagsOrOperators() {
		string input = """
			> [u]Sky[/u]: stars
			> [u]River[/u]: water

			<break>
			score >= 10
			""";
		DTextDocument doc = DTextParser.Parse(input);
		Assert.Equal(2, doc.Blocks.Count);

		DTextQuoteBlock quote = Assert.IsType<DTextQuoteBlock>(doc.Blocks[0]);
		Assert.Null(quote.Author);
		DTextParagraphBlock quotePara = Assert.IsType<DTextParagraphBlock>(Assert.Single(quote.Children));
		Assert.Contains(quotePara.Inlines, i => i is DTextLineBreakInline);
		Assert.Equal(2, quotePara.Inlines.OfType<DTextSpanInline>().Count(s => s.Style == DTextStyleKind.Underline));

		DTextParagraphBlock tail = Assert.IsType<DTextParagraphBlock>(doc.Blocks[1]);
		Assert.Contains(tail.Inlines.OfType<DTextTextInline>(), t => t.Text.Contains("<break>"));
		Assert.Contains(tail.Inlines.OfType<DTextTextInline>(), t => t.Text.Contains(">= 10"));
	}
}
