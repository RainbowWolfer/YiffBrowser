using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class TagsManagementPanel : UserControl {
	public TagsManagementPanel() {
		InitializeComponent();
	}

	private void ListsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) {
		if (DataContext is TagsManagementPanelViewModel vm) {
			vm.SelectedNode = e.NewValue as TagTreeNode;
		}
	}

	private void ListsTree_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && vm.SearchBookmarkCommand.CanExecute(null)) {
			vm.SearchBookmarkCommand.Execute(null);
		}
	}
}

[DockPanelID(nameof(TagsManagementPanelItem), remainInstance: true)]
internal class TagsManagementPanelItem : DockPanelItemBase<TagsManagementPanel> {
	public TagsManagementPanelItem() {
		Name = "Tags Management";
		Icon = "\uE912";
	}
}

internal class TagTreeEditorTemplateSelector : DataTemplateSelector {
	public DataTemplate? EmptyTemplate { get; set; }
	public DataTemplate? BlockGroupTemplate { get; set; }
	public DataTemplate? HighlightGroupTemplate { get; set; }
	public DataTemplate? HighlightRuleTemplate { get; set; }
	public DataTemplate? BookmarkFolderTemplate { get; set; }
	public DataTemplate? BookmarkItemTemplate { get; set; }

	public override DataTemplate? SelectTemplate(object item, DependencyObject container) {
		return item is TagTreeNode node
			? node.Kind switch {
				TagTreeKind.BlockGroup => BlockGroupTemplate,
				TagTreeKind.HighlightGroup => HighlightGroupTemplate,
				TagTreeKind.HighlightRule => HighlightRuleTemplate,
				TagTreeKind.BookmarkFolder => BookmarkFolderTemplate,
				TagTreeKind.BookmarkItem => BookmarkItemTemplate,
				_ => EmptyTemplate,
			}
			: EmptyTemplate;
	}
}

internal class TagsManagementPanelViewModel : DockPanelViewModelBase<TagsManagementPanelItem> {
	private TagListsService? service;
	private string? selectedId;

	public ObservableCollection<TagTreeNode> Roots { get; } = [];

	public TagTreeNode? SelectedNode {
		get => GetProperty(() => SelectedNode);
		set {
			SetProperty(() => SelectedNode, value);
			selectedId = value?.Id;
			addGroupCommand?.RaiseCanExecuteChanged();
			addItemCommand?.RaiseCanExecuteChanged();
			deleteNodeCommand?.RaiseCanExecuteChanged();
			searchBookmarkCommand?.RaiseCanExecuteChanged();
			pullAccountCommand?.RaiseCanExecuteChanged();
			pushAccountCommand?.RaiseCanExecuteChanged();
			RaisePropertyChanged(() => AccountSyncError);
		}
	}

	public string? AccountSyncError => service?.AccountSyncError;

	protected override void OnInitialized() {
		base.OnInitialized();
		if (ViewParameter == null) {
			return;
		}

		if (service != null) {
			service.Changed -= OnServiceChanged;
		}

		service = TagListsService.Get(ViewParameter.ModuleType);
		service.Changed += OnServiceChanged;
		RebuildTree();
	}

	public override void Dispose() {
		if (service != null) {
			service.Changed -= OnServiceChanged;
		}

		base.Dispose();
	}

