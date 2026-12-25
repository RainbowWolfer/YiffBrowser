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
		SyncBlockModeRadioButtons();
	}

	private void BlockModeRadioButton_Loaded(object sender, RoutedEventArgs e) => SyncBlockModeRadioButtons();

	private void SyncBlockModeRadioButtons() {
		if (DataContext is not TagsManagementPanelViewModel vm) {
			return;
		}

		if (BlockListModeRadioButton.IsChecked != vm.IsBlockListMode) {
			BlockListModeRadioButton.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, vm.IsBlockListMode);
		}
		if (BlockTextModeRadioButton.IsChecked != vm.IsBlockTextMode) {
			BlockTextModeRadioButton.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, vm.IsBlockTextMode);
		}
	}

	private void BlockRulesTextBox_LostFocus(object sender, RoutedEventArgs e) {
		if (DataContext is TagsManagementPanelViewModel vm) {
			vm.SelectedBlockGroup?.EnsureTrailingNewline();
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
		for (DependencyObject? current = source; current != null; current = ViewHelper.GetParent(current)) {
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

	private void AddHiddenPostIdBox_KeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm) {
			return;
		}

		if (e.Key == Key.Enter) {
			if (vm.HidePostByIdInputCommand.CanExecute(null)) {
				vm.HidePostByIdInputCommand.Execute(null);
			}
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			vm.AddHiddenPostIdText = string.Empty;
			e.Handled = true;
		}
	}

	private void HiddenPostNoteBox_KeyDown(object sender, KeyEventArgs e) {
		if (sender is not TextBox { DataContext: HiddenPostRowItem item } box) {
			return;
		}

		if (e.Key == Key.Enter) {
			item.CommitNote();
			Keyboard.ClearFocus();
			WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(box));
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			item.RevertNote();
			Keyboard.ClearFocus();
			WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(box));
			e.Handled = true;
		}
	}

	private void HiddenPostNoteBox_LostFocus(object sender, RoutedEventArgs e) {
		if (sender is TextBox { DataContext: HiddenPostRowItem item }) {
			item.CommitNote();
		}
	}

	private void HiddenPostItem_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (IsInsideInteractiveInput(e.OriginalSource as DependencyObject)) {
			return;
		}

		if (DataContext is TagsManagementPanelViewModel vm
			&& sender is FrameworkElement { DataContext: HiddenPostRowItem item }
			&& vm.OpenHiddenPostCommand.CanExecute(item)) {
			vm.OpenHiddenPostCommand.Execute(item);
			e.Handled = true;
		}
	}

	private void AddExemptPostIdBox_KeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not TagsManagementPanelViewModel vm) {
			return;
		}

		if (e.Key == Key.Enter) {
			if (vm.ExemptPostByIdInputCommand.CanExecute(null)) {
				vm.ExemptPostByIdInputCommand.Execute(null);
			}
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			vm.AddExemptPostIdText = string.Empty;
			e.Handled = true;
		}
	}

	private void ExemptPostNoteBox_KeyDown(object sender, KeyEventArgs e) {
		if (sender is not TextBox { DataContext: ExemptPostRowItem item } box) {
			return;
		}

		if (e.Key == Key.Enter) {
			item.CommitNote();
			Keyboard.ClearFocus();
			WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(box));
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			item.RevertNote();
			Keyboard.ClearFocus();
			WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(box));
			e.Handled = true;
		}
	}

	private void ExemptPostNoteBox_LostFocus(object sender, RoutedEventArgs e) {
		if (sender is TextBox { DataContext: ExemptPostRowItem item }) {
			item.CommitNote();
		}
	}

	private void ExemptPostItem_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (IsInsideInteractiveInput(e.OriginalSource as DependencyObject)) {
			return;
		}

		if (DataContext is TagsManagementPanelViewModel vm
			&& sender is FrameworkElement { DataContext: ExemptPostRowItem item }
			&& vm.OpenExemptPostCommand.CanExecute(item)) {
			vm.OpenExemptPostCommand.Execute(item);
			e.Handled = true;
		}
	}

	private static bool IsInsideInteractiveInput(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = ViewHelper.GetParent(current)) {
			if (current is System.Windows.Controls.Primitives.ButtonBase
				or System.Windows.Controls.Primitives.TextBoxBase) {
				return true;
			}
		}

		return false;
	}
}

internal sealed class HiddenPostRowItem : BindableBase {
	private readonly Action<HiddenPostRowItem> onSelectionChanged;
	private readonly Action<HiddenPostRowItem, string?> onNoteCommitted;
	private string committedNote;

	public HiddenPostRowItem(
		HiddenPostEntryState entry,
		bool isSelected,
		Action<HiddenPostRowItem> onSelectionChanged,
		Action<HiddenPostRowItem, string?> onNoteCommitted) {
		PostId = entry.PostId;
		PreviewUrl = entry.PreviewUrl;
		HiddenAt = entry.HiddenAt;
		committedNote = entry.Note ?? string.Empty;
		note = committedNote;
		this.isSelected = isSelected;
		this.onSelectionChanged = onSelectionChanged;
		this.onNoteCommitted = onNoteCommitted;
	}

