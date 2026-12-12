using GongSolutions.Wpf.DragDrop;
using System.Windows;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.ViewModels;

internal sealed class TagTreeDropHandler(TagsManagementPanelViewModel owner) : IDropTarget {
	public void DragOver(IDropInfo dropInfo) {
		if (dropInfo.Data is not TagTreeNode moving || moving.IsSection) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		TagTreeNode? target = dropInfo.TargetItem as TagTreeNode;
		if (!owner.CanDrop(moving, target, dropInfo.InsertPosition)) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		dropInfo.AcceptChildItem = owner.AcceptsChild(moving, target);
		dropInfo.Effects = DragDropEffects.Move;
		bool into = dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.TargetItemCenter);
		dropInfo.DropTargetAdorner = into ? DropTargetAdorners.Highlight : DropTargetAdorners.Insert;
	}

	public void Drop(IDropInfo dropInfo) {
		if (dropInfo.Data is not TagTreeNode moving || moving.IsSection) {
			return;
		}

		owner.MoveNode(moving, dropInfo.TargetItem as TagTreeNode, dropInfo.InsertPosition);
	}
}
