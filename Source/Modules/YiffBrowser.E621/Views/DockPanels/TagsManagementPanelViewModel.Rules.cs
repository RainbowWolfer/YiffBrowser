using DevExpress.Mvvm;
using GongSolutions.Wpf.DragDrop;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views.DockPanels;

internal partial class TagsManagementPanelViewModel {

	private DelegateCommand? addBlockGroupCommand;
	public IDelegateCommand AddBlockGroupCommand => addBlockGroupCommand ??= new(AddBlockGroup, () => service != null);
	private void AddBlockGroup() {
		if (service == null) {
			return;
		}

		TagBlockGroupState group;
		suppressServiceRebuild++;
		try {
			group = service.AddBlockGroup(LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_DefaultGroupName));
		} finally {
			suppressServiceRebuild--;
		}

		RebuildAll(selectBlockGroupId: group.Id);
	}

	private DelegateCommand<BlockGroupItem?>? deleteBlockGroupCommand;
	public IDelegateCommand DeleteBlockGroupCommand => deleteBlockGroupCommand ??= new(DeleteBlockGroup, CanDeleteBlockGroup);
	private void DeleteBlockGroup(BlockGroupItem? group) {
		BlockGroupItem? target = group ?? SelectedBlockGroup;
		if (service == null || target == null || !target.CanDelete) {
			return;
		}

		int index = BlockGroups.IndexOf(target);
		suppressServiceRebuild++;
		try {
			service.DeleteBlockGroup(target.State);
		} finally {
			suppressServiceRebuild--;
		}

		string? fallbackId = BlockGroups.Count > 1
			? BlockGroups[Math.Max(0, index - 1)].Id
			: null;
		RebuildAll(selectBlockGroupId: fallbackId);
	}
	private bool CanDeleteBlockGroup(BlockGroupItem? group) => (group ?? SelectedBlockGroup)?.CanDelete == true;

	private DelegateCommand<BlockGroupItem?>? duplicateBlockGroupCommand;
	public IDelegateCommand DuplicateBlockGroupCommand => duplicateBlockGroupCommand ??= new(DuplicateBlockGroup, g => (g ?? SelectedBlockGroup) != null);
	private void DuplicateBlockGroup(BlockGroupItem? group) {
		BlockGroupItem? source = group ?? SelectedBlockGroup;
		if (service == null || source == null) {
			return;
		}

		TagBlockGroupState copy;
		suppressServiceRebuild++;
		try {
			copy = service.AddBlockGroup(LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_GroupCopySuffix, source.Name));
			copy.Rules = [.. source.State.Rules];
			service.NotifyChanged();
		} finally {
			suppressServiceRebuild--;
		}

		RebuildAll(selectBlockGroupId: copy.Id);
	}

	private DelegateCommand? addBlockRuleCommand;
	public IDelegateCommand AddBlockRuleCommand => addBlockRuleCommand ??= new(AddBlockRule, CanAddBlockRule);
	private void AddBlockRule() {
		if (!CanAddBlockRule()) {
			return;
		}

		SelectedBlockGroup!.AddRule(NewBlockRuleText);
		NewBlockRuleText = string.Empty;
	}
	private bool CanAddBlockRule() => CanEditSelectedBlockGroup && !string.IsNullOrWhiteSpace(NewBlockRuleText);

	private DelegateCommand<BlockRuleItem?>? removeBlockRuleCommand;
	public IDelegateCommand RemoveBlockRuleCommand => removeBlockRuleCommand ??= new(item => {
		if (item != null && CanEditSelectedBlockGroup && SelectedBlockGroup != null) {
			SelectedBlockGroup.RemoveRule(item);
		}
	}, item => item != null && CanEditSelectedBlockGroup);

	private DelegateCommand<BlockRuleItem?>? beginEditBlockRuleCommand;
	public IDelegateCommand BeginEditBlockRuleCommand => beginEditBlockRuleCommand ??= new(BeginEditBlockRule, item => item != null && CanEditSelectedBlockGroup);
	public void BeginEditBlockRule(BlockRuleItem? item) {
		if (item == null || SelectedBlockGroup == null || !CanEditSelectedBlockGroup) {
			return;
		}

		foreach (BlockRuleItem other in SelectedBlockGroup.Rules) {
			if (!ReferenceEquals(other, item) && other.IsEditing) {
				SelectedBlockGroup.CommitRuleEdit(other);
			}
		}

		item.DraftText = item.Text;
		item.IsEditing = true;
	}

	public void CommitEditBlockRule(BlockRuleItem item) {
		if (!CanEditSelectedBlockGroup) {
			CancelEditBlockRule(item);
			return;
		}

		SelectedBlockGroup?.CommitRuleEdit(item);
	}

	public void CancelEditBlockRule(BlockRuleItem item) {
		item.DraftText = item.Text;
		item.IsEditing = false;
	}

	private DelegateCommand<BlockRuleItem?>? copyBlockRuleCommand;
	public IDelegateCommand CopyBlockRuleCommand => copyBlockRuleCommand ??= new(item => {
		if (item?.Text is { Length: > 0 } text) {
			text.CopyToClipboard();
		}
	});

	private void FinishActiveBlockInlineEdits(bool commit) {
		if (SelectedBlockGroup == null) {
			return;
		}

		foreach (BlockRuleItem rule in SelectedBlockGroup.Rules.ToArray()) {
			if (!rule.IsEditing) {
				continue;
			}

			if (commit) {
				SelectedBlockGroup.CommitRuleEdit(rule);
			} else {
				CancelEditBlockRule(rule);
			}
		}
	}

	private AsyncCommand? pullAccountCommand;
	public IDelegateCommand PullAccountCommand => pullAccountCommand ??= new(PullAccountAsync, () => CanSyncAccount);
	private async Task PullAccountAsync() {
		if (service == null || !CanSyncAccount) {
			return;
		}

		CloseAutocomplete();
		FinishActiveBlockInlineEdits(commit: false);
		await service.PullAccountAsync();
	}

	private AsyncCommand? pushAccountCommand;
	public IDelegateCommand PushAccountCommand => pushAccountCommand ??= new(PushAccountAsync, () => CanSyncAccount);
	private async Task PushAccountAsync() {
		if (service == null || !CanSyncAccount) {
			return;
		}

		CloseAutocomplete();
		FinishActiveBlockInlineEdits(commit: true);
		SelectedBlockGroup?.EnsureTrailingNewline();
		await service.UploadAccountAsync();
	}

	private DelegateCommand? undoAccountPullCommand;
	public IDelegateCommand UndoAccountPullCommand => undoAccountPullCommand ??= new(UndoAccountPull, () => CanUndoAccountPull);
	private void UndoAccountPull() {
		if (service == null || !CanUndoAccountPull) {
			return;
		}

		CloseAutocomplete();
		FinishActiveBlockInlineEdits(commit: false);
		service.UndoAccountPull();
	}

	// Highlight commands

	private DelegateCommand? addHighlightGroupCommand;
	public IDelegateCommand AddHighlightGroupCommand => addHighlightGroupCommand ??= new(AddHighlightGroup, () => service != null);
	private void AddHighlightGroup() {
		if (service == null) {
			return;
		}

		HighlightGroupState group;
		suppressServiceRebuild++;
		try {
			group = service.AddHighlightGroup(LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_DefaultGroupName));
		} finally {
			suppressServiceRebuild--;
		}

		RebuildAll(selectHighlightGroupId: group.Id);
	}

	private DelegateCommand<HighlightGroupItem?>? deleteHighlightGroupCommand;
	public IDelegateCommand DeleteHighlightGroupCommand => deleteHighlightGroupCommand ??= new(DeleteHighlightGroup, CanDeleteHighlightGroup);
	private void DeleteHighlightGroup(HighlightGroupItem? group) {
		HighlightGroupItem? target = group ?? SelectedHighlightGroup;
		if (service == null || target == null || !target.CanDelete) {
			return;
		}

		int index = HighlightGroups.IndexOf(target);
		suppressServiceRebuild++;
		try {
			service.DeleteHighlightGroup(target.State);
		} finally {
			suppressServiceRebuild--;
		}

		string? fallbackId = HighlightGroups.Count > 1
			? HighlightGroups[Math.Max(0, index - 1)].Id
			: null;
		RebuildAll(selectHighlightGroupId: fallbackId);
	}
	private bool CanDeleteHighlightGroup(HighlightGroupItem? group) => (group ?? SelectedHighlightGroup)?.CanDelete == true;

	private DelegateCommand? addHighlightRuleCommand;
	public IDelegateCommand AddHighlightRuleCommand => addHighlightRuleCommand ??= new(AddHighlightRule, () => service != null && CanEditSelectedHighlightGroup);
	private void AddHighlightRule() {
		if (service == null || SelectedHighlightGroup == null || !CanEditSelectedHighlightGroup) {
			return;
		}

		HighlightRuleState rule;
		suppressServiceRebuild++;
		try {
			rule = service.AddHighlightRule(SelectedHighlightGroup.State, name: string.Empty);
		} finally {
			suppressServiceRebuild--;
		}

		HighlightRuleItem item = new(SelectedHighlightGroup.State, rule, ScheduleHighlightEditNotify);
		SelectedHighlightGroup.Rules.Add(item);
		SelectedHighlightGroup.RaiseRuleCount();
		SelectedHighlightRule = item;
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private DelegateCommand<HighlightRuleItem?>? deleteHighlightRuleCommand;
	public IDelegateCommand DeleteHighlightRuleCommand => deleteHighlightRuleCommand ??= new(DeleteHighlightRule, r => (r ?? SelectedHighlightRule) != null && CanEditSelectedHighlightGroup);
	private void DeleteHighlightRule(HighlightRuleItem? rule) {
		HighlightRuleItem? target = rule ?? SelectedHighlightRule;
		HighlightGroupItem? group = SelectedHighlightGroup;
		if (service == null || target == null || group == null || !CanEditSelectedHighlightGroup) {
			return;
		}

		int index = group.Rules.IndexOf(target);
		suppressServiceRebuild++;
		try {
			service.DeleteHighlightRule(group.State, target.State);
		} finally {
			suppressServiceRebuild--;
		}

		group.Rules.Remove(target);
		group.RaiseRuleCount();
		if (ReferenceEquals(SelectedHighlightRule, target)) {
			SelectedHighlightRule = group.Rules.Count > 0
				? group.Rules[Math.Min(index, group.Rules.Count - 1)]
				: null;
		}

		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private DelegateCommand<HighlightRuleItem?>? duplicateHighlightRuleCommand;
	public IDelegateCommand DuplicateHighlightRuleCommand => duplicateHighlightRuleCommand ??= new(DuplicateHighlightRule, r => (r ?? SelectedHighlightRule) != null && CanEditSelectedHighlightGroup);
	private void DuplicateHighlightRule(HighlightRuleItem? rule) {
		HighlightRuleItem? source = rule ?? SelectedHighlightRule;
		HighlightGroupItem? group = SelectedHighlightGroup;
		if (service == null || source == null || group == null || !CanEditSelectedHighlightGroup) {
			return;
		}

		HighlightRuleState copy;
		suppressServiceRebuild++;
		try {
			copy = service.AddHighlightRule(group.State, source.State.Name, source.State.Tags);
			copy.Color = source.State.Color;
			copy.Glyph = source.State.Glyph;
			service.NotifyChanged(uploadFollow: group.IsFollow);
		} finally {
			suppressServiceRebuild--;
		}

		HighlightRuleItem item = new(group.State, copy, ScheduleHighlightEditNotify);
		group.Rules.Add(item);
		group.RaiseRuleCount();
		SelectedHighlightRule = item;
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private DelegateCommand<string>? setHighlightColorCommand;
	public IDelegateCommand SetHighlightColorCommand => setHighlightColorCommand ??= new(color => {
		if (SelectedHighlightRule != null && CanEditSelectedHighlightGroup && color.IsNotBlank()) {
			SelectedHighlightRule.Color = color;
			SyncPickerSelections();
		}
	}, _ => CanEditSelectedHighlightGroup);

	private DelegateCommand<string>? setHighlightGlyphCommand;
	public IDelegateCommand SetHighlightGlyphCommand => setHighlightGlyphCommand ??= new(glyph => {
		if (SelectedHighlightRule != null && CanEditSelectedHighlightGroup && glyph.IsNotBlank()) {
			SelectedHighlightRule.Glyph = glyph;
			SyncPickerSelections();
		}
	}, _ => CanEditSelectedHighlightGroup);

	private AsyncCommand? pullFollowCommand;
	public IDelegateCommand PullFollowCommand => pullFollowCommand ??= new(PullFollowAsync, () => CanSyncFollow);
	private async Task PullFollowAsync() {
		if (service == null || !CanSyncFollow) {
			return;
		}

		CloseAutocomplete();
		CancelPendingHighlightEditNotify();
		await service.PullFollowAsync();
	}

	private AsyncCommand? pushFollowCommand;
	public IDelegateCommand PushFollowCommand => pushFollowCommand ??= new(PushFollowAsync, () => CanSyncFollow);
	private async Task PushFollowAsync() {
		if (service == null || !CanSyncFollow) {
			return;
		}

		CloseAutocomplete();
		FlushPendingHighlightEditNotify();
		await service.UploadFollowAsync();
	}

	private DelegateCommand? undoFollowPullCommand;
	public IDelegateCommand UndoFollowPullCommand => undoFollowPullCommand ??= new(UndoFollowPull, () => CanUndoFollowPull);
	private void UndoFollowPull() {
		if (service == null || !CanUndoFollowPull) {
			return;
		}

		CloseAutocomplete();
		CancelPendingHighlightEditNotify();
		service.UndoFollowPull();
	}

	// Hidden Posts commands
}