	public int PostId { get; }
	public string PostIdLabel => $"#{PostId}";
	public string? PreviewUrl { get; }
	public DateTime HiddenAt { get; }
	public string HiddenAtText => HiddenAt == default ? string.Empty : HiddenAt.ToString("yyyy-MM-dd HH:mm");

	private bool isSelected;
	public bool IsSelected {
		get => isSelected;
		set {
			if (SetProperty(ref isSelected, value, nameof(IsSelected))) {
				onSelectionChanged(this);
			}
		}
	}

	public void SetSelectedSilently(bool value) {
		if (isSelected != value) {
			isSelected = value;
			RaisePropertyChanged(nameof(IsSelected));
		}
	}

	private string note = string.Empty;
	public string Note {
		get => note;
		set => SetProperty(ref note, value ?? string.Empty, nameof(Note));
	}

	public void RevertNote() {
		Note = committedNote;
	}

	public void CommitNote() {
		string trimmed = (Note ?? string.Empty).Trim();
		if (string.Equals(trimmed, committedNote, StringComparison.Ordinal)) {
			if (!string.Equals(Note, trimmed, StringComparison.Ordinal)) {
				Note = trimmed;
			}
			return;
		}

		committedNote = trimmed;
		Note = trimmed;
		onNoteCommitted(this, string.IsNullOrEmpty(trimmed) ? null : trimmed);
	}
}

internal sealed class ExemptPostRowItem : BindableBase {
	private readonly Action<ExemptPostRowItem> onSelectionChanged;
	private readonly Action<ExemptPostRowItem, string?> onNoteCommitted;
	private string committedNote;

	public ExemptPostRowItem(
		ExemptPostEntryState entry,
		bool isSelected,
		Action<ExemptPostRowItem> onSelectionChanged,
		Action<ExemptPostRowItem, string?> onNoteCommitted) {
		PostId = entry.PostId;
		PreviewUrl = entry.PreviewUrl;
		ExemptedAt = entry.ExemptedAt;
		committedNote = entry.Note ?? string.Empty;
		note = committedNote;
		this.isSelected = isSelected;
		this.onSelectionChanged = onSelectionChanged;
		this.onNoteCommitted = onNoteCommitted;
	}

	public int PostId { get; }
	public string PostIdLabel => $"#{PostId}";
	public string? PreviewUrl { get; }
	public DateTime ExemptedAt { get; }
	public string ExemptedAtText => ExemptedAt == default ? string.Empty : ExemptedAt.ToString("yyyy-MM-dd HH:mm");

	private bool isSelected;
	public bool IsSelected {
		get => isSelected;
		set {
			if (SetProperty(ref isSelected, value, nameof(IsSelected))) {
				onSelectionChanged(this);
			}
		}
	}

	public void SetSelectedSilently(bool value) {
		if (isSelected != value) {
			isSelected = value;
			RaisePropertyChanged(nameof(IsSelected));
		}
	}

	private string note = string.Empty;
	public string Note {
		get => note;
		set => SetProperty(ref note, value ?? string.Empty, nameof(Note));
	}

	public void RevertNote() {
		Note = committedNote;
	}

	public void CommitNote() {
		string trimmed = (Note ?? string.Empty).Trim();
		if (string.Equals(trimmed, committedNote, StringComparison.Ordinal)) {
			if (!string.Equals(Note, trimmed, StringComparison.Ordinal)) {
				Note = trimmed;
			}
			return;
		}

		committedNote = trimmed;
		Note = trimmed;
		onNoteCommitted(this, string.IsNullOrEmpty(trimmed) ? null : trimmed);
	}
}

[DockPanelID(nameof(TagsManagementPanelItem), remainInstance: true)]
internal class TagsManagementPanelItem : DockPanelItemBase<TagsManagementPanel> {
	public TagsManagementPanelItem() {
		SetLocalizedName(LocKeys.E621_Dock_Panels_TagsManagement);
		Icon = IconNameEnum.Manage;
	}
}

internal class TagsManagementPanelViewModel : DockPanelViewModelBase<TagsManagementPanelItem> {
	private TagListsService? service;
	private HiddenPostsService? hiddenPostsService;
	private ExemptPostsService? exemptPostsService;
	private E621API? api;
	private int suppressServiceRebuild;
	private int suppressHiddenPostsRebuild;
	private int suppressExemptPostsRebuild;
	private readonly HashSet<int> selectedHiddenPostIds = [];
	private readonly HashSet<int> selectedExemptPostIds = [];
	private (int TabIndex, string? GroupId, string? RuleId)? pendingFocus;
	private CancellationTokenSource? autocompleteCts;
	private TagTokenSpan? activeTokenSpan;
	private string? lastCompletedText;
	private int suppressAutocompleteDepth;
	private System.Windows.Threading.DispatcherTimer? highlightEditDebounceTimer;
	private bool pendingHighlightEditUploadFollow;

