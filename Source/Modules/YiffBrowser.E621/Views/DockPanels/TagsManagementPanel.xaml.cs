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
