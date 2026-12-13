using GongSolutions.Wpf.DragDrop;
using System.Windows;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.ViewModels;

internal sealed class BlockGroupsDropHandler(TagsManagementPanelViewModel owner) : IDropTarget {
	public void DragOver(IDropInfo dropInfo) {
		if (dropInfo.Data is not BlockGroupItem moving || dropInfo.TargetItem is not BlockGroupItem target || ReferenceEquals(moving, target)) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		dropInfo.Effects = DragDropEffects.Move;
		dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
	}

	public void Drop(IDropInfo dropInfo) {
		if (dropInfo.Data is BlockGroupItem moving && dropInfo.TargetItem is BlockGroupItem target) {
			owner.MoveBlockGroup(moving, target, dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.BeforeTargetItem));
		}
	}
}

internal sealed class HighlightGroupsDropHandler(TagsManagementPanelViewModel owner) : IDropTarget {
	public void DragOver(IDropInfo dropInfo) {
		if (dropInfo.Data is HighlightGroupItem movingGroup
			&& dropInfo.TargetItem is HighlightGroupItem targetGroup
			&& !ReferenceEquals(movingGroup, targetGroup)) {
			dropInfo.Effects = DragDropEffects.Move;
			dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
			return;
		}

		if (dropInfo.Data is HighlightRuleItem movingRule
			&& dropInfo.TargetItem is HighlightGroupItem destGroup
			&& !ReferenceEquals(movingRule.Group, destGroup.State)) {
			dropInfo.Effects = DragDropEffects.Move;
			dropInfo.DropTargetAdorner = DropTargetAdorners.Highlight;
			return;
		}

		dropInfo.Effects = DragDropEffects.None;
		dropInfo.DropTargetAdorner = null;
	}

	public void Drop(IDropInfo dropInfo) {
		if (dropInfo.Data is HighlightGroupItem movingGroup && dropInfo.TargetItem is HighlightGroupItem targetGroup) {
			owner.MoveHighlightGroup(movingGroup, targetGroup, dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.BeforeTargetItem));
		} else if (dropInfo.Data is HighlightRuleItem movingRule && dropInfo.TargetItem is HighlightGroupItem destGroup) {
			owner.MoveHighlightRuleToGroup(movingRule, destGroup);
		}
	}
}

internal sealed class HighlightRulesDropHandler(TagsManagementPanelViewModel owner) : IDropTarget {
	public void DragOver(IDropInfo dropInfo) {
		if (dropInfo.Data is not HighlightRuleItem moving || dropInfo.TargetItem is not HighlightRuleItem target || ReferenceEquals(moving, target)) {
			dropInfo.Effects = DragDropEffects.None;
			dropInfo.DropTargetAdorner = null;
			return;
		}

		dropInfo.Effects = DragDropEffects.Move;
		dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
	}

	public void Drop(IDropInfo dropInfo) {
		if (dropInfo.Data is HighlightRuleItem moving && dropInfo.TargetItem is HighlightRuleItem target) {
			owner.ReorderHighlightRule(moving, target, dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.BeforeTargetItem));
		}
	}
}
