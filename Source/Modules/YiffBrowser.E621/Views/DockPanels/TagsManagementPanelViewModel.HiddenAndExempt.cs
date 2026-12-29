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

}
