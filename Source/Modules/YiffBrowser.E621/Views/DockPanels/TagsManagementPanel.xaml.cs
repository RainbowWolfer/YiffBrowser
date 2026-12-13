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
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class TagsManagementPanel : UserControl {
	public TagsManagementPanel() => InitializeComponent();

	private void NewBlockRuleBox_KeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm) {
			return;
		}

		if (e.Key == Key.Enter) {
			if (vm.AddBlockRuleCommand.CanExecute(null)) {
				vm.AddBlockRuleCommand.Execute(null);
			}

			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			vm.NewBlockRuleText = string.Empty;
			e.Handled = true;
		}
	}

	private void BlockRuleItem_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (IsInsideButton(e.OriginalSource as DependencyObject)) {
			return;
		}

		if (DataContext is TagsManagementPanelViewModel vm
			&& sender is FrameworkElement { DataContext: BlockRuleItem item }) {
			vm.BeginEditBlockRule(item);
			e.Handled = true;
		}
	}

	private static bool IsInsideButton(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = System.Windows.Media.VisualTreeHelper.GetParent(current)) {
			if (current is System.Windows.Controls.Primitives.ButtonBase) {
				return true;
			}
		}

		return false;
	}

	private void BlockRuleEditBox_KeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm
			|| sender is not TextBox { DataContext: BlockRuleItem item }) {
			return;
		}

		if (e.Key == Key.Enter) {
			vm.CommitEditBlockRule(item);
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			vm.CancelEditBlockRule(item);
			e.Handled = true;
		}
	}

	private void BlockRuleEditBox_LostFocus(object sender, RoutedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm
			&& sender is TextBox { DataContext: BlockRuleItem { IsEditing: true } item }) {
			vm.CommitEditBlockRule(item);
		}
	}

	private void BlockRuleEditBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (e.NewValue is true && sender is TextBox textBox) {
			textBox.Dispatcher.BeginInvoke(() => {
				textBox.Focus();
				textBox.SelectAll();
			});
		}
	}
}

[DockPanelID(nameof(TagsManagementPanelItem), remainInstance: true)]
internal class TagsManagementPanelItem : DockPanelItemBase<TagsManagementPanel> {
	public TagsManagementPanelItem() {
		Name = "Tags Management";
		Icon = IconNameEnum.Manage;
	}
}

internal class TagsManagementPanelViewModel : DockPanelViewModelBase<TagsManagementPanelItem> {
	private TagListsService? service;
	private int suppressServiceRebuild;
	private (int TabIndex, string? GroupId, string? RuleId)? pendingFocus;

	public ObservableCollection<BlockGroupItem> BlockGroups { get; } = [];
	public ObservableCollection<HighlightGroupItem> HighlightGroups { get; } = [];
	public ObservableCollection<ColorSwatchItem> ColorSwatches { get; } = [];
	public ObservableCollection<GlyphChoiceItem> GlyphChoices { get; } = [];

	public IDropTarget BlockGroupsDropHandler => field ??= new BlockGroupsDropHandler(this);
	public IDropTarget HighlightGroupsDropHandler => field ??= new HighlightGroupsDropHandler(this);
	public IDropTarget HighlightRulesDropHandler => field ??= new HighlightRulesDropHandler(this);

	public TagsManagementPanelViewModel() {
		foreach (string hex in TagListDefaults.Colors) {
			ColorSwatches.Add(new ColorSwatchItem(hex));
		}

		foreach (HighlightGlyphOption option in TagListDefaults.Glyphs) {
			GlyphChoices.Add(new GlyphChoiceItem(option));
		}
	}

	public int SelectedTabIndex {
		get => GetProperty(() => SelectedTabIndex);
		set => SetProperty(() => SelectedTabIndex, value);
	}

