using GongSolutions.Wpf.DragDrop;
using System.Collections;
using System.Windows;

namespace YiffBrowser.E621.ViewModels;

/// <summary>
/// Handles drops onto the tabs-manage bookmark TreeView:
/// - PostTabItem from the card grid → add bookmark under folder/root
/// - BookmarkNode moves within the tree
/// </summary>
internal sealed class TabBookmarkDropHandler(E621MainViewModel owner) : IDropTarget {
	public void DragOver(IDropInfo dropInfo) {
		List<PostTabItem> tabs = GetDraggedTabs(dropInfo.Data);
		if (tabs.Count > 0) {
			ApplyTabDropTarget(dropInfo);
			dropInfo.Effects = DragDropEffects.Copy;
			ApplyDropAdorner(dropInfo);
			return;
		}

		if (dropInfo.Data is not BookmarkNode moving) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		if (dropInfo.TargetItem is BookmarkNode targetNode && (ReferenceEquals(moving, targetNode) || IsDescendant(moving, targetNode))) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		dropInfo.AcceptChildItem = dropInfo.TargetItem is BookmarkNode { IsFolder: true } or null;
		dropInfo.Effects = DragDropEffects.Move;
		ApplyDropAdorner(dropInfo);
	}

	public void Drop(IDropInfo dropInfo) {
		List<PostTabItem> tabs = GetDraggedTabs(dropInfo.Data);
		if (tabs.Count > 0) {
			owner.BeginBookmarkDropChoice(tabs, dropInfo.TargetItem as BookmarkNode);
			return;
		}

		if (dropInfo.Data is BookmarkNode node) {
			owner.MoveBookmarkNode(node, dropInfo.TargetItem as BookmarkNode, dropInfo.InsertPosition);
		}
	}

	private static void ApplyDropAdorner(IDropInfo dropInfo) {
		bool intoItem = dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.TargetItemCenter);
		dropInfo.DropTargetAdorner = intoItem ? DropTargetAdorners.Highlight : DropTargetAdorners.Insert;
	}

	private static void ApplyTabDropTarget(IDropInfo dropInfo) {
		if (dropInfo.TargetItem is BookmarkNode { IsBookmark: true }) {
			dropInfo.AcceptChildItem = false;
		} else if (dropInfo.TargetItem is BookmarkNode { IsFolder: true } or null) {
			dropInfo.AcceptChildItem = true;
		}
	}

	private static List<PostTabItem> GetDraggedTabs(object? data) {
		static bool IsBookmarkableTab(PostTabItem tab) =>
			tab.Kind is Enums.PostTabKind.Search or Enums.PostTabKind.Pool;

		if (data is PostTabItem tab) {
			return IsBookmarkableTab(tab) ? [tab] : [];
		}

		if (data is IEnumerable items and not string) {
			return items.OfType<PostTabItem>().Where(IsBookmarkableTab).ToList();
		}

		return [];
	}

	private static bool IsDescendant(BookmarkNode ancestor, BookmarkNode possibleDescendant) {
		BookmarkNode? current = possibleDescendant;
		while (current != null) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}

			current = current.Parent;
		}

		return false;
	}
}
