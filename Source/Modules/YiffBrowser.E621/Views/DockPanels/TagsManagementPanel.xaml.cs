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
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views.DockPanels;

internal enum RuleAutocompleteTarget {
	None,
	HighlightTags,
	NewBlockRule,
}

public partial class TagsManagementPanel : UserControl {
	private Window? hostWindow;

	public TagsManagementPanel() {
		InitializeComponent();
		Loaded += TagsManagementPanel_Loaded;
		Unloaded += TagsManagementPanel_Unloaded;
	}

	private void TagsManagementPanel_Loaded(object sender, RoutedEventArgs e) {
		DetachHostWindow();
		hostWindow = Window.GetWindow(this);
		if (hostWindow != null) {
			hostWindow.Deactivated += HostWindow_DismissAutocomplete;
			hostWindow.LocationChanged += HostWindow_DismissAutocomplete;
		}
	}

	private void TagsManagementPanel_Unloaded(object sender, RoutedEventArgs e) {
		DetachHostWindow();
		if (DataContext is TagsManagementPanelViewModel vm) {
			vm.CloseAutocomplete();
		}
	}

	private void DetachHostWindow() {
		if (hostWindow != null) {
			hostWindow.Deactivated -= HostWindow_DismissAutocomplete;
			hostWindow.LocationChanged -= HostWindow_DismissAutocomplete;
			hostWindow = null;
		}
	}