	public BlockGroupItem? SelectedBlockGroup {
		get => GetProperty(() => SelectedBlockGroup);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedBlockGroup), value)) {
				return;
			}

			SetProperty(() => SelectedBlockGroup, value);
			RaisePropertyChanged(() => HasSelectedBlockGroup);
			NewBlockRuleText = string.Empty;
			RaiseCommandStates();
		}
	}

	public bool HasSelectedBlockGroup => SelectedBlockGroup != null;

	public bool IsBlockTextMode {
		get => GetProperty(() => IsBlockTextMode);
		set {
			if (SetProperty(() => IsBlockTextMode, value)) {
				RaisePropertyChanged(() => IsBlockListMode);
			}
		}
	}

	public bool IsBlockListMode {
		get => !IsBlockTextMode;
		set => IsBlockTextMode = !value;
	}

	public string NewBlockRuleText {
		get => GetProperty(() => NewBlockRuleText);
		set {
			SetProperty(() => NewBlockRuleText, value);
			addBlockRuleCommand?.RaiseCanExecuteChanged();
		}
	}

	public HighlightGroupItem? SelectedHighlightGroup {
		get => GetProperty(() => SelectedHighlightGroup);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedHighlightGroup), value)) {
				return;
			}

			SetProperty(() => SelectedHighlightGroup, value);
			RaisePropertyChanged(() => HasSelectedHighlightGroup);
			SelectedHighlightRule = value?.Rules.FirstOrDefault();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedHighlightGroup => SelectedHighlightGroup != null;

	public HighlightRuleItem? SelectedHighlightRule {
		get => GetProperty(() => SelectedHighlightRule);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedHighlightRule), value)) {
				return;
			}

			SetProperty(() => SelectedHighlightRule, value);
			RaisePropertyChanged(() => HasSelectedHighlightRule);
			SyncPickerSelections();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedHighlightRule => SelectedHighlightRule != null;

	public bool IsLoggedIn => service?.IsLoggedIn == true;
	public string? BlacklistSyncError => service?.BlacklistSyncError;
	public string? FollowSyncError => service?.FollowSyncError;
	public bool CanUndoAccountPull => service?.CanUndoAccountPull == true;
	public bool CanUndoFollowPull => service?.CanUndoFollowPull == true;
	public string UndoAccountPullToolTip => service?.CanUndoAccountPull == true
		? $"Undo last pull (restore {service.AccountUndoRuleCount} {(service.AccountUndoRuleCount == 1 ? "rule" : "rules")})"
		: "Undo last pull";
	public string UndoFollowPullToolTip => service?.CanUndoFollowPull == true
		? $"Undo last pull (restore {service.FollowUndoRuleCount} {(service.FollowUndoRuleCount == 1 ? "rule" : "rules")})"
		: "Undo last pull";
	public int TotalBlockRuleCount => BlockGroups.Sum(g => g.RuleCount);
	public int TotalHighlightRuleCount => HighlightGroups.Sum(g => g.RuleCount);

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
		if (pendingFocus is { } target) {
			pendingFocus = null;
			SelectedTabIndex = target.TabIndex;
			RebuildAll(selectHighlightGroupId: target.GroupId, selectHighlightRuleId: target.RuleId);
		} else {
			RebuildAll();
		}
	}

	public void FocusHighlightRule(string? groupId = null, string? ruleId = null) {
		SelectedTabIndex = 1;
		if (service == null) {
			pendingFocus = (1, groupId, ruleId);
			return;
		}

		RebuildAll(selectHighlightGroupId: groupId, selectHighlightRuleId: ruleId);
	}

	public override void Dispose() {
		if (service != null) {
			service.Changed -= OnServiceChanged;
			service = null;
		}

		base.Dispose();
	}

	private void OnServiceChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => IsLoggedIn);
		RaisePropertyChanged(() => BlacklistSyncError);
		RaisePropertyChanged(() => FollowSyncError);
		RaisePropertyChanged(() => CanUndoAccountPull);
		RaisePropertyChanged(() => CanUndoFollowPull);
		RaisePropertyChanged(() => UndoAccountPullToolTip);
		RaisePropertyChanged(() => UndoFollowPullToolTip);
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
		RaiseCommandStates();

		if (suppressServiceRebuild > 0) {
			return;
		}

		RebuildAll();
	}

	private void NotifyService(bool uploadAccount = false, bool uploadFollow = false) {
		if (service == null) {
			return;
		}

		suppressServiceRebuild++;
		try {
			service.NotifyChanged(uploadAccount: uploadAccount, uploadFollow: uploadFollow);
		} finally {
			suppressServiceRebuild--;
		}

		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private void RebuildAll(string? selectBlockGroupId = null, string? selectHighlightGroupId = null, string? selectHighlightRuleId = null) {
		if (service == null) {
			return;
		}

		string? targetBlockId = selectBlockGroupId ?? SelectedBlockGroup?.Id;
		string? targetHighlightGroupId = selectHighlightGroupId ?? SelectedHighlightGroup?.Id;
		string? targetHighlightRuleId = selectHighlightRuleId ?? SelectedHighlightRule?.Id;

		ModuleTagListsState state = service.EnsureLoaded();

		BlockGroups.Clear();
		foreach (TagBlockGroupState group in state.BlockGroups) {
			BlockGroups.Add(new BlockGroupItem(group, uploadAccount => NotifyService(uploadAccount: uploadAccount)));
		}

		HighlightGroups.Clear();
		foreach (HighlightGroupState group in state.HighlightGroups) {
			HighlightGroups.Add(new HighlightGroupItem(group, uploadFollow => NotifyService(uploadFollow: uploadFollow)));
		}

		SelectedBlockGroup = BlockGroups.FirstOrDefault(g => g.Id == targetBlockId) ?? BlockGroups.FirstOrDefault();

		HighlightGroupItem? nextHighlightGroup = HighlightGroups.FirstOrDefault(g => g.Id == targetHighlightGroupId)
			?? HighlightGroups.FirstOrDefault();
		SetProperty(() => SelectedHighlightGroup, nextHighlightGroup);
		RaisePropertyChanged(() => HasSelectedHighlightGroup);
		SelectedHighlightRule = nextHighlightGroup?.Rules.FirstOrDefault(r => r.Id == targetHighlightRuleId)
			?? nextHighlightGroup?.Rules.FirstOrDefault();
		RaisePropertyChanged(() => HasSelectedHighlightRule);

		SyncPickerSelections();
		RaisePropertyChanged(() => IsLoggedIn);
		RaisePropertyChanged(() => BlacklistSyncError);
		RaisePropertyChanged(() => FollowSyncError);
		RaisePropertyChanged(() => CanUndoAccountPull);
		RaisePropertyChanged(() => CanUndoFollowPull);
		RaisePropertyChanged(() => UndoAccountPullToolTip);
		RaisePropertyChanged(() => UndoFollowPullToolTip);
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
		RaiseCommandStates();
	}

	private void SyncPickerSelections() {
		string? activeColor = SelectedHighlightRule?.Color;
		foreach (ColorSwatchItem swatch in ColorSwatches) {
			swatch.IsSelected = activeColor != null && string.Equals(swatch.Hex, activeColor, StringComparison.OrdinalIgnoreCase);
		}

		string? activeGlyph = SelectedHighlightRule?.Glyph;
		foreach (GlyphChoiceItem glyph in GlyphChoices) {
			glyph.IsSelected = activeGlyph != null && string.Equals(glyph.Glyph, activeGlyph, StringComparison.Ordinal);
		}
	}

	private void RaiseCommandStates() {
		addBlockGroupCommand?.RaiseCanExecuteChanged();
		deleteBlockGroupCommand?.RaiseCanExecuteChanged();
		duplicateBlockGroupCommand?.RaiseCanExecuteChanged();
		addBlockRuleCommand?.RaiseCanExecuteChanged();
		pullAccountCommand?.RaiseCanExecuteChanged();
		pushAccountCommand?.RaiseCanExecuteChanged();
		undoAccountPullCommand?.RaiseCanExecuteChanged();
		addHighlightGroupCommand?.RaiseCanExecuteChanged();
		deleteHighlightGroupCommand?.RaiseCanExecuteChanged();
		addHighlightRuleCommand?.RaiseCanExecuteChanged();
		deleteHighlightRuleCommand?.RaiseCanExecuteChanged();
		duplicateHighlightRuleCommand?.RaiseCanExecuteChanged();
		pullFollowCommand?.RaiseCanExecuteChanged();
		pushFollowCommand?.RaiseCanExecuteChanged();
		undoFollowPullCommand?.RaiseCanExecuteChanged();
	}

	// Block commands

	private DelegateCommand? addBlockGroupCommand;
	public IDelegateCommand AddBlockGroupCommand => addBlockGroupCommand ??= new(AddBlockGroup, () => service != null);
	private void AddBlockGroup() {
		if (service == null) {
			return;
		}

		TagBlockGroupState group;
		suppressServiceRebuild++;
		try {
			group = service.AddBlockGroup("Group");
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
			copy = service.AddBlockGroup($"{source.Name} Copy");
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
		if (SelectedBlockGroup == null || string.IsNullOrWhiteSpace(NewBlockRuleText)) {
			return;
		}

		SelectedBlockGroup.AddRule(NewBlockRuleText);
		NewBlockRuleText = string.Empty;
	}
	private bool CanAddBlockRule() => SelectedBlockGroup != null && !string.IsNullOrWhiteSpace(NewBlockRuleText);

	private DelegateCommand<BlockRuleItem?>? removeBlockRuleCommand;
	public IDelegateCommand RemoveBlockRuleCommand => removeBlockRuleCommand ??= new(item => {
		if (item != null && SelectedBlockGroup != null) {
			SelectedBlockGroup.RemoveRule(item);
		}
	});

	private DelegateCommand<BlockRuleItem?>? beginEditBlockRuleCommand;
	public IDelegateCommand BeginEditBlockRuleCommand => beginEditBlockRuleCommand ??= new(BeginEditBlockRule);
	public void BeginEditBlockRule(BlockRuleItem? item) {
		if (item == null || SelectedBlockGroup == null) {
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

	public void CommitEditBlockRule(BlockRuleItem item) => SelectedBlockGroup?.CommitRuleEdit(item);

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

	private AsyncCommand? pullAccountCommand;
	public IDelegateCommand PullAccountCommand => pullAccountCommand ??= new(PullAccountAsync, () => service?.IsLoggedIn == true);
	private async Task PullAccountAsync() {
		if (service != null) {
			await service.PullAccountAsync();
			RebuildAll();
		}
	}

	private AsyncCommand? pushAccountCommand;
	public IDelegateCommand PushAccountCommand => pushAccountCommand ??= new(PushAccountAsync, () => service?.IsLoggedIn == true);
	private async Task PushAccountAsync() {
		if (service != null) {
			await service.UploadAccountAsync();
		}
	}

	private DelegateCommand? undoAccountPullCommand;
	public IDelegateCommand UndoAccountPullCommand => undoAccountPullCommand ??= new(UndoAccountPull, () => service?.CanUndoAccountPull == true);
	private void UndoAccountPull() {
		if (service?.UndoAccountPull() == true) {
			RebuildAll();
		}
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
			group = service.AddHighlightGroup("Group");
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
	public IDelegateCommand AddHighlightRuleCommand => addHighlightRuleCommand ??= new(AddHighlightRule, () => service != null && SelectedHighlightGroup != null);
	private void AddHighlightRule() {
		if (service == null || SelectedHighlightGroup == null) {
			return;
		}

		HighlightRuleState rule;
		suppressServiceRebuild++;
		try {
			rule = service.AddHighlightRule(SelectedHighlightGroup.State, name: string.Empty);
		} finally {
			suppressServiceRebuild--;
		}

		HighlightRuleItem item = new(SelectedHighlightGroup.State, rule, uploadFollow => NotifyService(uploadFollow: uploadFollow));
		SelectedHighlightGroup.Rules.Add(item);
		SelectedHighlightGroup.RaiseRuleCount();
		SelectedHighlightRule = item;
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private DelegateCommand<HighlightRuleItem?>? deleteHighlightRuleCommand;
	public IDelegateCommand DeleteHighlightRuleCommand => deleteHighlightRuleCommand ??= new(DeleteHighlightRule, r => (r ?? SelectedHighlightRule) != null);
	private void DeleteHighlightRule(HighlightRuleItem? rule) {
		HighlightRuleItem? target = rule ?? SelectedHighlightRule;
		HighlightGroupItem? group = SelectedHighlightGroup;
		if (service == null || target == null || group == null) {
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
	public IDelegateCommand DuplicateHighlightRuleCommand => duplicateHighlightRuleCommand ??= new(DuplicateHighlightRule, r => (r ?? SelectedHighlightRule) != null);
	private void DuplicateHighlightRule(HighlightRuleItem? rule) {
		HighlightRuleItem? source = rule ?? SelectedHighlightRule;
		HighlightGroupItem? group = SelectedHighlightGroup;
		if (service == null || source == null || group == null) {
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

		HighlightRuleItem item = new(group.State, copy, uploadFollow => NotifyService(uploadFollow: uploadFollow));
		group.Rules.Add(item);
		group.RaiseRuleCount();
		SelectedHighlightRule = item;
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private DelegateCommand<string>? setHighlightColorCommand;
	public IDelegateCommand SetHighlightColorCommand => setHighlightColorCommand ??= new(color => {
		if (SelectedHighlightRule != null && color.IsNotBlank()) {
			SelectedHighlightRule.Color = color;
			SyncPickerSelections();
		}
	});

	private DelegateCommand<string>? setHighlightGlyphCommand;
	public IDelegateCommand SetHighlightGlyphCommand => setHighlightGlyphCommand ??= new(glyph => {
		if (SelectedHighlightRule != null && glyph.IsNotBlank()) {
			SelectedHighlightRule.Glyph = glyph;
			SyncPickerSelections();
		}
	});

	private AsyncCommand? pullFollowCommand;
	public IDelegateCommand PullFollowCommand => pullFollowCommand ??= new(PullFollowAsync, () => service?.IsLoggedIn == true);
	private async Task PullFollowAsync() {
		if (service != null) {
			await service.PullFollowAsync();
			RebuildAll();
		}
	}

	private AsyncCommand? pushFollowCommand;
	public IDelegateCommand PushFollowCommand => pushFollowCommand ??= new(PushFollowAsync, () => service?.IsLoggedIn == true);
	private async Task PushFollowAsync() {
		if (service != null) {
			await service.UploadFollowAsync();
		}
	}

	private DelegateCommand? undoFollowPullCommand;
	public IDelegateCommand UndoFollowPullCommand => undoFollowPullCommand ??= new(UndoFollowPull, () => service?.CanUndoFollowPull == true);
	private void UndoFollowPull() {
		if (service?.UndoFollowPull() == true) {
			RebuildAll();
		}
	}

	// Drag-and-drop operations

	public void MoveBlockGroup(BlockGroupItem moving, BlockGroupItem target, bool before) {
		if (service == null || ReferenceEquals(moving, target)) {
			return;
		}

		ModuleTagListsState state = service.EnsureLoaded();
		MoveInList(state.BlockGroups, moving.State, target.State, before);
		NotifyService();
		RebuildAll(selectBlockGroupId: moving.Id);
	}

	public void MoveHighlightGroup(HighlightGroupItem moving, HighlightGroupItem target, bool before) {
		if (service == null || ReferenceEquals(moving, target)) {
			return;
		}

		ModuleTagListsState state = service.EnsureLoaded();
		MoveInList(state.HighlightGroups, moving.State, target.State, before);
		NotifyService();
		RebuildAll(selectHighlightGroupId: moving.Id, selectHighlightRuleId: SelectedHighlightRule?.Id);
	}

	public void ReorderHighlightRule(HighlightRuleItem moving, HighlightRuleItem target, bool before) {
		if (service == null || SelectedHighlightGroup == null || ReferenceEquals(moving, target)) {
			return;
		}

		MoveInList(SelectedHighlightGroup.State.Rules, moving.State, target.State, before);
		NotifyService(uploadFollow: SelectedHighlightGroup.IsFollow);
		RebuildAll(selectHighlightGroupId: SelectedHighlightGroup.Id, selectHighlightRuleId: moving.Id);
	}

	public void MoveHighlightRuleToGroup(HighlightRuleItem moving, HighlightGroupItem destination) {
		if (service == null || ReferenceEquals(moving.Group, destination.State)) {
			return;
		}

		bool followTouched = moving.Group.IsFollow || destination.IsFollow;
		moving.Group.Rules.Remove(moving.State);
		destination.State.Rules.Add(moving.State);
		moving.Group = destination.State;

		NotifyService(uploadFollow: followTouched);
		RebuildAll(selectHighlightGroupId: destination.Id, selectHighlightRuleId: moving.Id);
	}

	private static void MoveInList<T>(List<T> list, T item, T target, bool before) where T : class {
		if (!list.Remove(item)) {
			return;
		}

		int index = list.IndexOf(target);
		if (index < 0) {
			list.Add(item);
			return;
		}

		if (!before) {
			index++;
		}

		list.Insert(Math.Min(index, list.Count), item);
	}
}
