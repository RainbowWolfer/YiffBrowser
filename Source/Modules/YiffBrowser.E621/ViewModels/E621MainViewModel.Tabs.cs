using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Views.DockPanels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal partial class E621MainViewModel {
	private DelegateCommand? tabsManageCommand;
	public IDelegateCommand TabsManageCommand => tabsManageCommand ??= new(TabsManage);
	private void TabsManage() {
		ShowTabsManage = true;
		if (!bookmarksLoaded) {
			LoadBookmarks();
		}
	}


	private DelegateCommand? backToTabsCommand;
	public IDelegateCommand BackToTabsCommand => backToTabsCommand ??= new(BackToTabs, CanBackToTabs);
	private void BackToTabs() {
		if (CanBackToTabs()) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}
	}
	private bool CanBackToTabs() => Tabs.IsNotEmpty();

	private DelegateCommand? toggleTabsManageSelectingCommand;
	public IDelegateCommand ToggleTabsManageSelectingCommand => toggleTabsManageSelectingCommand ??= new(ToggleTabsManageSelecting);
	private void ToggleTabsManageSelecting() => IsTabsManageSelecting = !IsTabsManageSelecting;

	private DelegateCommand? toggleBookmarksPanelCommand;
	public IDelegateCommand ToggleBookmarksPanelCommand => toggleBookmarksPanelCommand ??= new(ToggleBookmarksPanel);
	private void ToggleBookmarksPanel() => ShowBookmarksPanel = !ShowBookmarksPanel;

	private PostTabItem? tabSelectionAnchor;

	private DelegateCommand<PostTabItem>? tabCardClickCommand;
	public IDelegateCommand TabCardClickCommand => tabCardClickCommand ??= new(TabCardClick, CanTabCardClick);
	private void TabCardClick(PostTabItem item) {
		if (!CanTabCardClick(item)) {
			return;
		}

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) {
			SelectTabRange(item);
			return;
		}

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || IsTabsManageSelecting) {
			if (!IsTabsManageSelecting) {
				IsTabsManageSelecting = true;
				item.IsManageSelected = true;
			} else {
				item.IsManageSelected = !item.IsManageSelected;
			}

			tabSelectionAnchor = item;
			NotifyTabOverviewChanged();
			return;
		}

		int index = Tabs.IndexOf(item);
		if (index < 0) {
			return;
		}

		TabSelectedIndex = index;
		IsTabsManageSelecting = false;
		ShowTabsManage = false;
	}
	private bool CanTabCardClick(PostTabItem item) => item != null;

	private void SelectTabRange(PostTabItem item) {
		int currentIndex = Tabs.IndexOf(item);
		if (currentIndex < 0) {
			return;
		}

		int anchorIndex = tabSelectionAnchor != null ? Tabs.IndexOf(tabSelectionAnchor) : -1;
		if (anchorIndex < 0) {
			tabSelectionAnchor = item;
			anchorIndex = currentIndex;
		}

		IsTabsManageSelecting = true;
		int start = Math.Min(anchorIndex, currentIndex);
		int end = Math.Max(anchorIndex, currentIndex);
		for (int i = start; i <= end; i++) {
			Tabs[i].IsManageSelected = true;
		}

		NotifyTabOverviewChanged();
	}


	private DelegateCommand<PostTabItem>? cloneTabCommand;
	public IDelegateCommand CloneTabCommand => cloneTabCommand ??= new(CloneTab, CanCloneTab);
	private void CloneTab(PostTabItem item) {
		if (!CanCloneTab(item)) {
			return;
		}

		PostTabItem clone = CloneTabItem(item);
		InsertTabAdjacent(item, clone, activate: true);
	}
	private bool CanCloneTab(PostTabItem item) => item != null;

	private List<PostTabItem> selectedTabBarItems = [];

	public IEnumerable<object>? SelectedTabBarItems {
		get => selectedTabBarItems;
		set {
			selectedTabBarItems = value?.OfType<PostTabItem>().Where(Tabs.Contains).Distinct().ToList() ?? [];
			NotifyTabBarSelectionChanged();
		}
	}

	public int SelectedTabBarCount => selectedTabBarItems.Count(Tabs.Contains);

	public string TabContextCloseHeader {
		get {
			int count = SelectedTabBarCount;
			return count > 1
				? LocalizationService.Instance.Format(LocKeys.E621_Tabs_CloseMultipleFormat, count)
				: LocalizationService.Instance.GetString(LocKeys.Common_Close);
		}
	}

	private void NotifyTabBarSelectionChanged() {
		RaisePropertyChanged(() => SelectedTabBarCount);
		RaisePropertyChanged(() => TabContextCloseHeader);
		closeAllOtherTabsCommand?.RaiseCanExecuteChanged();
	}

	internal List<PostTabItem> ResolveTabBarTargets(PostTabItem item) {
		List<PostTabItem> selected = Tabs.Where(tab => selectedTabBarItems.Contains(tab)).ToList();
		if (selected.Count > 1 && selected.Contains(item)) {
			return selected;
		}

		return [item];
	}

	private DelegateCommand<PostTabItem>? refreshTabCommand;
	public IDelegateCommand RefreshTabCommand => refreshTabCommand ??= new(RefreshTab, CanRefreshTab);
	private void RefreshTab(PostTabItem item) {
		if (!CanRefreshTab(item)) {
			return;
		}

		foreach (PostTabItem target in ResolveTabBarTargets(item)) {
			target.Refresh();
		}
	}
	private bool CanRefreshTab(PostTabItem item) => item != null;

	private DelegateCommand<PostTabItem>? moveTabToFrontCommand;
	public IDelegateCommand MoveTabToFrontCommand => moveTabToFrontCommand ??= new(MoveTabToFront, CanMoveTabToFront);
	private void MoveTabToFront(PostTabItem item) {
		if (!CanMoveTabToFront(item)) {
			return;
		}

		HandleTabStripDrop([item], 0, forceUngroup: item.Group != null && Tabs.FirstOrDefault()?.Group != item.Group);
		if (!IsTabsManageSelecting) {
			TabSelectedIndex = 0;
		}
	}
	private bool CanMoveTabToFront(PostTabItem item) => item != null && Tabs.IndexOf(item) > 0;

	private DelegateCommand<PostTabItem>? selectTabCardCommand;
	public IDelegateCommand SelectTabCardCommand => selectTabCardCommand ??= new(SelectTabCard, CanSelectTabCard);
	private void SelectTabCard(PostTabItem item) {
		if (!CanSelectTabCard(item)) {
			return;
		}

		IsTabsManageSelecting = true;
		item.IsManageSelected = true;
		tabSelectionAnchor = item;
		NotifyTabOverviewChanged();
	}
	private bool CanSelectTabCard(PostTabItem item) => item != null;

	private DelegateCommand<PostTabItem>? openTabCardCommand;
	public IDelegateCommand OpenTabCardCommand => openTabCardCommand ??= new(OpenTabCard, CanOpenTabCard);
	private void OpenTabCard(PostTabItem item) {
		if (!CanOpenTabCard(item)) {
			return;
		}

		int index = Tabs.IndexOf(item);
		if (index < 0) {
			return;
		}

		TabSelectedIndex = index;
		IsTabsManageSelecting = false;
		ShowTabsManage = false;
	}
	private bool CanOpenTabCard(PostTabItem item) => item != null && Tabs.Contains(item);

	private DelegateCommand? selectAllTabsCommand;
	public IDelegateCommand SelectAllTabsCommand => selectAllTabsCommand ??= new(SelectAllTabs, CanSelectAllTabs);
	private void SelectAllTabs() {
		if (!CanSelectAllTabs()) {
			return;
		}

		IsTabsManageSelecting = true;
		foreach (PostTabItem tab in Tabs) {
			tab.IsManageSelected = true;
		}

		tabSelectionAnchor = Tabs.FirstOrDefault();
		NotifyTabOverviewChanged();
	}
	private bool CanSelectAllTabs() => Tabs.Any(tab => !tab.IsManageSelected);

	private DelegateCommand? deselectAllTabsCommand;
	public IDelegateCommand DeselectAllTabsCommand => deselectAllTabsCommand ??= new(DeselectAllTabs, CanDeselectAllTabs);
	private void DeselectAllTabs() {
		if (!CanDeselectAllTabs()) {
			return;
		}

		foreach (PostTabItem tab in Tabs) {
			tab.IsManageSelected = false;
		}

		tabSelectionAnchor = null;
		NotifyTabOverviewChanged();
	}
	private bool CanDeselectAllTabs() => Tabs.Any(tab => tab.IsManageSelected);

	private DelegateCommand? closeSelectedTabsCommand;
	public IDelegateCommand CloseSelectedTabsCommand => closeSelectedTabsCommand ??= new(CloseSelectedTabs, CanCloseSelectedTabs);
	private void CloseSelectedTabs() {
		if (!CanCloseSelectedTabs()) {
			return;
		}

		RequestCloseTabs([.. Tabs.Where(tab => tab.IsManageSelected)]);
	}
	private bool CanCloseSelectedTabs() => Tabs.Any(tab => tab.IsManageSelected);

	private void NotifyTabOverviewChanged() {
		RaisePropertyChanged(() => TabsOverviewTitle);
		RaisePropertyChanged(() => IsTabOverviewVisible);
		selectAllTabsCommand?.RaiseCanExecuteChanged();
		deselectAllTabsCommand?.RaiseCanExecuteChanged();
		closeSelectedTabsCommand?.RaiseCanExecuteChanged();
	}


	private DelegateCommand<PostTabItem>? appendSearchCommand;
	public IDelegateCommand AppendSearchCommand => appendSearchCommand ??= new(AppendSearch, CanAppendSearch);
	private void AppendSearch(PostTabItem item) {
		if (!CanAppendSearch(item)) {
			return;
		}

		ShowSearchPanel();
		if (DockPanelManager.ShowSingle<SearchPanelItem>().Content.DataContext is SearchPanelViewModel searchPanel) {
			searchPanel.Prefill(item.Tags);
		}
	}
	private bool CanAppendSearch(PostTabItem item) => item is { Kind: PostTabKind.Search };

	private DelegateCommand<PostTabItem>? editTagsCommand;
	public IDelegateCommand EditTagsCommand => editTagsCommand ??= new(EditTags, CanEditTags);
	private void EditTags(PostTabItem item) {
		if (!CanEditTags(item)) {
			return;
		}

		SearchPopupService.Object.Hide();
		EditTabTagsRequested?.Invoke(item);
	}
	private bool CanEditTags(PostTabItem item) => item is { Kind: PostTabKind.Search };

	public bool OpenEditTagsForActiveTab() {
		if (IsEditTabTagsPopupOpen) {
			CloseEditTabTagsPopup();
			return true;
		}

		if (TabSelectedIndex < 0 || TabSelectedIndex >= Tabs.Count) {
			return false;
		}

		PostTabItem activeTab = Tabs[TabSelectedIndex];
		if (!CanEditTags(activeTab)) {
			ShowToast(YiffBrowser.BaseFramework.Localization.LocalizationService.Instance.GetString(YiffBrowser.Strings.LocKeys.E621_Tabs_EditTagsUnsupportedToast));
			return true;
		}

		EditTags(activeTab);
		return true;
	}

	private DelegateCommand<PostTabItem>? copyTabTagsCommand;
	public IDelegateCommand CopyTabTagsCommand => copyTabTagsCommand ??= new(CopyTabTags, CanCopyTabTags);
	private void CopyTabTags(PostTabItem item) {
		if (!CanCopyTabTags(item)) {
			return;
		}

		List<PostTabItem> targets = IsTabsManageSelecting && item.IsManageSelected
			? Tabs.Where(tab => tab.IsManageSelected).ToList()
			: ResolveTabBarTargets(item);

		string[] lines = targets
			.Select(GetCopyableTabTags)
			.Where(text => text.IsNotBlank())
			.ToArray();

		if (lines.Length > 0) {
			string.Join(Environment.NewLine, lines).CopyToClipboard();
		}
	}
	private bool CanCopyTabTags(PostTabItem item) => item != null && GetCopyableTabTags(item).IsNotBlank();

	private static string GetCopyableTabTags(PostTabItem item) => item.Kind switch {
		PostTabKind.Pool when item.PoolId is int poolId => $"pool:{poolId}",
		PostTabKind.Set when item.SetId is int setId => $"set:{setId}",
		_ => string.Join(" ", (item.Tags ?? []).Select(t => t.Trim()).Where(t => t.Length > 0)),
	};

	private DelegateCommand? newTabCommand;
	public IDelegateCommand NewTabCommand => newTabCommand ??= new(NewTab);
	private void NewTab() {
		PostTabItem item = CreateTabItem([]);
		Tabs.Add(item);
		if (!string.IsNullOrEmpty(TabOverviewFilterText)) {
			TabOverviewFilterText = string.Empty;
		}
		if (ShowTabsManage) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}
		TabSelectedIndex = Tabs.Count - 1;
	}

	private DelegateCommand? pasteQuickOpenCommand;
	public IDelegateCommand PasteQuickOpenCommand => pasteQuickOpenCommand ??= new(PasteQuickOpen);
	private void PasteQuickOpen() => PasteQuickOpenHelper.ExecuteFromClipboard(this);

	private DelegateCommand<PostTabItem>? addTabToBookmarksCommand;
	public IDelegateCommand AddTabToBookmarksCommand => addTabToBookmarksCommand ??= new(AddTabToBookmarks, CanAddTabToBookmarks);
	private void AddTabToBookmarks(PostTabItem item) {
		if (!CanAddTabToBookmarks(item)) {
			return;
		}

		if (IsTabsManageSelecting && item.IsManageSelected) {
			foreach (PostTabItem tab in Tabs.Where(tab => tab.IsManageSelected && CanAddTabToBookmarks(tab)).ToList()) {
				AddBookmarkFromTab(tab, SelectedBookmark);
			}

			return;
		}

		AddBookmarkFromTab(item, SelectedBookmark);
	}
	private bool CanAddTabToBookmarks(PostTabItem item) => item is { Kind: PostTabKind.Search };

	private DelegateCommand<PostTabItem>? promptCloseTabCommand;
	public IDelegateCommand PromptCloseTabCommand => promptCloseTabCommand ??= new(PromptCloseTab, CanCloseTab);
	private void PromptCloseTab(PostTabItem item) {
		if (!CanCloseTab(item)) {
			return;
		}

		RequestCloseTabs(ResolveTabBarTargets(item), confirmSingle: true);
	}

	private DelegateCommand<PostTabItem>? closeTabCommand;
	public ICommand CloseTabCommand => closeTabCommand ??= new DelegateCommand<PostTabItem>(CloseTab, CanCloseTab);
	private void CloseTab(PostTabItem item) {
		if (!CanCloseTab(item)) {
			return;
		}

		if (IsTabsManageSelecting && item.IsManageSelected) {
			RequestCloseTabs([.. Tabs.Where(tab => tab.IsManageSelected)]);
			return;
		}

		RequestCloseTabs([item]);
	}
	private bool CanCloseTab(PostTabItem item) => item != null;

	private DelegateCommand<PostTabItem>? closeAllTabsCommand;
	public IDelegateCommand CloseAllTabsCommand => closeAllTabsCommand ??= new(CloseAllTabs, CanCloseAllTabs);
	private void CloseAllTabs(PostTabItem? item) {
		if (CanCloseAllTabs(item)) {
			RequestCloseTabs([.. Tabs], confirmSingle: true);
		}
	}
	private bool CanCloseAllTabs(PostTabItem? item) => Tabs.Count > 0;

	private DelegateCommand<PostTabItem>? closeAllBeforeTabsCommand;
	public IDelegateCommand CloseAllBeforeTabsCommand => closeAllBeforeTabsCommand ??= new(CloseAllBeforeTabs, CanCloseAllBeforeTabs);
	private void CloseAllBeforeTabs(PostTabItem item) {
		if (CanCloseAllBeforeTabs(item)) {
			int index = Tabs.IndexOf(item);
			RequestCloseTabs([.. Tabs.Take(index)], confirmSingle: true);
		}
	}
	private bool CanCloseAllBeforeTabs(PostTabItem item) => item != null && Tabs.IndexOf(item) > 0;

	private DelegateCommand<PostTabItem>? closeAllAfterTabsCommand;
	public IDelegateCommand CloseAllAfterTabsCommand => closeAllAfterTabsCommand ??= new(CloseAllAfterTabs, CanCloseAllAfterTabs);
	private void CloseAllAfterTabs(PostTabItem item) {
		if (CanCloseAllAfterTabs(item)) {
			int index = Tabs.IndexOf(item);
			RequestCloseTabs([.. Tabs.Skip(index + 1)], confirmSingle: true);
		}
	}
	private bool CanCloseAllAfterTabs(PostTabItem item) => item != null && Tabs.IndexOf(item) >= 0 && Tabs.IndexOf(item) < Tabs.Count - 1;

	private DelegateCommand<PostTabItem>? closeAllOtherTabsCommand;
	public IDelegateCommand CloseAllOtherTabsCommand => closeAllOtherTabsCommand ??= new(CloseAllOtherTabs, CanCloseAllOtherTabs);
	private void CloseAllOtherTabs(PostTabItem item) {
		if (!CanCloseAllOtherTabs(item)) {
			return;
		}

		HashSet<PostTabItem> keep = [.. ResolveTabBarTargets(item)];
		RequestCloseTabs([.. Tabs.Where(x => !keep.Contains(x))], confirmSingle: true);
	}
	private bool CanCloseAllOtherTabs(PostTabItem item) => item != null && Tabs.Contains(item) && Tabs.Count > ResolveTabBarTargets(item).Count;

	private List<PostTabItem>? pendingCloseTabs;

	public bool IsCloseTabsConfirmOpen {
		get => GetProperty(() => IsCloseTabsConfirmOpen);
		set {
			bool wasOpen = GetProperty(() => IsCloseTabsConfirmOpen);
			SetProperty(() => IsCloseTabsConfirmOpen, value);
			if (wasOpen && !value) {
				pendingCloseTabs = null;
				CloseTabsConfirmStaysOpen = false;
			}
		}
	}

	public bool CloseTabsConfirmStaysOpen {
		get => GetProperty(() => CloseTabsConfirmStaysOpen);
		private set => SetProperty(() => CloseTabsConfirmStaysOpen, value);
	}

	public string CloseTabsConfirmTitle {
		get => GetProperty(() => CloseTabsConfirmTitle);
		private set => SetProperty(() => CloseTabsConfirmTitle, value);
	}

	public string CloseTabsConfirmDetail {
		get => GetProperty(() => CloseTabsConfirmDetail);
		private set => SetProperty(() => CloseTabsConfirmDetail, value);
	}

	private void RequestCloseTabs(IReadOnlyList<PostTabItem> tabs, bool confirmSingle = false) {
		List<PostTabItem> items = tabs.Where(tab => tab != null && Tabs.Contains(tab)).Distinct().ToList();
		if (items.Count == 0) {
			return;
		}

		if (items.Count == 1 && !confirmSingle) {
			pendingCloseTabs = null;
			IsCloseTabsConfirmOpen = false;
			CloseTabs(items);
			return;
		}

		pendingCloseTabs = items;
		if (items.Count == 1) {
			CloseTabsConfirmTitle = LocalizationService.Instance.GetString(LocKeys.E621_Tabs_ConfirmCloseSingle);
			CloseTabsConfirmDetail = items[0].Title;
		} else {
			CloseTabsConfirmTitle = LocalizationService.Instance.Format(LocKeys.E621_Tabs_ConfirmCloseMultiple, items.Count);
			int shown = Math.Min(3, items.Count);
			string names = string.Join(", ", items.Take(shown).Select(tab => tab.Title));
			int extra = items.Count - shown;
			CloseTabsConfirmDetail = extra > 0 ? $"{names} +{extra}" : names;
		}

		confirmCloseTabsCommand?.RaiseCanExecuteChanged();

		DispatcherService.Dispatcher.BeginInvoke(() => {
			if (pendingCloseTabs == null) {
				return;
			}

			CloseTabsConfirmStaysOpen = true;
			IsCloseTabsConfirmOpen = true;
			DispatcherService.Dispatcher.BeginInvoke(() => {
				if (IsCloseTabsConfirmOpen) {
					CloseTabsConfirmStaysOpen = false;
				}
			}, DispatcherPriority.Input);
		}, DispatcherPriority.ApplicationIdle);
	}

	private DelegateCommand? confirmCloseTabsCommand;
	public IDelegateCommand ConfirmCloseTabsCommand => confirmCloseTabsCommand ??= new(ConfirmCloseTabs, CanConfirmCloseTabs);
	private void ConfirmCloseTabs() {
		List<PostTabItem>? tabs = pendingCloseTabs?.Where(Tabs.Contains).ToList();
		IsCloseTabsConfirmOpen = false;
		if (tabs is { Count: > 0 }) {
			CloseTabs(tabs);
		}
	}
	private bool CanConfirmCloseTabs() => pendingCloseTabs is { Count: > 0 };

	private DelegateCommand? cancelCloseTabsConfirmCommand;
	public IDelegateCommand CancelCloseTabsConfirmCommand => cancelCloseTabsConfirmCommand ??= new(() => IsCloseTabsConfirmOpen = false);

	private void CloseTabs(IReadOnlyList<PostTabItem> tabs) {
		if (tabs.Count == 0) {
			return;
		}

		HashSet<PostTabItem> closing = [.. tabs];
		PostTabItem? next = tabActivationHistory.ChooseAfterClose(Tabs, GetSelectedTab(), closing);

		suppressTabHistory = true;
		try {
			ClosedTabBatch batch = new();
			foreach (PostTabItem tab in tabs) {
				batch.Tabs.Add(new ClosedTabRecord(tab));
				Tabs.Remove(tab);
				tab.Dispose();
			}

			recentClosedBatches.Insert(0, batch);
			TrimStoredClosedBatches();
			NotifyClosedTabsChanged(persist: true);
			if (tabSelectionAnchor != null && !Tabs.Contains(tabSelectionAnchor)) {
				tabSelectionAnchor = null;
			}

			tabActivationHistory.Forget(closing);
			selectedTabBarItems.RemoveAll(closing.Contains);
			NotifyTabBarSelectionChanged();

			if (Tabs.Count == 0) {
				TabSelectedIndex = -1;
				return;
			}

			if (next != null) {
				int index = Tabs.IndexOf(next);
				if (index >= 0) {
					TabSelectedIndex = index;
				}
			}
		} finally {
			suppressTabHistory = false;
		}
	}

	private DelegateCommand? viewAllClosedTabsCommand;
	public IDelegateCommand ViewAllClosedTabsCommand => viewAllClosedTabsCommand ??= new(ViewAllClosedTabs);
	private void ViewAllClosedTabs() => ShowClosedTabsPanel();

	private DelegateCommand<ClosedTabBatch>? restoreClosedBatchCommand;
	public IDelegateCommand RestoreClosedBatchCommand => restoreClosedBatchCommand ??= new(RestoreClosedBatch, CanRestoreClosedBatch);
	private void RestoreClosedBatch(ClosedTabBatch batch) {
		if (!CanRestoreClosedBatch(batch)) {
			return;
		}

		PostTabItem? lastRestored = null;
		foreach (ClosedTabRecord record in batch.Tabs) {
			lastRestored = RestoreSingleClosedRecord(record);
		}

		if (lastRestored != null) {
			int idx = Tabs.IndexOf(lastRestored);
			if (idx >= 0) {
				TabSelectedIndex = idx;
			}
		}
		recentClosedBatches.Remove(batch);
		NotifyClosedTabsChanged(persist: true);
	}
	private bool CanRestoreClosedBatch(ClosedTabBatch batch) => batch?.Tabs.Count > 0;

	private DelegateCommand<ClosedTabRecord>? restoreClosedTabCommand;
	public IDelegateCommand RestoreClosedTabCommand => restoreClosedTabCommand ??= new(RestoreClosedTab, CanRestoreClosedTab);
	private void RestoreClosedTab(ClosedTabRecord record) {
		if (!CanRestoreClosedTab(record)) {
			return;
		}

		PostTabItem restored = RestoreSingleClosedRecord(record);
		int idx = Tabs.IndexOf(restored);
		if (idx >= 0) {
			TabSelectedIndex = idx;
		}

		ClosedTabBatch? owningBatch = recentClosedBatches.FirstOrDefault(b => b.Tabs.Contains(record));
		if (owningBatch != null) {
			owningBatch.Tabs.Remove(record);
			if (owningBatch.Tabs.Count == 0) {
				recentClosedBatches.Remove(owningBatch);
			}
		}

		NotifyClosedTabsChanged(persist: true);
	}

	private PostTabItem RestoreSingleClosedRecord(ClosedTabRecord record) {
		PostTabItem restored = CreateTabFromRecord(record);
		TabGroupItem? existingGroup = !string.IsNullOrWhiteSpace(record.GroupId)
			? TabGroups.FirstOrDefault(g => string.Equals(g.Id, record.GroupId, StringComparison.Ordinal))
			: null;
		if (existingGroup != null) {
			PostTabItem? lastInGroup = Tabs.LastOrDefault(t => ReferenceEquals(t.Group, existingGroup));
			restored.Group = existingGroup;
			if (lastInGroup != null) {
				int insertAt = Tabs.IndexOf(lastInGroup) + 1;
				Tabs.Insert(insertAt, restored);
			} else {
				Tabs.Add(restored);
			}
		} else {
			Tabs.Add(restored);
		}

		return restored;
	}
	private bool CanRestoreClosedTab(ClosedTabRecord record) => record != null;

	private DelegateCommand? restoreClosedTabsCommand;
	public IDelegateCommand RestoreClosedTabsCommand => restoreClosedTabsCommand ??= new(RestoreClosedTabs, CanRestoreClosedTabs);
	private void RestoreClosedTabs() {
		if (CanRestoreClosedTabs()) {
			RestoreClosedBatch(recentClosedBatches[0]);
		}
	}
	private bool CanRestoreClosedTabs() => recentClosedBatches.Count > 0;

	public List<ClosedTabGridRow> GetClosedTabGridRows() => recentClosedBatches.Select(batch => new ClosedTabGridRow(batch)).ToList();

	public int ClearClosedTabs() {
		int cleared = recentClosedBatches.Count;
		if (cleared == 0) {
			return 0;
		}
		recentClosedBatches.Clear();
		NotifyClosedTabsChanged(persist: true);
		return cleared;
	}

	private void NotifyClosedTabsChanged(bool persist) {
		RebuildRecentClosedMenu();
		if (persist) {
			ScheduleClosedTabsSave();
		}

		RecentClosedTabsChanged?.Invoke(this, EventArgs.Empty);
	}

	private void RebuildRecentClosedMenu() {
		RecentClosedMenuItems.Clear();

		LocalizationService loc = LocalizationService.Instance;
		RecentClosedMenuItems.Add(new RecentClosedMenuEntry {
			Header = loc.GetString(LocKeys.E621_ClosedTabs_ViewAll),
			Command = ViewAllClosedTabsCommand,
			Icon = IconNameEnum.EyeOpen,
		});
		RecentClosedMenuItems.Add(new RecentClosedMenuEntry { IsSeparator = true });

		foreach (ClosedTabBatch batch in recentClosedBatches.Take(MaxRecentClosedMenuItems)) {
			if (batch.Tabs.Count == 1) {
				ClosedTabRecord only = batch.Tabs[0];
				RecentClosedMenuItems.Add(new RecentClosedMenuEntry {
					Header = only.DisplayText,
					Command = RestoreClosedTabCommand,
					Parameter = only,
					//Icon = IconNameEnum.History_Regular,
				});
				continue;
			}

			// Parent is a submenu title only — WPF does not reliably fire Command on parents with children.
			RecentClosedMenuEntry batchEntry = new() {
				Header = loc.Format(LocKeys.E621_ClosedTabs_BatchCountFormat, batch.Tabs.Count),
				Icon = IconNameEnum.History_Regular,
			};

			batchEntry.Children.Add(new RecentClosedMenuEntry {
				Header = loc.Format(LocKeys.E621_ClosedTabs_RestoreAllFormat, batch.Tabs.Count),
				Command = RestoreClosedBatchCommand,
				Parameter = batch,
				Icon = IconNameEnum.ArrowUndo_Regular,
			});
			batchEntry.Children.Add(new RecentClosedMenuEntry { IsSeparator = true });

			foreach (ClosedTabRecord record in batch.Tabs) {
				batchEntry.Children.Add(new RecentClosedMenuEntry {
					Header = record.DisplayText,
					Command = RestoreClosedTabCommand,
					Parameter = record,
					//Icon = IconNameEnum.History_Regular,
				});
			}

			RecentClosedMenuItems.Add(batchEntry);
		}

		RaisePropertyChanged(() => HasRecentClosedTabs);
		restoreClosedTabsCommand?.RaiseCanExecuteChanged();
	}

	private void TrimStoredClosedBatches() {
		while (recentClosedBatches.Count > MaxStoredClosedBatches) {
			recentClosedBatches.RemoveAt(recentClosedBatches.Count - 1);
		}
	}

	private void LoadClosedTabs() {
		if (ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		recentClosedBatches.Clear();

		ModuleClosedTabsState? saved = appProfileService.Model.ModuleClosedTabs
			.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));
		if (saved?.Batches is { Count: > 0 }) {
			foreach (ClosedTabBatchState batchState in saved.Batches) {
				ClosedTabBatch batch = ClosedTabBatch.FromState(batchState);
				if (batch.Tabs.Count > 0) {
					recentClosedBatches.Add(batch);
				}
			}
		}

		TrimStoredClosedBatches();
		closedTabsLoaded = true;
		NotifyClosedTabsChanged(persist: false);
	}

	private void ScheduleClosedTabsSave() {
		if (!closedTabsLoaded || ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		ModuleClosedTabsState state = new() {
			Module = module,
			Batches = recentClosedBatches.Select(b => b.ToState()).ToList(),
		};

		List<ModuleClosedTabsState> all = appProfileService.Model.ModuleClosedTabs
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();
		all.Add(state);
		appProfileService.Model.ModuleClosedTabs = all;
		appProfileService.ScheduleSave();
	}
}