	private void HostWindow_DismissAutocomplete(object? sender, EventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm) {
			vm.CloseAutocomplete();
		}
	}

	private void HighlightTagsBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.HighlightTags, box.Text, box.CaretIndex);
		}
	}

	private void HighlightTagsBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && vm.ActiveAutocompleteTarget == RuleAutocompleteTarget.HighlightTags) {
			vm.CloseAutocomplete();
		}
	}

	private void HighlightTagsBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox { IsKeyboardFocusWithin: true } box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.HighlightTags, box.Text, box.CaretIndex);
		}
	}

	private void HighlightTagsBox_SelectionChanged(object sender, RoutedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox { IsKeyboardFocusWithin: true } box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.HighlightTags, box.Text, box.CaretIndex);
		}
	}

	private void HighlightTagsBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm || sender is not TextBox box) {
			return;
		}

		HandleAutocompletePreviewKeyDown(
			vm,
			box,
			RuleAutocompleteTarget.HighlightTags,
			HighlightAutocompleteListBox,
			acceptFirstOnEnter: true,
			e);
	}

	private void NewBlockRuleBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.NewBlockRule, box.Text, box.CaretIndex);
		}
	}

	private void NewBlockRuleBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && vm.ActiveAutocompleteTarget == RuleAutocompleteTarget.NewBlockRule) {
			vm.CloseAutocomplete();
		}
	}

	private void NewBlockRuleBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox { IsKeyboardFocusWithin: true } box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.NewBlockRule, box.Text, box.CaretIndex);
		}
	}

	private void NewBlockRuleBox_SelectionChanged(object sender, RoutedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm && sender is TextBox { IsKeyboardFocusWithin: true } box) {
			vm.UpdateAutocomplete(RuleAutocompleteTarget.NewBlockRule, box.Text, box.CaretIndex);
		}
	}

	private void NewBlockRuleBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm || sender is not TextBox box) {
			return;
		}

		HandleAutocompletePreviewKeyDown(
			vm,
			box,
			RuleAutocompleteTarget.NewBlockRule,
			BlockAutocompleteListBox,
			acceptFirstOnEnter: false,
			e);
	}

	private void HandleAutocompletePreviewKeyDown(
		TagsManagementPanelViewModel vm,
		TextBox box,
		RuleAutocompleteTarget target,
		ListBox listBox,
		bool acceptFirstOnEnter,
		KeyEventArgs e) {
		if (e.Key == Key.Space && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) {
			vm.ForceRefreshAutocomplete(target, box.Text, box.CaretIndex);
			e.Handled = true;
			return;
		}

		bool isOpen = vm.ActiveAutocompleteTarget == target && (vm.AutocompleteSuggestions.Count > 0 || vm.IsAutocompleteLoading);
		if (!isOpen) {
			return;
		}

		if (e.Key == Key.Escape) {
			vm.CloseAutocomplete();
			e.Handled = true;
			return;
		}

		if (vm.AutocompleteSuggestions.Count == 0) {
			return;
		}

		if (e.Key == Key.Down) {
			int next = listBox.SelectedIndex < 0
				? 0
				: (listBox.SelectedIndex + 1) % vm.AutocompleteSuggestions.Count;
			listBox.SelectedIndex = next;
			listBox.ScrollIntoView(listBox.SelectedItem);
			e.Handled = true;
		} else if (e.Key == Key.Up) {
			int next = listBox.SelectedIndex <= 0
				? vm.AutocompleteSuggestions.Count - 1
				: listBox.SelectedIndex - 1;
			listBox.SelectedIndex = next;
			listBox.ScrollIntoView(listBox.SelectedItem);
			e.Handled = true;
		} else if (e.Key == Key.Tab) {
			SearchTagItem? chosen = vm.SelectedAutocompleteSuggestion ?? vm.AutocompleteSuggestions.FirstOrDefault();
			if (chosen != null) {
				ApplySuggestionToTextBox(vm, box, target, chosen);
				e.Handled = true;
			}
		} else if (e.Key == Key.Enter) {
			SearchTagItem? chosen = vm.SelectedAutocompleteSuggestion
				?? (acceptFirstOnEnter ? vm.AutocompleteSuggestions.FirstOrDefault() : null);
			if (chosen != null) {
				ApplySuggestionToTextBox(vm, box, target, chosen);
				e.Handled = true;
			}
		}
	}

	private void AutocompleteItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm
			|| sender is not ListBoxItem { DataContext: SearchTagItem item }) {
			return;
		}

		RuleAutocompleteTarget target = vm.ActiveAutocompleteTarget;
		TextBox? box = target switch {
			RuleAutocompleteTarget.HighlightTags => HighlightTagsBox,
			RuleAutocompleteTarget.NewBlockRule => NewBlockRuleBox,
			_ => null,
		};

		if (box != null) {
			ApplySuggestionToTextBox(vm, box, target, item);
			e.Handled = true;
		}
	}

	private static void ApplySuggestionToTextBox(
		TagsManagementPanelViewModel vm,
		TextBox box,
		RuleAutocompleteTarget target,
		SearchTagItem item) {
		(string NewText, int NewCaret)? applied = vm.ApplyAutocompleteSuggestion(item, box.Text, box.CaretIndex);
		if (applied is not { } result) {
			return;
		}

		vm.RunWithAutocompleteSuppressed(() => {
			if (target == RuleAutocompleteTarget.HighlightTags && vm.SelectedHighlightRule != null) {
				vm.SelectedHighlightRule.TagsText = result.NewText;
			} else if (target == RuleAutocompleteTarget.NewBlockRule) {
				vm.NewBlockRuleText = result.NewText;
			} else {
				box.Text = result.NewText;
			}

			box.CaretIndex = Math.Clamp(result.NewCaret, 0, box.Text.Length);
			box.Focus();
		});
	}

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
	private E621API? api;
	private int suppressServiceRebuild;
	private (int TabIndex, string? GroupId, string? RuleId)? pendingFocus;
	private CancellationTokenSource? autocompleteCts;
	private TagTokenSpan? activeTokenSpan;
	private string? lastCompletedText;
	private int suppressAutocompleteDepth;
	private System.Windows.Threading.DispatcherTimer? highlightEditDebounceTimer;
	private bool pendingHighlightEditUploadFollow;

	public ObservableCollection<BlockGroupItem> BlockGroups { get; } = [];
	public ObservableCollection<HighlightGroupItem> HighlightGroups { get; } = [];
	public ObservableCollection<ColorSwatchItem> ColorSwatches { get; } = [];
	public ObservableCollection<GlyphChoiceItem> GlyphChoices { get; } = [];
	public ObservableCollection<SearchTagItem> AutocompleteSuggestions { get; } = [];

	public SearchTagItem? SelectedAutocompleteSuggestion {
		get => GetProperty(() => SelectedAutocompleteSuggestion);
		set => SetProperty(() => SelectedAutocompleteSuggestion, value);
	}

	public bool IsAutocompleteLoading {
		get => GetProperty(() => IsAutocompleteLoading);
		private set {
			if (SetProperty(() => IsAutocompleteLoading, value)) {
				RaiseAutocompleteOpenStates();
			}
		}
	}

	public RuleAutocompleteTarget ActiveAutocompleteTarget {
		get => GetProperty(() => ActiveAutocompleteTarget);
		private set {
			if (SetProperty(() => ActiveAutocompleteTarget, value)) {
				RaiseAutocompleteOpenStates();
			}
		}
	}

	public bool IsHighlightAutocompleteOpen =>
		ActiveAutocompleteTarget == RuleAutocompleteTarget.HighlightTags
		&& (AutocompleteSuggestions.Count > 0 || IsAutocompleteLoading);

	public bool IsBlockAutocompleteOpen =>
		ActiveAutocompleteTarget == RuleAutocompleteTarget.NewBlockRule
		&& (AutocompleteSuggestions.Count > 0 || IsAutocompleteLoading);

	private void RaiseAutocompleteOpenStates() {
		RaisePropertyChanged(() => IsHighlightAutocompleteOpen);
		RaisePropertyChanged(() => IsBlockAutocompleteOpen);
	}

	public void RunWithAutocompleteSuppressed(Action action) {
		suppressAutocompleteDepth++;
		try {
			action();
		} finally {
			suppressAutocompleteDepth--;
		}
	}

	public void ForceRefreshAutocomplete(RuleAutocompleteTarget target, string? text, int caretIndex) {
		lastCompletedText = null;
		UpdateAutocomplete(target, text, caretIndex);
	}

	public void UpdateAutocomplete(RuleAutocompleteTarget target, string? text, int caretIndex) {
		if (suppressAutocompleteDepth > 0) {
			return;
		}

		TagTokenSpan? span = TagAutocompleteTextHelper.GetCurrentToken(text, caretIndex);
		if (span == null) {
			lastCompletedText = null;
			CloseAutocomplete();
			return;
		}

		if (lastCompletedText != null && string.Equals(text, lastCompletedText, StringComparison.Ordinal)) {
			return;
		}

		lastCompletedText = null;
		activeTokenSpan = span;
		ActiveAutocompleteTarget = target;

		CancelAutocompleteRequest();
		E621AutoComplete[] meta = E621MetaCompletions.MatchForRules(span.Value.Query);
		SetAutocompleteSuggestions(meta);

		bool shouldQueryRemote = api != null
			&& span.Value.Query.Length >= 3
			&& !span.Value.Query.Contains(':');
		if (!shouldQueryRemote) {
			IsAutocompleteLoading = false;
			RaiseAutocompleteOpenStates();
			return;
		}

		CancellationTokenSource cts = new();
		autocompleteCts = cts;
		IsAutocompleteLoading = true;
		_ = FetchRemoteAutocompleteAsync(target, span.Value.Query, meta, cts.Token);
	}

	private async Task FetchRemoteAutocompleteAsync(
		RuleAutocompleteTarget target,
		string query,
		E621AutoComplete[] meta,
		CancellationToken token) {
		try {
			await Task.Delay(250, token);
			if (token.IsCancellationRequested || api == null) {
				return;
			}

			E621AutoComplete[]? remote = await api.GetE621AutoCompleteAsync(query, token);
			if (token.IsCancellationRequested || ActiveAutocompleteTarget != target) {
				return;
			}

			List<E621AutoComplete> merged = [];
			HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
			foreach (E621AutoComplete item in meta) {
				if (item.Name is { Length: > 0 } && seen.Add(item.Name)) {
					merged.Add(item);
				}
			}
			if (remote != null) {
				foreach (E621AutoComplete item in remote) {
					if (item.Name is { Length: > 0 } && seen.Add(item.Name)) {
						merged.Add(item);
					}
				}
			}

			SetAutocompleteSuggestions(merged);
			IsAutocompleteLoading = false;
		} catch (OperationCanceledException) {
		} catch {
			if (!token.IsCancellationRequested && ActiveAutocompleteTarget == target) {
				IsAutocompleteLoading = false;
			}
		}
	}

	private void SetAutocompleteSuggestions(IEnumerable<E621AutoComplete> items) {
		AutocompleteSuggestions.Clear();
		foreach (E621AutoComplete item in items) {
			AutocompleteSuggestions.Add(new SearchTagItem(item));
		}

		SelectedAutocompleteSuggestion = null;
		RaiseAutocompleteOpenStates();
	}

	public (string NewText, int NewCaret)? ApplyAutocompleteSuggestion(SearchTagItem? item, string? currentText, int caretIndex) {
		if (item?.AutoComplete.Name is not { Length: > 0 } tag) {
			return null;
		}

		string text = currentText ?? string.Empty;
		TagTokenSpan? span = TagAutocompleteTextHelper.GetCurrentToken(text, caretIndex) ?? activeTokenSpan;
		if (span == null) {
			return null;
		}

		(string newText, int newCaret) = TagAutocompleteTextHelper.ReplaceToken(text, span.Value, tag);
		lastCompletedText = newText;
		CloseAutocomplete();
		return (newText, newCaret);
	}

	public void CloseAutocomplete() {
		CancelAutocompleteRequest();
		ActiveAutocompleteTarget = RuleAutocompleteTarget.None;
		activeTokenSpan = null;
		SelectedAutocompleteSuggestion = null;
		AutocompleteSuggestions.Clear();
		IsAutocompleteLoading = false;
		RaiseAutocompleteOpenStates();
	}

	private void CancelAutocompleteRequest() {
		if (autocompleteCts != null) {
			try {
				autocompleteCts.Cancel();
				autocompleteCts.Dispose();
			} catch {
			}
			autocompleteCts = null;
		}
	}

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
		set {
			if (SetProperty(() => SelectedTabIndex, value)) {
				CloseAutocomplete();
			}
		}
	}

	public BlockGroupItem? SelectedBlockGroup {
		get => GetProperty(() => SelectedBlockGroup);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedBlockGroup), value)) {
				return;
			}

			SetProperty(() => SelectedBlockGroup, value);
			RaisePropertyChanged(() => HasSelectedBlockGroup);
			RaisePropertyChanged(() => IsSelectedBlockGroupSyncing);
			RaisePropertyChanged(() => CanEditSelectedBlockGroup);
			NewBlockRuleText = string.Empty;
			CloseAutocomplete();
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
			RaisePropertyChanged(() => IsSelectedHighlightGroupSyncing);
			RaisePropertyChanged(() => CanEditSelectedHighlightGroup);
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

			FlushPendingHighlightEditNotify();
			CloseAutocomplete();
			lastCompletedText = null;
			SetProperty(() => SelectedHighlightRule, value);
			RaisePropertyChanged(() => HasSelectedHighlightRule);
			SyncPickerSelections();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedHighlightRule => SelectedHighlightRule != null;

	public bool IsLoggedIn => service?.IsLoggedIn == true;
	public bool IsAccountSyncing => service?.IsAccountSyncing == true;
	public string AccountSyncStatusText => service?.AccountSyncStatusText ?? string.Empty;
	public bool CanSyncAccount => IsLoggedIn && !IsAccountSyncing;
	public bool IsSelectedBlockGroupSyncing => SelectedBlockGroup?.IsAccount == true && IsAccountSyncing;
	public bool CanEditSelectedBlockGroup => SelectedBlockGroup != null && !IsSelectedBlockGroupSyncing;

	public bool IsFollowSyncing => service?.IsFollowSyncing == true;
	public string FollowSyncStatusText => service?.FollowSyncStatusText ?? string.Empty;
	public bool CanSyncFollow => IsLoggedIn && !IsFollowSyncing;
	public bool IsSelectedHighlightGroupSyncing => SelectedHighlightGroup?.IsFollow == true && IsFollowSyncing;
	public bool CanEditSelectedHighlightGroup => SelectedHighlightGroup != null && !IsSelectedHighlightGroupSyncing;

	public string? BlacklistSyncError => service?.BlacklistSyncError;
	public string? FollowSyncError => service?.FollowSyncError;
	public bool CanUndoAccountPull => service?.CanUndoAccountPull == true && !IsAccountSyncing;
	public bool CanUndoFollowPull => service?.CanUndoFollowPull == true && !IsFollowSyncing;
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
			service.SyncStateChanged -= OnServiceSyncStateChanged;
		}

		api = E621API.GetAPI(ViewParameter.ModuleType);
		service = TagListsService.Get(ViewParameter.ModuleType);
		service.Changed += OnServiceChanged;
		service.SyncStateChanged += OnServiceSyncStateChanged;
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
		FlushPendingHighlightEditNotify();
		CloseAutocomplete();
		if (service != null) {
			service.Changed -= OnServiceChanged;
			service.SyncStateChanged -= OnServiceSyncStateChanged;
			service = null;
		}

		api = null;
		base.Dispose();
	}

	private void OnServiceSyncStateChanged(object? sender, EventArgs e) {
		RaiseSyncProperties();
		RaiseCommandStates();
	}

	private void OnServiceChanged(object? sender, EventArgs e) {
		RaiseSyncProperties();
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
		RaiseCommandStates();

		if (suppressServiceRebuild > 0) {
			return;
		}

		RebuildAll();
	}

	private void RaiseSyncProperties() {
		RaisePropertyChanged(() => IsLoggedIn);
		RaisePropertyChanged(() => IsAccountSyncing);
		RaisePropertyChanged(() => AccountSyncStatusText);
		RaisePropertyChanged(() => CanSyncAccount);
		RaisePropertyChanged(() => IsSelectedBlockGroupSyncing);
		RaisePropertyChanged(() => CanEditSelectedBlockGroup);
		RaisePropertyChanged(() => IsFollowSyncing);
		RaisePropertyChanged(() => FollowSyncStatusText);
		RaisePropertyChanged(() => CanSyncFollow);
		RaisePropertyChanged(() => IsSelectedHighlightGroupSyncing);
		RaisePropertyChanged(() => CanEditSelectedHighlightGroup);
		RaisePropertyChanged(() => BlacklistSyncError);
		RaisePropertyChanged(() => FollowSyncError);
		RaisePropertyChanged(() => CanUndoAccountPull);
		RaisePropertyChanged(() => CanUndoFollowPull);
		RaisePropertyChanged(() => UndoAccountPullToolTip);
		RaisePropertyChanged(() => UndoFollowPullToolTip);
	}

	private void CancelPendingHighlightEditNotify() {
		highlightEditDebounceTimer?.Stop();
		pendingHighlightEditUploadFollow = false;
	}

	private void ScheduleHighlightEditNotify(bool uploadFollow) {
		pendingHighlightEditUploadFollow |= uploadFollow;
		if (highlightEditDebounceTimer == null) {
			highlightEditDebounceTimer = new System.Windows.Threading.DispatcherTimer {
				Interval = TimeSpan.FromMilliseconds(220),
			};
			highlightEditDebounceTimer.Tick += (_, _) => FlushPendingHighlightEditNotify();
		}

		highlightEditDebounceTimer.Stop();
		highlightEditDebounceTimer.Start();
	}

	private void FlushPendingHighlightEditNotify() {
		if (highlightEditDebounceTimer is not { IsEnabled: true }) {
			return;
		}

		highlightEditDebounceTimer.Stop();
		bool uploadFollow = pendingHighlightEditUploadFollow;
		pendingHighlightEditUploadFollow = false;
		NotifyService(uploadFollow: uploadFollow);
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
			HighlightGroups.Add(new HighlightGroupItem(group, ScheduleHighlightEditNotify));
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
		RaiseSyncProperties();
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
		IconNameEnum activeIcon = SelectedHighlightRule?.Icon ?? IconNameEnum.Empty;
		foreach (GlyphChoiceItem glyph in GlyphChoices) {
			glyph.IsSelected = activeGlyph != null && (
				string.Equals(glyph.Glyph, activeGlyph, StringComparison.OrdinalIgnoreCase)
				|| (activeIcon != IconNameEnum.Empty && glyph.Icon == activeIcon));
		}
	}

	private void RaiseCommandStates() {
		addBlockGroupCommand?.RaiseCanExecuteChanged();
		deleteBlockGroupCommand?.RaiseCanExecuteChanged();
		duplicateBlockGroupCommand?.RaiseCanExecuteChanged();
		addBlockRuleCommand?.RaiseCanExecuteChanged();
		removeBlockRuleCommand?.RaiseCanExecuteChanged();
		beginEditBlockRuleCommand?.RaiseCanExecuteChanged();
		pullAccountCommand?.RaiseCanExecuteChanged();
		pushAccountCommand?.RaiseCanExecuteChanged();
		undoAccountPullCommand?.RaiseCanExecuteChanged();
		addHighlightGroupCommand?.RaiseCanExecuteChanged();
		deleteHighlightGroupCommand?.RaiseCanExecuteChanged();
		addHighlightRuleCommand?.RaiseCanExecuteChanged();
		deleteHighlightRuleCommand?.RaiseCanExecuteChanged();
		duplicateHighlightRuleCommand?.RaiseCanExecuteChanged();
		setHighlightColorCommand?.RaiseCanExecuteChanged();
		setHighlightGlyphCommand?.RaiseCanExecuteChanged();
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
		if (service == null || SelectedHighlightGroup == null || ReferenceEquals(moving, target) || !CanEditSelectedHighlightGroup) {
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
		if (followTouched && IsFollowSyncing) {
			return;
		}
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