	private void OnServiceChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => AccountSyncError);
		SelectedNode?.RaiseNode();
	}

	private void RebuildTree() {
		if (service == null) {
			return;
		}

		Roots.Clear();
		foreach (TagTreeNode root in TagTreeNode.BuildTree(service)) {
			Roots.Add(root);
		}

		if (selectedId.IsNotBlank()) {
			SelectedNode = FindNode(Roots, selectedId);
		}
	}

	private static TagTreeNode? FindNode(IEnumerable<TagTreeNode> nodes, string? id) {
		if (id.IsBlank()) {
			return null;
		}

		foreach (TagTreeNode node in nodes) {
			if (node.Id == id) {
				return node;
			}

			TagTreeNode? child = FindNode(node.Children, id);
			if (child != null) {
				return child;
			}
		}

		return null;
	}

	private DelegateCommand? addGroupCommand;
	public IDelegateCommand AddGroupCommand => addGroupCommand ??= new(AddGroup, CanAddGroup);
	private void AddGroup() {
		if (service == null) {
			return;
		}

		TagTreeNode? node = SelectedNode;
		if (node == null || node.Kind is TagTreeKind.BlockSection or TagTreeKind.BlockGroup) {
			TagBlockGroupState group = service.AddBlockGroup("Collection");
			RebuildTree();
			SelectedNode = FindNode(Roots, group.Id);
			return;
		}

		if (node.Kind is TagTreeKind.HighlightSection or TagTreeKind.HighlightGroup or TagTreeKind.HighlightRule) {
			HighlightGroupState group = service.AddHighlightGroup("Collection");
			RebuildTree();
			SelectedNode = FindNode(Roots, group.Id);
			return;
		}

		TagBookmarkNodeState folder = service.AddBookmarkFolder(GetBookmarkParent(node), "New Folder");
		RebuildTree();
		SelectedNode = FindNode(Roots, folder.Id);
	}
	private bool CanAddGroup() => service != null;

	private DelegateCommand? addItemCommand;
	public IDelegateCommand AddItemCommand => addItemCommand ??= new(AddItem, CanAddItem);
	private void AddItem() {
		if (service == null || SelectedNode == null) {
			return;
		}

		if (SelectedNode.Kind is TagTreeKind.HighlightSection or TagTreeKind.HighlightGroup or TagTreeKind.HighlightRule) {
			HighlightGroupState group = SelectedNode.HighlightGroup
				?? SelectedNode.Parent?.HighlightGroup
				?? service.GetDefaultHighlightGroup();
			HighlightRuleState rule = service.AddHighlightRule(group);
			RebuildTree();
			SelectedNode = FindNode(Roots, rule.Id);
			return;
		}

		if (SelectedNode.Kind is TagTreeKind.BookmarkSection or TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem) {
			TagBookmarkNodeState bookmark = service.AddBookmark(GetBookmarkParent(SelectedNode), []);
			RebuildTree();
			SelectedNode = FindNode(Roots, bookmark.Id);
		}
	}
	private bool CanAddItem() => SelectedNode?.Kind is TagTreeKind.HighlightSection or TagTreeKind.HighlightGroup
		or TagTreeKind.HighlightRule or TagTreeKind.BookmarkSection or TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem;

	private DelegateCommand? deleteNodeCommand;
	public IDelegateCommand DeleteNodeCommand => deleteNodeCommand ??= new(DeleteNode, CanDeleteNode);
	private void DeleteNode() {
		if (service == null || SelectedNode == null || !SelectedNode.CanDelete) {
			return;
		}

		switch (SelectedNode.Kind) {
			case TagTreeKind.BlockGroup when SelectedNode.BlockGroup != null:
				service.DeleteBlockGroup(SelectedNode.BlockGroup);
				break;
			case TagTreeKind.HighlightGroup when SelectedNode.HighlightGroup != null:
				service.DeleteHighlightGroup(SelectedNode.HighlightGroup);
				break;
			case TagTreeKind.HighlightRule when SelectedNode.HighlightRule != null && SelectedNode.Parent?.HighlightGroup != null:
				service.DeleteHighlightRule(SelectedNode.Parent.HighlightGroup, SelectedNode.HighlightRule);
				break;
			case TagTreeKind.BookmarkFolder or TagTreeKind.BookmarkItem when SelectedNode.Bookmark != null:
				service.DeleteBookmark(SelectedNode.Bookmark);
				break;
			default:
				return;
		}

		selectedId = SelectedNode.Parent?.Id;
		RebuildTree();
	}
	private bool CanDeleteNode() => SelectedNode?.CanDelete == true;

	private DelegateCommand? searchBookmarkCommand;
	public IDelegateCommand SearchBookmarkCommand => searchBookmarkCommand ??= new(SearchBookmark, CanSearchBookmark);
	private void SearchBookmark() {
		if (SelectedNode?.Bookmark?.Tags is not { Length: > 0 } tags) {
			return;
		}

		MainViewModel.SearchSubmit(tags);
	}
	private bool CanSearchBookmark() => SelectedNode?.IsBookmark == true && SelectedNode.Bookmark?.Tags is { Length: > 0 };

	private AsyncCommand? pullAccountCommand;
	public IDelegateCommand PullAccountCommand => pullAccountCommand ??= new(PullAccount, () => service?.IsLoggedIn == true);
	private async Task PullAccount() {
		if (service != null) {
			await service.PullAccountAsync();
			RebuildTree();
		}
	}

	private AsyncCommand? pushAccountCommand;
	public IDelegateCommand PushAccountCommand => pushAccountCommand ??= new(PushAccount, () => service?.IsLoggedIn == true);
	private async Task PushAccount() {
		if (service != null) {
			await service.UploadAccountAsync();
		}
	}

	private DelegateCommand<string>? setHighlightColorCommand;
	public IDelegateCommand SetHighlightColorCommand => setHighlightColorCommand ??= new(SetHighlightColor);
	private void SetHighlightColor(string color) {
		if (SelectedNode?.Kind == TagTreeKind.HighlightRule && color.IsNotBlank()) {
			SelectedNode.Color = color;
		}
	}

	private DelegateCommand<string>? setHighlightGlyphCommand;
	public IDelegateCommand SetHighlightGlyphCommand => setHighlightGlyphCommand ??= new(glyph => {
		if (SelectedNode?.Kind == TagTreeKind.HighlightRule && glyph.IsNotBlank()) {
			SelectedNode.Glyph = glyph;
		}
	});

	private static TagBookmarkNodeState? GetBookmarkParent(TagTreeNode node) {
		if (node.Kind == TagTreeKind.BookmarkFolder) {
			return node.Bookmark;
		}

		if (node.Kind == TagTreeKind.BookmarkItem) {
			return node.Parent?.Kind == TagTreeKind.BookmarkFolder ? node.Parent.Bookmark : null;
		}

		return null;
	}
}
