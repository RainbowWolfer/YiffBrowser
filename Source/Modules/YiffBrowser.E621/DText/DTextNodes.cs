using System.Windows;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.DText;

public sealed record DTextDocument(string RawText, IReadOnlyList<DTextBlock> Blocks) {
	public bool IsEmpty => Blocks.Count == 0;
}

public enum DTextLinkKind {
	ExternalUrl,
	Post,
	Pool,
	Set,
	TagSearch,
	Wiki,
	SiteRelativeWeb,
}

public sealed record DTextLinkTarget(
	DTextLinkKind Kind,
	string DisplayUrl,
	int TargetId = 0,
	IReadOnlyList<string>? Tags = null,
	string? RelativePath = null
) {
	public bool SupportsInAppTab =>
		Kind is DTextLinkKind.Post or DTextLinkKind.Pool or DTextLinkKind.Set or DTextLinkKind.TagSearch or DTextLinkKind.Wiki;

	public string ResolveWebUrl(ModuleType moduleType) {
		string host = E621API.GetHost(moduleType);
		return Kind switch {
			DTextLinkKind.Post when TargetId > 0 => $"https://{host}/posts/{TargetId}",
			DTextLinkKind.Pool when TargetId > 0 => $"https://{host}/pools/{TargetId}",
			DTextLinkKind.Set when TargetId > 0 => $"https://{host}/post_sets/{TargetId}",
			DTextLinkKind.Wiki when Tags is { Count: > 0 } => $"https://{host}/wiki_pages/{Uri.EscapeDataString(Tags[0])}",
			DTextLinkKind.TagSearch when Tags is { Count: > 0 } => $"https://{host}/posts?tags={Uri.EscapeDataString(string.Join(' ', Tags))}",
			DTextLinkKind.SiteRelativeWeb when !string.IsNullOrWhiteSpace(RelativePath) => RelativePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || RelativePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
				? RelativePath
				: $"https://{host}{(RelativePath.StartsWith('/') ? RelativePath : "/" + RelativePath)}",
			_ => DisplayUrl.StartsWith('/') ? $"https://{host}{DisplayUrl}" : DisplayUrl,
		};
	}

	public string GetToolTip(ModuleType moduleType) => Kind switch {
		DTextLinkKind.Post when TargetId > 0 => LocalizationService.Instance.Format(LocKeys.E621_DText_LinkPostToolTip, TargetId),
		DTextLinkKind.Pool when TargetId > 0 => LocalizationService.Instance.Format(LocKeys.E621_DText_LinkPoolToolTip, TargetId),
		DTextLinkKind.Set when TargetId > 0 => LocalizationService.Instance.Format(LocKeys.E621_DText_LinkSetToolTip, TargetId),
		DTextLinkKind.Wiki when Tags is { Count: > 0 } => LocalizationService.Instance.Format(LocKeys.E621_DText_LinkWikiToolTip, string.Join(' ', Tags)),
		DTextLinkKind.TagSearch when Tags is { Count: > 0 } => LocalizationService.Instance.Format(LocKeys.E621_DText_LinkTagSearchToolTip, string.Join(' ', Tags)),
		_ => ResolveWebUrl(moduleType),
	};
}

public enum DTextColorKind {
	HexOrNamed,
	TagCategory,
}

public sealed record DTextColorSpec(
	DTextColorKind Kind,
	string RawValue,
	E621TagCategory Category = E621TagCategory.General
);

public enum DTextStyleKind {
	Bold,
	Italic,
	Underline,
	Strikethrough,
	Superscript,
	Subscript,
	TranslationNote,
}

public abstract record DTextBlock;

public sealed record DTextParagraphBlock(IReadOnlyList<DTextInline> Inlines) : DTextBlock;

public sealed record DTextHeaderBlock(int Level, IReadOnlyList<DTextInline> Inlines) : DTextBlock;

public sealed record DTextQuoteBlock(string? Author, IReadOnlyList<DTextBlock> Children) : DTextBlock;

public sealed record DTextSectionBlock(string Title, bool IsExpandedByDefault, IReadOnlyList<DTextBlock> Children) : DTextBlock;

public sealed record DTextCodeBlock(string Code) : DTextBlock;

public sealed record DTextListItem(int Depth, IReadOnlyList<DTextInline> Inlines);

public sealed record DTextListBlock(IReadOnlyList<DTextListItem> Items) : DTextBlock;

public sealed record DTextTableCell(bool IsHeader, int ColSpan, TextAlignment Alignment, IReadOnlyList<DTextInline> Inlines);

public sealed record DTextTableRow(bool IsHeader, IReadOnlyList<DTextTableCell> Cells);

public sealed record DTextTableBlock(IReadOnlyList<DTextTableRow> Rows) : DTextBlock;

public sealed record DTextHorizontalRuleBlock : DTextBlock;

public abstract record DTextInline;

public sealed record DTextTextInline(string Text) : DTextInline;

public sealed record DTextLineBreakInline : DTextInline;

public sealed record DTextSpanInline(DTextStyleKind Style, IReadOnlyList<DTextInline> Children) : DTextInline;

public sealed record DTextColorInline(DTextColorSpec Color, IReadOnlyList<DTextInline> Children) : DTextInline;

public sealed record DTextSpoilerInline(string? CustomTitle, IReadOnlyList<DTextInline> Children) : DTextInline;

public sealed record DTextCodeInline(string Code) : DTextInline;

public sealed record DTextLinkInline(DTextLinkTarget Target, IReadOnlyList<DTextInline> Children) : DTextInline;

public sealed record DTextThumbInline(int PostId) : DTextInline;