	public ObservableCollection<BlockGroupItem> BlockGroups { get; } = [];
	public ObservableCollection<HighlightGroupItem> HighlightGroups { get; } = [];
	public ObservableCollection<HiddenPostRowItem> FilteredHiddenPosts { get; } = [];
	public ObservableCollection<ExemptPostRowItem> FilteredExemptPosts { get; } = [];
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
			value?.EnsureTrailingNewline();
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
				if (value) {
					SelectedBlockGroup?.EnsureTrailingNewline();
				}
			}
		}
	}

	public bool IsBlockListMode {
		get => !IsBlockTextMode;
		set {
			if (value) {
				IsBlockTextMode = false;
			}
		}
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
	public bool HasPendingAccountUpload => service?.HasPendingAccountUpload == true;
	public string AccountSyncStatusText => service?.AccountSyncStatusText ?? string.Empty;
	public bool CanSyncAccount => IsLoggedIn && !IsAccountSyncing;
	public bool IsSelectedBlockGroupSyncing => SelectedBlockGroup?.IsAccount == true && IsAccountSyncing;
	public bool CanEditSelectedBlockGroup => SelectedBlockGroup != null && !IsSelectedBlockGroupSyncing;
	public string PushAccountToolTip => LocalizationService.Instance.GetString(
		HasPendingAccountUpload
			? LocKeys.E621_TagsManagement_PushAccountPendingToolTip
			: LocKeys.E621_TagsManagement_PushAccountToolTip);

	public bool IsFollowSyncing => service?.IsFollowSyncing == true;
	public bool HasPendingFollowUpload => service?.HasPendingFollowUpload == true;
	public string FollowSyncStatusText => service?.FollowSyncStatusText ?? string.Empty;
	public bool CanSyncFollow => IsLoggedIn && !IsFollowSyncing;
	public bool IsSelectedHighlightGroupSyncing => SelectedHighlightGroup?.IsFollow == true && IsFollowSyncing;
	public bool CanEditSelectedHighlightGroup => SelectedHighlightGroup != null && !IsSelectedHighlightGroupSyncing;
	public string PushFollowToolTip => LocalizationService.Instance.GetString(
		HasPendingFollowUpload
			? LocKeys.E621_TagsManagement_PushFollowPendingToolTip
			: LocKeys.E621_TagsManagement_PushFollowToolTip);

	public string? BlacklistSyncError => service?.BlacklistSyncError;
	public string? FollowSyncError => service?.FollowSyncError;
	public bool CanUndoAccountPull => service?.CanUndoAccountPull == true && !IsAccountSyncing;
	public bool CanUndoFollowPull => service?.CanUndoFollowPull == true && !IsFollowSyncing;
	public string UndoAccountPullToolTip => service?.CanUndoAccountPull == true
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_UndoLastPullCount, service.AccountUndoRuleCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_UndoLastPull);
	public string UndoFollowPullToolTip => service?.CanUndoFollowPull == true
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_UndoLastPullCount, service.FollowUndoRuleCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_UndoLastPull);
	public int TotalBlockRuleCount => BlockGroups.Sum(g => g.RuleCount);
	public int TotalHighlightRuleCount => HighlightGroups.Sum(g => g.RuleCount);

	public int TotalHiddenPostsCount {
		get => GetProperty(() => TotalHiddenPostsCount);
		private set {
			if (SetProperty(() => TotalHiddenPostsCount, value)) {
				RaisePropertyChanged(() => HasHiddenPosts);
				RaisePropertyChanged(() => HiddenPostsEmptyMessage);
			}
		}
	}

	public bool HasHiddenPosts => TotalHiddenPostsCount > 0;
	public bool HasFilteredHiddenPosts => FilteredHiddenPosts.Count > 0;
	public string HiddenPostsEmptyMessage => LocalizationService.Instance.GetString(
		TotalHiddenPostsCount == 0
			? LocKeys.E621_TagsManagement_HiddenEmpty
			: LocKeys.E621_TagsManagement_HiddenEmptyFiltered);

	public string HiddenPostsFilterText {
		get => GetProperty(() => HiddenPostsFilterText);
		set {
			if (SetProperty(() => HiddenPostsFilterText, value ?? string.Empty)) {
				RebuildHiddenPosts();
			}
		}
	}

	public string AddHiddenPostIdText {
		get => GetProperty(() => AddHiddenPostIdText);
		set {
			if (SetProperty(() => AddHiddenPostIdText, value ?? string.Empty)) {
				hidePostByIdInputCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int SelectedHiddenPostCount => selectedHiddenPostIds.Count;
	public bool HasSelectedHiddenPosts => selectedHiddenPostIds.Count > 0;
	public string UnhideSelectedHeader => SelectedHiddenPostCount > 0
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhideSelectedCount, SelectedHiddenPostCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_HiddenUnhideSelected);

	public bool IsClearAllHiddenConfirmOpen {
		get => GetProperty(() => IsClearAllHiddenConfirmOpen);
		set => SetProperty(() => IsClearAllHiddenConfirmOpen, value);
	}

	public int TotalExemptPostsCount {
		get => GetProperty(() => TotalExemptPostsCount);
		private set {
			if (SetProperty(() => TotalExemptPostsCount, value)) {
				RaisePropertyChanged(() => HasExemptPosts);
				RaisePropertyChanged(() => ExemptPostsEmptyMessage);
			}
		}
	}

	public bool HasExemptPosts => TotalExemptPostsCount > 0;
	public bool HasFilteredExemptPosts => FilteredExemptPosts.Count > 0;
	public string ExemptPostsEmptyMessage => LocalizationService.Instance.GetString(
		TotalExemptPostsCount == 0
			? LocKeys.E621_TagsManagement_ExemptEmpty
			: LocKeys.E621_TagsManagement_ExemptEmptyFiltered);

	public string ExemptPostsFilterText {
		get => GetProperty(() => ExemptPostsFilterText);
		set {
			if (SetProperty(() => ExemptPostsFilterText, value ?? string.Empty)) {
				RebuildExemptPosts();
			}
		}
	}

	public string AddExemptPostIdText {
		get => GetProperty(() => AddExemptPostIdText);
		set {
			if (SetProperty(() => AddExemptPostIdText, value ?? string.Empty)) {
				exemptPostByIdInputCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int SelectedExemptPostCount => selectedExemptPostIds.Count;
	public bool HasSelectedExemptPosts => selectedExemptPostIds.Count > 0;
	public string UnexemptSelectedHeader => SelectedExemptPostCount > 0
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_ExemptRemoveSelectedCount, SelectedExemptPostCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_ExemptRemoveSelected);

	public bool IsClearAllExemptConfirmOpen {
		get => GetProperty(() => IsClearAllExemptConfirmOpen);
		set => SetProperty(() => IsClearAllExemptConfirmOpen, value);
	}

	protected override void OnInitialized() {
		base.OnInitialized();
		if (ViewParameter == null) {
			return;
		}

		if (service != null) {
			service.Changed -= OnServiceChanged;
			service.SyncStateChanged -= OnServiceSyncStateChanged;
		}

		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
		}

		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
		}

		api = E621API.GetAPI(ViewParameter.ModuleType);
		service = TagListsService.Get(ViewParameter.ModuleType);
		service.Changed += OnServiceChanged;
		service.SyncStateChanged += OnServiceSyncStateChanged;
		hiddenPostsService = HiddenPostsService.Get(ViewParameter.ModuleType);
		hiddenPostsService.Changed += OnHiddenPostsChanged;
		exemptPostsService = ExemptPostsService.Get(ViewParameter.ModuleType);
		exemptPostsService.Changed += OnExemptPostsChanged;

		if (pendingFocus is { } target) {
			pendingFocus = null;
			SelectedTabIndex = target.TabIndex;
			RebuildAll(selectHighlightGroupId: target.GroupId, selectHighlightRuleId: target.RuleId);
		} else {
			RebuildAll();
		}

		RebuildHiddenPosts();
		RebuildExemptPosts();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		foreach (BlockGroupItem group in BlockGroups) {
			group.RefreshLocalization();
		}
		foreach (HighlightGroupItem group in HighlightGroups) {
			group.RefreshLocalization();
		}
		foreach (GlyphChoiceItem glyph in GlyphChoices) {
			glyph.RefreshLocalization();
		}
		RaiseSyncProperties();
		RaiseHiddenPostsUiProperties();
		RaiseExemptPostsUiProperties();
	}

	public void FocusHighlightRule(string? groupId = null, string? ruleId = null) {
		SelectedTabIndex = 1;
		if (service == null) {
			pendingFocus = (1, groupId, ruleId);
			return;
		}

		RebuildAll(selectHighlightGroupId: groupId, selectHighlightRuleId: ruleId);
	}

	public void FocusHiddenPosts() {
		SelectedTabIndex = 2;
		if (hiddenPostsService == null) {
			pendingFocus = (2, null, null);
			return;
		}

		RebuildHiddenPosts();
	}

	public void FocusExemptPosts() {
		SelectedTabIndex = 3;
		if (exemptPostsService == null) {
			pendingFocus = (3, null, null);
			return;
		}

		RebuildExemptPosts();
	}

	public override void Dispose() {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		FlushPendingHighlightEditNotify();
		CloseAutocomplete();
		if (service != null) {
			service.Changed -= OnServiceChanged;
			service.SyncStateChanged -= OnServiceSyncStateChanged;
			service = null;
		}

		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
			hiddenPostsService = null;
		}

		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
			exemptPostsService = null;
		}

		api = null;
		base.Dispose();
	}

	private void OnHiddenPostsChanged(object? sender, EventArgs e) {
		if (suppressHiddenPostsRebuild > 0) {
			return;
		}

		System.Windows.Threading.Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			RebuildHiddenPosts();
		} else {
			dispatcher.BeginInvoke(RebuildHiddenPosts);
		}
	}

	private void RebuildHiddenPosts() {
		FilteredHiddenPosts.Clear();
		if (hiddenPostsService == null) {
			TotalHiddenPostsCount = 0;
			selectedHiddenPostIds.Clear();
			RaiseHiddenPostsUiProperties();
			return;
		}

		IReadOnlyList<HiddenPostEntryState> allEntries = hiddenPostsService.GetEntries();
		TotalHiddenPostsCount = allEntries.Count;

		HashSet<int> validIds = allEntries.Select(e => e.PostId).ToHashSet();
		selectedHiddenPostIds.RemoveWhere(id => !validIds.Contains(id));

		string filter = (HiddenPostsFilterText ?? string.Empty).Trim();
		string numericFilter = filter.TrimStart('#');

		foreach (HiddenPostEntryState entry in allEntries) {
			if (!string.IsNullOrEmpty(filter)) {
				bool idMatch = entry.PostId.ToString().Contains(numericFilter, StringComparison.OrdinalIgnoreCase);
				bool noteMatch = !string.IsNullOrEmpty(entry.Note)
					&& entry.Note.Contains(filter, StringComparison.OrdinalIgnoreCase);
				if (!idMatch && !noteMatch) {
					continue;
				}
			}

			bool isSelected = selectedHiddenPostIds.Contains(entry.PostId);
			FilteredHiddenPosts.Add(new HiddenPostRowItem(entry, isSelected, OnHiddenPostRowSelectionChanged, OnHiddenPostNoteCommitted));
		}

		RaiseHiddenPostsUiProperties();
	}

	private void OnHiddenPostRowSelectionChanged(HiddenPostRowItem item) {
		if (item.IsSelected) {
			selectedHiddenPostIds.Add(item.PostId);
		} else {
			selectedHiddenPostIds.Remove(item.PostId);
		}
		RaiseHiddenPostsUiProperties();
	}

	private void OnHiddenPostNoteCommitted(HiddenPostRowItem item, string? note) {
		if (hiddenPostsService == null) {
			return;
		}

		suppressHiddenPostsRebuild++;
		try {
			hiddenPostsService.UpdateNote(item.PostId, note);
		} finally {
			suppressHiddenPostsRebuild--;
		}
	}

	private void RaiseHiddenPostsUiProperties() {
		RaisePropertyChanged(() => HasFilteredHiddenPosts);
		RaisePropertyChanged(() => HiddenPostsEmptyMessage);
		RaisePropertyChanged(() => SelectedHiddenPostCount);
		RaisePropertyChanged(() => HasSelectedHiddenPosts);
		RaisePropertyChanged(() => UnhideSelectedHeader);
		RaiseHiddenPostCommandStates();
	}

	private void RaiseHiddenPostCommandStates() {
		openHiddenPostCommand?.RaiseCanExecuteChanged();
		copyHiddenPostIdCommand?.RaiseCanExecuteChanged();
		unhidePostCommand?.RaiseCanExecuteChanged();
		selectAllHiddenPostsCommand?.RaiseCanExecuteChanged();
		deselectAllHiddenPostsCommand?.RaiseCanExecuteChanged();
		unhideSelectedPostsCommand?.RaiseCanExecuteChanged();
		requestClearAllHiddenPostsCommand?.RaiseCanExecuteChanged();
		confirmClearAllHiddenPostsCommand?.RaiseCanExecuteChanged();
		hidePostByIdInputCommand?.RaiseCanExecuteChanged();
	}

	private void OnExemptPostsChanged(object? sender, EventArgs e) {
		if (suppressExemptPostsRebuild > 0) {
			return;
		}

		System.Windows.Threading.Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			RebuildExemptPosts();
		} else {
			_ = dispatcher.BeginInvoke(RebuildExemptPosts);
		}
	}

	private void RebuildExemptPosts() {
		FilteredExemptPosts.Clear();
		if (exemptPostsService == null) {
			TotalExemptPostsCount = 0;
			selectedExemptPostIds.Clear();
			RaiseExemptPostsUiProperties();
			return;
		}

		IReadOnlyList<ExemptPostEntryState> allEntries = exemptPostsService.GetEntries();
		TotalExemptPostsCount = allEntries.Count;

		HashSet<int> validIds = allEntries.Select(e => e.PostId).ToHashSet();
		selectedExemptPostIds.RemoveWhere(id => !validIds.Contains(id));

		string filter = (ExemptPostsFilterText ?? string.Empty).Trim();
		string numericFilter = filter.TrimStart('#');

		foreach (ExemptPostEntryState entry in allEntries) {
			if (!string.IsNullOrEmpty(filter)) {
				bool idMatch = entry.PostId.ToString().Contains(numericFilter, StringComparison.OrdinalIgnoreCase);
				bool noteMatch = !string.IsNullOrEmpty(entry.Note)
					&& entry.Note.Contains(filter, StringComparison.OrdinalIgnoreCase);
				if (!idMatch && !noteMatch) {
					continue;
				}
			}

			bool isSelected = selectedExemptPostIds.Contains(entry.PostId);
			FilteredExemptPosts.Add(new ExemptPostRowItem(entry, isSelected, OnExemptPostRowSelectionChanged, OnExemptPostNoteCommitted));
		}

		RaiseExemptPostsUiProperties();
	}

	private void OnExemptPostRowSelectionChanged(ExemptPostRowItem item) {
		if (item.IsSelected) {
			selectedExemptPostIds.Add(item.PostId);
		} else {
			selectedExemptPostIds.Remove(item.PostId);
		}
		RaiseExemptPostsUiProperties();
	}

	private void OnExemptPostNoteCommitted(ExemptPostRowItem item, string? note) {
		if (exemptPostsService == null) {
			return;
		}

		suppressExemptPostsRebuild++;
		try {
			exemptPostsService.UpdateNote(item.PostId, note);
		} finally {
			suppressExemptPostsRebuild--;
		}
	}

	private void RaiseExemptPostsUiProperties() {
		RaisePropertyChanged(() => HasFilteredExemptPosts);
		RaisePropertyChanged(() => ExemptPostsEmptyMessage);
		RaisePropertyChanged(() => SelectedExemptPostCount);
		RaisePropertyChanged(() => HasSelectedExemptPosts);
		RaisePropertyChanged(() => UnexemptSelectedHeader);
		RaiseExemptPostCommandStates();
	}

	private void RaiseExemptPostCommandStates() {
		openExemptPostCommand?.RaiseCanExecuteChanged();
		copyExemptPostIdCommand?.RaiseCanExecuteChanged();
		unexemptPostCommand?.RaiseCanExecuteChanged();
		selectAllExemptPostsCommand?.RaiseCanExecuteChanged();
		deselectAllExemptPostsCommand?.RaiseCanExecuteChanged();
		unexemptSelectedPostsCommand?.RaiseCanExecuteChanged();
		requestClearAllExemptPostsCommand?.RaiseCanExecuteChanged();
		confirmClearAllExemptPostsCommand?.RaiseCanExecuteChanged();
		exemptPostByIdInputCommand?.RaiseCanExecuteChanged();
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
		RaisePropertyChanged(() => HasPendingAccountUpload);
		RaisePropertyChanged(() => PushAccountToolTip);
		RaisePropertyChanged(() => AccountSyncStatusText);
		RaisePropertyChanged(() => CanSyncAccount);
		RaisePropertyChanged(() => IsSelectedBlockGroupSyncing);
		RaisePropertyChanged(() => CanEditSelectedBlockGroup);
		RaisePropertyChanged(() => IsFollowSyncing);
		RaisePropertyChanged(() => HasPendingFollowUpload);
		RaisePropertyChanged(() => PushFollowToolTip);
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

		RaiseSyncProperties();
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
		RaiseHiddenPostCommandStates();
		RaiseExemptPostCommandStates();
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

	private DelegateCommand<HiddenPostRowItem?>? openHiddenPostCommand;
	public IDelegateCommand OpenHiddenPostCommand => openHiddenPostCommand ??= new(OpenHiddenPost, item => item != null);
	private void OpenHiddenPost(HiddenPostRowItem? item) {
		if (item == null) {
			return;
		}

		MainViewModel.OpenPostByIdTab(item.PostId);
	}

	private DelegateCommand<HiddenPostRowItem?>? copyHiddenPostIdCommand;
	public IDelegateCommand CopyHiddenPostIdCommand => copyHiddenPostIdCommand ??= new(CopyHiddenPostId, item => item != null);
	private void CopyHiddenPostId(HiddenPostRowItem? item) {
		if (item == null) {
			return;
		}

		item.PostId.ToString().CopyToClipboard();
		MainViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedPostIdToast, item.PostId));
	}

	private DelegateCommand<HiddenPostRowItem?>? unhidePostCommand;
	public IDelegateCommand UnhidePostCommand => unhidePostCommand ??= new(UnhidePost, item => item != null && hiddenPostsService != null);
	private void UnhidePost(HiddenPostRowItem? item) {
		if (item == null || hiddenPostsService == null) {
			return;
		}

		if (hiddenPostsService.Unhide(item.PostId)) {
			MainViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhidSingleToast, item.PostId));
		}
	}

	private DelegateCommand? selectAllHiddenPostsCommand;
	public IDelegateCommand SelectAllHiddenPostsCommand => selectAllHiddenPostsCommand ??= new(SelectAllHiddenPosts, () => FilteredHiddenPosts.Count > 0);
	private void SelectAllHiddenPosts() {
		foreach (HiddenPostRowItem item in FilteredHiddenPosts) {
			selectedHiddenPostIds.Add(item.PostId);
			item.SetSelectedSilently(true);
		}
		RaiseHiddenPostsUiProperties();
	}

	private DelegateCommand? deselectAllHiddenPostsCommand;
	public IDelegateCommand DeselectAllHiddenPostsCommand => deselectAllHiddenPostsCommand ??= new(DeselectAllHiddenPosts, () => selectedHiddenPostIds.Count > 0);
	private void DeselectAllHiddenPosts() {
		selectedHiddenPostIds.Clear();
		foreach (HiddenPostRowItem item in FilteredHiddenPosts) {
			item.SetSelectedSilently(false);
		}
		RaiseHiddenPostsUiProperties();
	}

	private DelegateCommand? unhideSelectedPostsCommand;
	public IDelegateCommand UnhideSelectedPostsCommand => unhideSelectedPostsCommand ??= new(UnhideSelectedPosts, () => selectedHiddenPostIds.Count > 0 && hiddenPostsService != null);
	private void UnhideSelectedPosts() {
		if (hiddenPostsService == null || selectedHiddenPostIds.Count == 0) {
			return;
		}

		List<int> ids = [.. selectedHiddenPostIds];
		selectedHiddenPostIds.Clear();
		int removed = hiddenPostsService.UnhideMany(ids);
		if (removed > 0) {
			MainViewModel.ShowToast(removed == 1
				? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhidSingleToast, ids[0])
				: LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhidMultipleToast, removed));
		}
	}

	private DelegateCommand? requestClearAllHiddenPostsCommand;
	public IDelegateCommand RequestClearAllHiddenPostsCommand => requestClearAllHiddenPostsCommand ??= new(
		() => IsClearAllHiddenConfirmOpen = true,
		() => TotalHiddenPostsCount > 0 && hiddenPostsService != null);

	private DelegateCommand? cancelClearAllHiddenPostsCommand;
	public IDelegateCommand CancelClearAllHiddenPostsCommand => cancelClearAllHiddenPostsCommand ??= new(
		() => IsClearAllHiddenConfirmOpen = false);

	private DelegateCommand? confirmClearAllHiddenPostsCommand;
	public IDelegateCommand ConfirmClearAllHiddenPostsCommand => confirmClearAllHiddenPostsCommand ??= new(ConfirmClearAllHiddenPosts, () => TotalHiddenPostsCount > 0 && hiddenPostsService != null);
	private void ConfirmClearAllHiddenPosts() {
		IsClearAllHiddenConfirmOpen = false;
		if (hiddenPostsService == null) {
			return;
		}

		selectedHiddenPostIds.Clear();
		int removed = hiddenPostsService.ClearAll();
		if (removed > 0) {
			MainViewModel.ShowToast(removed == 1
				? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_HiddenUnhidAllSingleToast)
				: LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhidAllMultipleToast, removed));
		}
	}

	private DelegateCommand? hidePostByIdInputCommand;
	public IDelegateCommand HidePostByIdInputCommand => hidePostByIdInputCommand ??= new(HidePostByIdInput, () => TryParsePostIdInput(AddHiddenPostIdText, out _) && hiddenPostsService != null);
	private void HidePostByIdInput() {
		if (hiddenPostsService == null || !TryParsePostIdInput(AddHiddenPostIdText, out int postId)) {
			return;
		}

		bool added = hiddenPostsService.HideById(postId);
		AddHiddenPostIdText = string.Empty;
		MainViewModel.ShowToast(added
			? LocalizationService.Instance.Format(LocKeys.E621_Posts_HiddenSingleToast, postId)
			: LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenAlreadyHiddenToast, postId));
	}

	// Exempt Posts commands

	private DelegateCommand<ExemptPostRowItem?>? openExemptPostCommand;
	public IDelegateCommand OpenExemptPostCommand => openExemptPostCommand ??= new(OpenExemptPost, item => item != null);
	private void OpenExemptPost(ExemptPostRowItem? item) {
		if (item == null) {
			return;
		}

		MainViewModel.OpenPostByIdTab(item.PostId);
	}

	private DelegateCommand<ExemptPostRowItem?>? copyExemptPostIdCommand;
	public IDelegateCommand CopyExemptPostIdCommand => copyExemptPostIdCommand ??= new(CopyExemptPostId, item => item != null);
	private void CopyExemptPostId(ExemptPostRowItem? item) {
		if (item == null) {
			return;
		}

		item.PostId.ToString().CopyToClipboard();
		MainViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedPostIdToast, item.PostId));
	}

	private DelegateCommand<ExemptPostRowItem?>? unexemptPostCommand;
	public IDelegateCommand UnexemptPostCommand => unexemptPostCommand ??= new(UnexemptPost, item => item != null && exemptPostsService != null);
	private void UnexemptPost(ExemptPostRowItem? item) {
		if (item == null || exemptPostsService == null) {
			return;
		}

		if (exemptPostsService.Unexempt(item.PostId)) {
			MainViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_UnexemptedSingleToast, item.PostId));
		}
	}

	private DelegateCommand? selectAllExemptPostsCommand;
	public IDelegateCommand SelectAllExemptPostsCommand => selectAllExemptPostsCommand ??= new(SelectAllExemptPosts, () => FilteredExemptPosts.Count > 0);
	private void SelectAllExemptPosts() {
		foreach (ExemptPostRowItem item in FilteredExemptPosts) {
			selectedExemptPostIds.Add(item.PostId);
			item.SetSelectedSilently(true);
		}
		RaiseExemptPostsUiProperties();
	}

	private DelegateCommand? deselectAllExemptPostsCommand;
	public IDelegateCommand DeselectAllExemptPostsCommand => deselectAllExemptPostsCommand ??= new(DeselectAllExemptPosts, () => selectedExemptPostIds.Count > 0);
	private void DeselectAllExemptPosts() {
		selectedExemptPostIds.Clear();
		foreach (ExemptPostRowItem item in FilteredExemptPosts) {
			item.SetSelectedSilently(false);
		}
		RaiseExemptPostsUiProperties();
	}

	private DelegateCommand? unexemptSelectedPostsCommand;
	public IDelegateCommand UnexemptSelectedPostsCommand => unexemptSelectedPostsCommand ??= new(UnexemptSelectedPosts, () => selectedExemptPostIds.Count > 0 && exemptPostsService != null);
	private void UnexemptSelectedPosts() {
		if (exemptPostsService == null || selectedExemptPostIds.Count == 0) {
			return;
		}

		List<int> ids = [.. selectedExemptPostIds];
		selectedExemptPostIds.Clear();
		int removed = exemptPostsService.UnexemptMany(ids);
		if (removed > 0) {
			MainViewModel.ShowToast(removed == 1
				? LocalizationService.Instance.Format(LocKeys.E621_Posts_UnexemptedSingleToast, ids[0])
				: LocalizationService.Instance.Format(LocKeys.E621_Posts_UnexemptedMultipleToast, removed));
		}
	}

	private DelegateCommand? requestClearAllExemptPostsCommand;
	public IDelegateCommand RequestClearAllExemptPostsCommand => requestClearAllExemptPostsCommand ??= new(
		() => IsClearAllExemptConfirmOpen = true,
		() => TotalExemptPostsCount > 0 && exemptPostsService != null);

	private DelegateCommand? cancelClearAllExemptPostsCommand;
	public IDelegateCommand CancelClearAllExemptPostsCommand => cancelClearAllExemptPostsCommand ??= new(
		() => IsClearAllExemptConfirmOpen = false);

	private DelegateCommand? confirmClearAllExemptPostsCommand;
	public IDelegateCommand ConfirmClearAllExemptPostsCommand => confirmClearAllExemptPostsCommand ??= new(ConfirmClearAllExemptPosts, () => TotalExemptPostsCount > 0 && exemptPostsService != null);
	private void ConfirmClearAllExemptPosts() {
		IsClearAllExemptConfirmOpen = false;
		if (exemptPostsService == null) {
			return;
		}

		selectedExemptPostIds.Clear();
		int removed = exemptPostsService.ClearAll();
		if (removed > 0) {
			MainViewModel.ShowToast(removed == 1
				? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_ExemptRemovedAllSingleToast)
				: LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_ExemptRemovedAllMultipleToast, removed));
		}
	}

	private DelegateCommand? exemptPostByIdInputCommand;
	public IDelegateCommand ExemptPostByIdInputCommand => exemptPostByIdInputCommand ??= new(ExemptPostByIdInput, () => TryParsePostIdInput(AddExemptPostIdText, out _) && exemptPostsService != null);
	private void ExemptPostByIdInput() {
		if (exemptPostsService == null || !TryParsePostIdInput(AddExemptPostIdText, out int postId)) {
			return;
		}

		bool added = exemptPostsService.ExemptById(postId);
		AddExemptPostIdText = string.Empty;
		MainViewModel.ShowToast(added
			? LocalizationService.Instance.Format(LocKeys.E621_Posts_ExemptedSingleToast, postId)
			: LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_ExemptAlreadyExemptToast, postId));
	}

	internal static bool TryParsePostIdInput(string? raw, out int postId) {
		postId = 0;
		if (string.IsNullOrWhiteSpace(raw)) {
			return false;
		}

		string trimmed = raw.Trim();
		if (trimmed.StartsWith("id:", StringComparison.OrdinalIgnoreCase)) {
			trimmed = trimmed[3..].Trim();
		} else if (trimmed.StartsWith('#')) {
			trimmed = trimmed[1..].Trim();
		}

		return int.TryParse(trimmed, out postId) && postId > 0;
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
