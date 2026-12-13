using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.ViewModels;

public enum TagTreeKind {
	BlockSection,
	HighlightSection,
	BookmarkSection,
	BlockGroup,
	HighlightGroup,
	HighlightRule,
	BookmarkFolder,
	BookmarkItem,
}

internal class TagTreeNode : BindableBase {
	public TagTreeNode(TagTreeKind kind, TagListsService service, object? payload = null, TagTreeNode? parent = null) {
		Kind = kind;
		Service = service;
		Payload = payload;
		Parent = parent;
	}

	public TagTreeKind Kind { get; }
	public TagListsService Service { get; }
	public object? Payload { get; }
	public TagTreeNode? Parent { get; set; }
	public ObservableCollection<TagTreeNode> Children { get; } = [];

	public string Id => Kind switch {
		TagTreeKind.BlockSection => "section-block",
		TagTreeKind.HighlightSection => "section-highlight",
		TagTreeKind.BookmarkSection => "section-bookmark",
		TagTreeKind.BlockGroup => BlockGroup?.Id ?? string.Empty,
		TagTreeKind.HighlightGroup => HighlightGroup?.Id ?? string.Empty,
		TagTreeKind.HighlightRule => HighlightRule?.Id ?? string.Empty,
		TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem => Bookmark?.Id ?? string.Empty,
		_ => string.Empty,
	};

	public TagBlockGroupState? BlockGroup => Payload as TagBlockGroupState;
	public HighlightGroupState? HighlightGroup => Payload as HighlightGroupState;
	public HighlightRuleState? HighlightRule => Payload as HighlightRuleState;
	public TagBookmarkNodeState? Bookmark => Payload as TagBookmarkNodeState;

	public bool CanToggleEnabled => Kind is TagTreeKind.BlockGroup or TagTreeKind.HighlightGroup;
	public bool IsSection => Kind is TagTreeKind.BlockSection or TagTreeKind.HighlightSection or TagTreeKind.BookmarkSection;
	public bool IsAccount => BlockGroup?.IsAccount == true;
	public bool IsFollow => HighlightGroup?.IsFollow == true || Parent?.HighlightGroup?.IsFollow == true;
	public bool CanDelete => (Kind is TagTreeKind.BlockGroup && !IsAccount)
		|| (Kind is TagTreeKind.HighlightGroup && !IsFollow)
		|| Kind is TagTreeKind.HighlightRule or TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem;
	public bool IsBookmark => Kind == TagTreeKind.BookmarkItem;
	public bool IsFolder => Kind is TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkSection;

	public string Name {
		get => Kind switch {
			TagTreeKind.BlockSection => "Block",
			TagTreeKind.HighlightSection => "Highlight",
			TagTreeKind.BookmarkSection => "Saved searches",
			TagTreeKind.BlockGroup => BlockGroup?.Name ?? string.Empty,
			TagTreeKind.HighlightGroup => HighlightGroup?.Name ?? string.Empty,
			TagTreeKind.HighlightRule => HighlightRule?.Name.Length > 0
				? HighlightRule.Name
				: string.Join(" ", HighlightRule?.Tags ?? []),
			TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem => Bookmark?.Name ?? string.Empty,
			_ => string.Empty,
		};
		set {
			switch (Kind) {
				case TagTreeKind.BlockGroup when BlockGroup != null:
					BlockGroup.Name = value;
					break;
				case TagTreeKind.HighlightGroup when HighlightGroup is { IsFollow: false }:
					HighlightGroup.Name = value;
					break;
				case TagTreeKind.HighlightRule when HighlightRule != null:
					HighlightRule.Name = value;
					break;
				case TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem when Bookmark != null:
					Bookmark.Name = value;
					break;
				default:
					return;
			}

			RaiseNode();
			Service.NotifyChanged();
		}
	}

	public bool IsEnabled {
		get => Kind switch {
			TagTreeKind.BlockGroup => BlockGroup?.IsEnabled ?? false,
			TagTreeKind.HighlightGroup => HighlightGroup?.IsEnabled ?? false,
			_ => false,
		};
		set {
			switch (Kind) {
				case TagTreeKind.BlockGroup when BlockGroup != null:
					BlockGroup.IsEnabled = value;
					break;
				case TagTreeKind.HighlightGroup when HighlightGroup != null:
					HighlightGroup.IsEnabled = value;
					break;
				default:
					return;
			}

			RaisePropertyChanged(() => IsEnabled);
			Service.NotifyChanged();
		}
	}

	public IconNameEnum Icon => Kind switch {
		TagTreeKind.BlockSection or TagTreeKind.BlockGroup => IconNameEnum.Block,
		TagTreeKind.HighlightSection or TagTreeKind.HighlightGroup => IconNameEnum.Highlight,
		TagTreeKind.HighlightRule => FluentGlyphMap.FromGlyph(string.IsNullOrWhiteSpace(HighlightRule?.Glyph) ? TagListDefaults.DefaultGlyph : HighlightRule!.Glyph),
		TagTreeKind.BookmarkSection or TagTreeKind.BookmarkFolder => IconNameEnum.Folder,
		TagTreeKind.BookmarkItem => IconNameEnum.Search,
		_ => IconNameEnum.Tag,
	};

	public Brush IconBrush {
		get {
			if (Kind == TagTreeKind.HighlightRule && HighlightRule != null) {
				try {
					return (Brush)new BrushConverter().ConvertFromString(HighlightRule.Color)!;
				} catch {
					return Brushes.Orange;
				}
			}

			return System.Windows.SystemColors.ControlTextBrush;
		}
	}

	public string TagsText {
		get => Kind switch {
			TagTreeKind.HighlightRule => string.Join(" ", HighlightRule?.Tags ?? []),
			TagTreeKind.BookmarkItem => string.Join(" ", Bookmark?.Tags ?? []),
			_ => string.Empty,
		};
		set {
			string[] tags = TagMatcher.SplitTokens(value ?? string.Empty)
				.Select(t => t.ToLowerInvariant())
				.ToArray();
			switch (Kind) {
				case TagTreeKind.HighlightRule when HighlightRule != null:
					HighlightRule.Tags = [.. tags];
					break;
				case TagTreeKind.BookmarkItem when Bookmark != null:
					string previousTags = string.Join(" ", Bookmark.Tags ?? []);
					Bookmark.Tags = tags;
					if (string.IsNullOrWhiteSpace(Bookmark.Name)
						|| Bookmark.Name == previousTags
						|| Bookmark.Name == "Saved search") {
						Bookmark.Name = tags.Length > 0 ? string.Join(" ", tags) : "Saved search";
					}

					break;
				default:
					return;
			}

			RaiseNode();
			Service.NotifyChanged(uploadFollow: IsFollow);
		}
	}

	public string Notes {
		get => Bookmark?.Notes ?? string.Empty;
		set {
			if (Bookmark == null) {
				return;
			}

			Bookmark.Notes = value ?? string.Empty;
			RaisePropertyChanged(() => Notes);
			Service.NotifyChanged();
		}
	}

	public string Color {
		get => HighlightRule?.Color ?? TagListDefaults.DefaultColor;
		set {
			if (HighlightRule == null) {
				return;
			}

			HighlightRule.Color = value;
			RaiseNode();
			Service.NotifyChanged();
		}
	}

	public string Glyph {
		get => HighlightRule?.Glyph ?? TagListDefaults.DefaultGlyph;
		set {
			if (HighlightRule == null) {
				return;
			}

			HighlightRule.Glyph = value;
			RaiseNode();
			Service.NotifyChanged();
		}
	}

	public string RulesText {
		get => string.Join(Environment.NewLine, BlockGroup?.Rules ?? []);
		set {
			if (BlockGroup == null) {
				return;
			}

			BlockGroup.Rules = [.. TagMatcher.SplitLines(value)];
			RaisePropertyChanged(() => RulesText);
			Service.NotifyChanged(uploadAccount: IsAccount, uploadFollow: IsFollow);
		}
	}

	public void RaiseNode() {
		RaisePropertyChanged(() => Name);
		RaisePropertyChanged(() => Icon);
		RaisePropertyChanged(() => IconBrush);
		RaisePropertyChanged(() => TagsText);
		RaisePropertyChanged(() => Notes);
		RaisePropertyChanged(() => Color);
		RaisePropertyChanged(() => Glyph);
		RaisePropertyChanged(() => RulesText);
		RaisePropertyChanged(() => IsEnabled);
	}

	public static List<TagTreeNode> BuildTree(TagListsService service) {
		ModuleTagListsState state = service.EnsureLoaded();
		TagTreeNode blockSection = new(TagTreeKind.BlockSection, service);
		foreach (TagBlockGroupState group in state.BlockGroups) {
			blockSection.Children.Add(new TagTreeNode(TagTreeKind.BlockGroup, service, group, blockSection));
		}

		TagTreeNode highlightSection = new(TagTreeKind.HighlightSection, service);
		foreach (HighlightGroupState group in state.HighlightGroups) {
			TagTreeNode groupNode = new(TagTreeKind.HighlightGroup, service, group, highlightSection);
			foreach (HighlightRuleState rule in group.Rules) {
				groupNode.Children.Add(new TagTreeNode(TagTreeKind.HighlightRule, service, rule, groupNode));
			}

			highlightSection.Children.Add(groupNode);
		}

		TagTreeNode bookmarkSection = new(TagTreeKind.BookmarkSection, service);
		foreach (TagBookmarkNodeState root in state.BookmarkRoots) {
			bookmarkSection.Children.Add(MapBookmark(service, root, bookmarkSection));
		}

		return [blockSection, highlightSection, bookmarkSection];
	}

	private static TagTreeNode MapBookmark(TagListsService service, TagBookmarkNodeState state, TagTreeNode parent) {
		bool folder = state.Tags == null;
		TagTreeNode node = new(folder ? TagTreeKind.BookmarkFolder : TagTreeKind.BookmarkItem, service, state, parent);
		if (folder) {
			foreach (TagBookmarkNodeState child in state.Children ?? []) {
				node.Children.Add(MapBookmark(service, child, node));
			}
		}

		return node;
	}
}
