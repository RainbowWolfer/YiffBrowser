using DevExpress.Mvvm;
using GongSolutions.Wpf.DragDrop;
using RW.Common.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal partial class E621MainViewModel {
	private CancellationTokenSource? bookmarkCheckCts;

	public bool IsCheckingBookmarkUpdates {
		get => GetProperty(() => IsCheckingBookmarkUpdates);
		private set {
			if (SetProperty(() => IsCheckingBookmarkUpdates, value)) {
				RaisePropertyChanged(() => IsBookmarkCheckIndeterminate);
				checkAllBookmarkUpdatesCommand?.RaiseCanExecuteChanged();
				checkBookmarkNodeUpdatesCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int BookmarkCheckCompletedCount {
		get => GetProperty(() => BookmarkCheckCompletedCount);
		private set => SetProperty(() => BookmarkCheckCompletedCount, value);
	}

	public int BookmarkCheckTotalCount {
		get => GetProperty(() => BookmarkCheckTotalCount);
		private set {
			if (SetProperty(() => BookmarkCheckTotalCount, value)) {
				RaisePropertyChanged(() => BookmarkCheckMaximum);
				RaisePropertyChanged(() => IsBookmarkCheckIndeterminate);
			}
		}
	}

	public int BookmarkCheckMaximum => Math.Max(1, BookmarkCheckTotalCount);
	public bool IsBookmarkCheckIndeterminate => IsCheckingBookmarkUpdates && BookmarkCheckTotalCount <= 0;

	public string BookmarkCheckProgressText {
		get => GetProperty(() => BookmarkCheckProgressText) ?? string.Empty;
		private set => SetProperty(() => BookmarkCheckProgressText, value);
	}

	public bool HasAnyUnreadBookmarks =>
		BookmarkRoots.Any(static r => r.HasUnreadNewPosts);

	public bool HasAnyTrackableBookmarks =>
		BookmarkUpdateTracker.CollectLeafBookmarks(BookmarkRoots).Count > 0;

	private void RaiseBookmarkTrackingUi() {
		RaisePropertyChanged(() => HasAnyUnreadBookmarks);
		RaisePropertyChanged(() => HasAnyTrackableBookmarks);
		checkAllBookmarkUpdatesCommand?.RaiseCanExecuteChanged();
		checkBookmarkNodeUpdatesCommand?.RaiseCanExecuteChanged();
		markAllBookmarksReadCommand?.RaiseCanExecuteChanged();
		markBookmarkNodeReadCommand?.RaiseCanExecuteChanged();
	}

	internal void CancelBookmarkUpdatesCheck() {
		if (bookmarkCheckCts is { } oldCts) {
			bookmarkCheckCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	private DelegateCommand<BookmarkNode?>? newBookmarkFolderCommand;
	public IDelegateCommand NewBookmarkFolderCommand => newBookmarkFolderCommand ??= new(NewBookmarkFolder);
	private void NewBookmarkFolder(BookmarkNode? relative) {
		BookmarkNode? parent;
		if (relative != null) {
			parent = relative.IsFolder ? relative : relative.Parent;
		} else {
			parent = SelectedBookmark?.IsFolder == true ? SelectedBookmark : SelectedBookmark?.Parent;
		}

		ObservableCollection<BookmarkNode> siblings = parent?.Children ?? BookmarkRoots;
		string name = NextUniqueName(siblings, LocalizationService.Instance.GetString(LocKeys.E621_Bookmarks_NewFolder));
		BookmarkNode folder = BookmarkNode.CreateFolder(name, parent);
		siblings.Add(folder);
		SelectedBookmark = folder;
		ScheduleBookmarksSave();
	}

	private DelegateCommand<BookmarkNode?>? deleteBookmarkCommand;
	public IDelegateCommand DeleteBookmarkCommand => deleteBookmarkCommand ??= new(DeleteBookmark, CanDeleteBookmark);
	private void DeleteBookmark(BookmarkNode? node) {
		BookmarkNode? target = node ?? SelectedBookmark;
		if (!CanDeleteBookmark(target) || target is null) {
			return;
		}

		ObservableCollection<BookmarkNode> siblings = target.Parent?.Children ?? BookmarkRoots;
		siblings.Remove(target);
		if (ReferenceEquals(SelectedBookmark, target)) {
			SelectedBookmark = null;
		}

		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
	}
	private bool CanDeleteBookmark(BookmarkNode? node) => (node ?? SelectedBookmark) != null;

	private DelegateCommand<BookmarkNode?>? openBookmarkCommand;
	public IDelegateCommand OpenBookmarkCommand => openBookmarkCommand ??= new(OpenBookmark, CanOpenBookmark);
	private void OpenBookmark(BookmarkNode? node) {
		BookmarkNode? target = node ?? SelectedBookmark;
		if (!CanOpenBookmark(target) || target is null) {
			return;
		}

		bool clearedUnread = false;
		if (target.UnreadNewCount > 0) {
			target.UnreadNewCount = 0;
			clearedUnread = true;
		}

		if (target.IsPoolBookmark && target.PoolId is int poolId and > 0) {
			OpenPoolTab(poolId, activate: true, initialPage: target.Page);
		} else if (target.Tags != null) {
			PostTabItem item = CreateTabItem(target.Tags, target.Page);
			Tabs.Add(item);
			TabSelectedIndex = Tabs.Count - 1;
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}

		if (clearedUnread) {
			RaiseBookmarkTrackingUi();
			ScheduleBookmarksSave();
		}
	}
	private bool CanOpenBookmark(BookmarkNode? node) => (node ?? SelectedBookmark)?.IsBookmark == true;

	private DelegateCommand<BookmarkNode>? beginRenameBookmarkCommand;
	public IDelegateCommand BeginRenameBookmarkCommand => beginRenameBookmarkCommand ??= new(BeginRenameBookmark, CanBeginRenameBookmark);
	private void BeginRenameBookmark(BookmarkNode node) {
		if (!CanBeginRenameBookmark(node)) {
			return;
		}

		SelectedBookmark = node;
		CloseAllBookmarkPopups();
		node.DraftName = node.Name;
		_ = DispatcherService.Dispatcher.BeginInvoke(() => {
			node.IsRenamePopupOpen = true;
		}, DispatcherPriority.Input);
	}
	private bool CanBeginRenameBookmark(BookmarkNode node) => node?.IsFolder == true;

	private DelegateCommand<BookmarkNode>? confirmRenameBookmarkCommand;
	public IDelegateCommand ConfirmRenameBookmarkCommand => confirmRenameBookmarkCommand ??= new(ConfirmRenameBookmark, CanConfirmRenameBookmark);
	private void ConfirmRenameBookmark(BookmarkNode node) {
		if (!CanConfirmRenameBookmark(node)) {
			return;
		}

		node.Name = node.DraftName.Trim();
		node.IsRenamePopupOpen = false;
		ScheduleBookmarksSave();
	}
	private bool CanConfirmRenameBookmark(BookmarkNode node) => node?.IsFolder == true && node.DraftName.IsNotBlank();

	private DelegateCommand<BookmarkNode>? cancelRenameBookmarkCommand;
	public IDelegateCommand CancelRenameBookmarkCommand => cancelRenameBookmarkCommand ??= new(CancelRenameBookmark);
	private void CancelRenameBookmark(BookmarkNode node) => node?.IsRenamePopupOpen = false;

	private DelegateCommand<BookmarkNode>? beginEditBookmarkCommand;
	public IDelegateCommand BeginEditBookmarkCommand => beginEditBookmarkCommand ??= new(BeginEditBookmark, CanBeginEditBookmark);
	private void BeginEditBookmark(BookmarkNode node) {
		if (!CanBeginEditBookmark(node)) {
			return;
		}

		SelectedBookmark = node;
		CloseAllBookmarkPopups();
		node.DraftName = node.Name;
		node.DraftTagsText = node.Tags is { Length: > 0 } ? string.Join(" ", node.Tags) : string.Empty;
		node.DraftPage = node.Page;
		_ = DispatcherService.Dispatcher.BeginInvoke(() => {
			node.IsEditPopupOpen = true;
		}, DispatcherPriority.Input);
	}
	private bool CanBeginEditBookmark(BookmarkNode node) => node?.IsBookmark == true;

	private DelegateCommand<BookmarkNode>? confirmEditBookmarkCommand;
	public IDelegateCommand ConfirmEditBookmarkCommand => confirmEditBookmarkCommand ??= new(ConfirmEditBookmark, CanConfirmEditBookmark);
	private void ConfirmEditBookmark(BookmarkNode node) {
		if (!CanConfirmEditBookmark(node)) {
			return;
		}

		if (node.IsPoolBookmark) {
			string trimmedName = (node.DraftName ?? string.Empty).Trim();
			node.Name = trimmedName.Length > 0 ? trimmedName : $"Pool #{node.PoolId}";
			node.Page = Math.Max(1, node.DraftPage);
		} else {
			string[] tags = (node.DraftTagsText ?? string.Empty)
				.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			bool tagsChanged = !string.Equals(
				BookmarkUpdateTracker.NormalizeSearchKey(node.Tags),
				BookmarkUpdateTracker.NormalizeSearchKey(tags),
				StringComparison.Ordinal);
			node.Tags = tags;
			node.Page = Math.Max(1, node.DraftPage);
			node.Name = tags.Length > 0 ? string.Join(" ", tags) : LocalizationService.Instance.GetString(LocKeys.E621_Bookmarks_BookmarkFallback);
			if (tagsChanged) {
				node.LastSeenMaxPostId = null;
				node.LastSeenPostCount = null;
				node.UnreadNewCount = 0;
			}
		}

		node.IsEditPopupOpen = false;
		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
	}
	private bool CanConfirmEditBookmark(BookmarkNode node) => node?.IsBookmark == true;

	private DelegateCommand<BookmarkNode>? cancelEditBookmarkCommand;
	public IDelegateCommand CancelEditBookmarkCommand => cancelEditBookmarkCommand ??= new(CancelEditBookmark);
	private void CancelEditBookmark(BookmarkNode node) => node?.IsEditPopupOpen = false;

	private void CloseAllBookmarkPopups() {
		foreach (BookmarkNode node in EnumerateBookmarkNodes(BookmarkRoots)) {
			node.IsRenamePopupOpen = false;
			node.IsEditPopupOpen = false;
		}
	}

	private static IEnumerable<BookmarkNode> EnumerateBookmarkNodes(IEnumerable<BookmarkNode> roots) {
		foreach (BookmarkNode node in roots) {
			yield return node;
			foreach (BookmarkNode child in EnumerateBookmarkNodes(node.Children)) {
				yield return child;
			}
		}
	}

	public void AddBookmarkFromTab(PostTabItem tab, BookmarkNode? target) {
		BookmarkNode? folder = ResolveFolderTarget(target);
		ObservableCollection<BookmarkNode> siblings = folder?.Children ?? BookmarkRoots;

		BookmarkNode bookmark;
		if (tab.Kind == PostTabKind.Pool && tab.PoolId is int poolId and > 0) {
			int? initialCount = tab.Pool != null
				? (tab.Pool.PostIDs?.Count ?? tab.Pool.PostCount)
				: null;
			int? initialMaxId = tab.Pool?.PostIDs is { Count: > 0 } ids ? ids.Max() : null;
			bookmark = BookmarkNode.CreatePoolBookmark(
				poolId,
				tab.Pool?.DisplayName,
				page: tab.GetContentPage(),
				lastSeenPostCount: initialCount,
				lastSeenMaxPostId: initialMaxId,
				parent: folder);
		} else if (tab.Kind == PostTabKind.Search) {
			int page = tab.GetContentPage();
			int? initialMaxId = page == 1 && tab.Posts.Count > 0 && BookmarkUpdateTracker.IsTrackableSearch(tab.Tags)
				? tab.Posts.Max(static p => p.ID)
				: null;
			bookmark = BookmarkNode.CreateBookmark(
				tab.Tags,
				page,
				parent: folder,
				lastSeenMaxPostId: initialMaxId);
		} else {
			return;
		}

		siblings.Add(bookmark);
		SelectedBookmark = bookmark;
		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
	}

	public void AddOrFocusPoolBookmark(E621Pool? pool, int? poolIdFallback = null, int page = 1) {
		int poolId = pool?.ID ?? poolIdFallback ?? 0;
		if (poolId <= 0) {
			return;
		}

		LocalizationService loc = LocalizationService.Instance;
		BookmarkNode? existing = EnumerateBookmarkNodes(BookmarkRoots)
			.FirstOrDefault(n => BookmarkUpdateTracker.TryExtractPoolId(n, out int pid) && pid == poolId);

		string displayTitle = pool?.DisplayName is { Length: > 0 } dn ? dn : $"Pool #{poolId}";
		if (existing != null) {
			SelectedBookmark = existing;
			if (pool != null) {
				int count = pool.PostIDs?.Count ?? pool.PostCount;
				int maxId = pool.PostIDs is { Count: > 0 } ids ? ids.Max() : 0;
				if (BookmarkUpdateTracker.ApplyObservedPoolBaseline(BookmarkRoots, poolId, pool.DisplayName, count, maxId)) {
					RaiseBookmarkTrackingUi();
					ScheduleBookmarksSave();
				}
			}
			ShowToast(loc.Format(LocKeys.E621_Bookmarks_PoolAlreadyBookmarkedToast, displayTitle));
			return;
		}

		int? initialCount = pool != null ? (pool.PostIDs?.Count ?? pool.PostCount) : null;
		int? initialMaxId = pool?.PostIDs is { Count: > 0 } poolIds ? poolIds.Max() : null;
		BookmarkNode created = BookmarkNode.CreatePoolBookmark(
			poolId,
			pool?.DisplayName,
			page: Math.Max(1, page),
			lastSeenPostCount: initialCount,
			lastSeenMaxPostId: initialMaxId,
			parent: null);
		BookmarkRoots.Add(created);
		SelectedBookmark = created;
		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
		ShowToast(loc.Format(LocKeys.E621_Bookmarks_BookmarkedToast, created.Name));
	}

	public void AddBookmarkFromTags(string[] tags) {
		string[] clean = [.. tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim())];
		if (clean.Length == 0) {
			return;
		}

		BookmarkNode bookmark = BookmarkNode.CreateBookmark(clean, page: 1, parent: null);
		BookmarkRoots.Add(bookmark);
		SelectedBookmark = bookmark;
		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
		ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Bookmarks_BookmarkedToast, string.Join(' ', clean)));
	}

	internal void RecordTabBaselineForBookmarks(PostTabItem? tab, int loadedPage) {
		if (!bookmarksLoaded || tab == null || BookmarkRoots.Count == 0) {
			return;
		}

		bool changed = false;
		if (tab.Kind == PostTabKind.Pool && tab.PoolId is int poolId and > 0 && tab.Pool != null) {
			int count = tab.Pool.PostIDs?.Count ?? tab.Pool.PostCount;
			int maxId = tab.Pool.PostIDs is { Count: > 0 } ids ? ids.Max() : 0;
			changed = BookmarkUpdateTracker.ApplyObservedPoolBaseline(BookmarkRoots, poolId, tab.Pool.DisplayName, count, maxId);
		} else if (tab.Kind == PostTabKind.Search && loadedPage == 1 && tab.Posts.Count > 0) {
			int maxId = tab.Posts.Max(static p => p.ID);
			changed = BookmarkUpdateTracker.ApplyObservedSearchBaseline(BookmarkRoots, tab.Tags, maxId);
		}

		if (changed) {
			RaiseBookmarkTrackingUi();
			ScheduleBookmarksSave();
		}
	}

	private DelegateCommand? checkAllBookmarkUpdatesCommand;
	public IDelegateCommand CheckAllBookmarkUpdatesCommand => checkAllBookmarkUpdatesCommand ??= new(
		() => _ = RunBookmarkUpdateCheckAsync(BookmarkRoots),
		() => !IsCheckingBookmarkUpdates && HasAnyTrackableBookmarks);

	private DelegateCommand<BookmarkNode?>? checkBookmarkNodeUpdatesCommand;
	public IDelegateCommand CheckBookmarkNodeUpdatesCommand => checkBookmarkNodeUpdatesCommand ??= new(
		node => {
			BookmarkNode? target = node ?? SelectedBookmark;
			if (target != null) {
				_ = RunBookmarkUpdateCheckAsync([target]);
			}
		},
		node => !IsCheckingBookmarkUpdates && (node ?? SelectedBookmark) is { } target && BookmarkUpdateTracker.CollectLeafBookmarks([target]).Count > 0);

	private async Task RunBookmarkUpdateCheckAsync(IEnumerable<BookmarkNode> targets) {
		if (ViewParameter == null || IsCheckingBookmarkUpdates) {
			return;
		}

		IReadOnlyList<BookmarkNode> leaves = BookmarkUpdateTracker.CollectLeafBookmarks(targets);
		if (leaves.Count == 0) {
			return;
		}

		CancelBookmarkUpdatesCheck();
		CancellationTokenSource cts = new();
		bookmarkCheckCts = cts;
		LocalizationService loc = LocalizationService.Instance;
		BookmarkCheckCompletedCount = 0;
		BookmarkCheckTotalCount = 0;
		BookmarkCheckProgressText = loc.GetString(LocKeys.E621_Bookmarks_CheckingStarting);
		IsCheckingBookmarkUpdates = true;

		E621API api = E621API.GetAPI(ViewParameter.ModuleType);
		Progress<BookmarkUpdateCheckProgress> progress = new(p => {
			if (!ReferenceEquals(bookmarkCheckCts, cts)) {
				return;
			}
			BookmarkCheckTotalCount = p.TotalGroups;
			BookmarkCheckCompletedCount = p.CompletedGroups;
			BookmarkCheckProgressText = p.TotalGroups > 0
				? loc.Format(LocKeys.E621_Bookmarks_CheckingProgress, p.CompletedGroups, p.TotalGroups)
				: loc.GetString(LocKeys.E621_Bookmarks_CheckingStarting);
		});

		try {
			BookmarkUpdateCheckSummary summary = await BookmarkUpdateTracker.CheckUpdatesAsync(
				leaves,
				fetchPoolAsync: (poolId, ct) => api.GetPoolAsync(poolId.ToString(System.Globalization.CultureInfo.InvariantCulture), ct),
				fetchSearchPageAsync: (tags, limit, ct) => api.GetPostsByTagsAsync(new E621PostParameters {
					Tags = tags,
					Page = 1,
					PageLimit = limit,
				}, ct),
				maxConcurrency: 2,
				token: cts.Token,
				progress: progress);

			if (cts.Token.IsCancellationRequested) {
				return;
			}

			RaiseBookmarkTrackingUi();
			ScheduleBookmarksSave();

			string toast = summary.UpdatedBookmarksCount > 0
				? loc.Format(LocKeys.E621_Bookmarks_CheckUpdatesFoundToast, summary.TotalNewPosts, summary.UpdatedBookmarksCount)
				: loc.Format(LocKeys.E621_Bookmarks_CheckUpdatesNoneToast, Math.Max(1, summary.CheckedCount));
			ShowToast(toast);
		} catch (OperationCanceledException) {
		} finally {
			if (ReferenceEquals(bookmarkCheckCts, cts)) {
				bookmarkCheckCts = null;
			}
			cts.Dispose();
			IsCheckingBookmarkUpdates = false;
			BookmarkCheckCompletedCount = 0;
			BookmarkCheckTotalCount = 0;
			BookmarkCheckProgressText = string.Empty;
			RaiseBookmarkTrackingUi();
		}
	}

	private DelegateCommand? markAllBookmarksReadCommand;
	public IDelegateCommand MarkAllBookmarksReadCommand => markAllBookmarksReadCommand ??= new(
		() => MarkBookmarksRead(BookmarkRoots),
		() => HasAnyUnreadBookmarks);

	private DelegateCommand<BookmarkNode?>? markBookmarkNodeReadCommand;
	public IDelegateCommand MarkBookmarkNodeReadCommand => markBookmarkNodeReadCommand ??= new(
		node => {
			BookmarkNode? target = node ?? SelectedBookmark;
			if (target != null) {
				MarkBookmarksRead([target]);
			}
		},
		node => (node ?? SelectedBookmark)?.HasUnreadNewPosts == true);

	private void MarkBookmarksRead(IEnumerable<BookmarkNode> targets) {
		bool changed = false;
		foreach (BookmarkNode leaf in BookmarkUpdateTracker.CollectLeafBookmarks(targets)) {
			if (leaf.UnreadNewCount > 0) {
				leaf.UnreadNewCount = 0;
				changed = true;
			}
		}

		if (changed) {
			RaiseBookmarkTrackingUi();
			ScheduleBookmarksSave();
		}
	}

	private List<PostTabItem>? pendingDropTabs;
	private BookmarkNode? pendingDropTarget;

	public bool IsBookmarkDropChoiceOpen {
		get => GetProperty(() => IsBookmarkDropChoiceOpen);
		set {
			bool wasOpen = GetProperty(() => IsBookmarkDropChoiceOpen);
			SetProperty(() => IsBookmarkDropChoiceOpen, value);
			if (wasOpen && !value) {
				pendingDropTabs = null;
				pendingDropTarget = null;
			}
		}
	}

	public IconNameEnum BookmarkDropChoiceIcon {
		get => GetProperty(() => BookmarkDropChoiceIcon);
		private set => SetProperty(() => BookmarkDropChoiceIcon, value);
	}

	public string BookmarkDropChoiceTitle {
		get => GetProperty(() => BookmarkDropChoiceTitle);
		private set => SetProperty(() => BookmarkDropChoiceTitle, value);
	}

	public string BookmarkDropChoiceDetail {
		get => GetProperty(() => BookmarkDropChoiceDetail);
		private set => SetProperty(() => BookmarkDropChoiceDetail, value);
	}

	public string BookmarkDropCloseLabel {
		get => GetProperty(() => BookmarkDropCloseLabel);
		private set => SetProperty(() => BookmarkDropCloseLabel, value);
	}

	public void BeginBookmarkDropChoice(IReadOnlyList<PostTabItem> tabs, BookmarkNode? target) {
		List<PostTabItem> items = tabs.Where(tab => tab != null).ToList();
		if (items.Count == 0) {
			return;
		}

		pendingDropTabs = items;
		pendingDropTarget = target;
		LocalizationService loc = LocalizationService.Instance;
		BookmarkNode? folder = ResolveFolderTarget(target);
		string destination = folder == null || string.IsNullOrWhiteSpace(folder.Name) ? loc.GetString(LocKeys.E621_Bookmarks_Title) : folder.Name;
		BookmarkDropChoiceIcon = folder == null ? IconNameEnum.Bookmark_Regular : IconNameEnum.Folder_Regular;
		BookmarkDropChoiceTitle = loc.Format(LocKeys.E621_Bookmarks_AddToDestination, destination);
		BookmarkDropChoiceDetail = items.Count == 1 ? items[0].Title : loc.Format(LocKeys.E621_Tabs_CountFormat, items.Count);
		BookmarkDropCloseLabel = loc.GetString(items.Count == 1 ? LocKeys.E621_Bookmarks_AddHereAndCloseTab : LocKeys.E621_Bookmarks_AddHereAndCloseTabs);
		addBookmarkDropCommand?.RaiseCanExecuteChanged();
		addBookmarkDropAndCloseCommand?.RaiseCanExecuteChanged();
		addBookmarkDropInNewFolderCommand?.RaiseCanExecuteChanged();

		_ = DispatcherService.Dispatcher.BeginInvoke(() => {
			if (pendingDropTabs == null) {
				return;
			}

			IsBookmarkDropChoiceOpen = true;
		}, DispatcherPriority.ApplicationIdle);
	}

	private DelegateCommand? addBookmarkDropCommand;
	public IDelegateCommand AddBookmarkDropCommand => addBookmarkDropCommand ??= new(() => CompleteBookmarkDrop(closeTabs: false, newFolder: false), CanCompleteBookmarkDrop);

	private DelegateCommand? addBookmarkDropAndCloseCommand;
	public IDelegateCommand AddBookmarkDropAndCloseCommand => addBookmarkDropAndCloseCommand ??= new(() => CompleteBookmarkDrop(closeTabs: true, newFolder: false), CanCompleteBookmarkDrop);

	private DelegateCommand? addBookmarkDropInNewFolderCommand;
	public IDelegateCommand AddBookmarkDropInNewFolderCommand => addBookmarkDropInNewFolderCommand ??= new(() => CompleteBookmarkDrop(closeTabs: false, newFolder: true), CanCompleteBookmarkDrop);

	private DelegateCommand? cancelBookmarkDropChoiceCommand;
	public IDelegateCommand CancelBookmarkDropChoiceCommand => cancelBookmarkDropChoiceCommand ??= new(CancelBookmarkDropChoice);

	private void CancelBookmarkDropChoice() => IsBookmarkDropChoiceOpen = false;

	private bool CanCompleteBookmarkDrop() => pendingDropTabs is { Count: > 0 };

	private void CompleteBookmarkDrop(bool closeTabs, bool newFolder) {
		List<PostTabItem>? tabs = pendingDropTabs?.ToList();
		BookmarkNode? target = pendingDropTarget;
		IsBookmarkDropChoiceOpen = false;
		if (tabs == null || tabs.Count == 0) {
			return;
		}

		if (newFolder) {
			BookmarkNode? parent = ResolveFolderTarget(target);
			ObservableCollection<BookmarkNode> siblings = parent?.Children ?? BookmarkRoots;
			BookmarkNode folder = BookmarkNode.CreateFolder(NextUniqueName(siblings, LocalizationService.Instance.GetString(LocKeys.E621_Bookmarks_NewFolder)), parent);
			siblings.Add(folder);
			target = folder;
		}

		foreach (PostTabItem tab in tabs) {
			AddBookmarkFromTab(tab, target);
		}

		if (newFolder && target != null) {
			SelectedBookmark = target;
		}

		if (closeTabs) {
			CloseTabs([.. tabs.Where(Tabs.Contains)]);
		}
	}

	public void MoveBookmarkNode(BookmarkNode node, BookmarkNode? target, RelativeInsertPosition insertPosition) {
		if (target != null && (ReferenceEquals(node, target) || IsDescendantOf(node, target))) {
			return;
		}

		BookmarkNode? oldParent = node.Parent;
		ObservableCollection<BookmarkNode> oldSiblings = oldParent?.Children ?? BookmarkRoots;
		oldSiblings.Remove(node);

		if (target == null) {
			node.Parent = null;
			BookmarkRoots.Add(node);
		} else if (target.IsFolder && insertPosition.HasFlag(RelativeInsertPosition.TargetItemCenter)) {
			node.Parent = target;
			target.Children.Add(node);
		} else {
			BookmarkNode? parent = target.Parent;
			ObservableCollection<BookmarkNode> siblings = parent?.Children ?? BookmarkRoots;
			node.Parent = parent;
			int index = siblings.IndexOf(target);
			if (index < 0) {
				siblings.Add(node);
			} else if (insertPosition.HasFlag(RelativeInsertPosition.BeforeTargetItem)) {
				siblings.Insert(index, node);
			} else {
				siblings.Insert(Math.Min(index + 1, siblings.Count), node);
			}
		}

		oldParent?.RefreshFolderUnreadRollup();
		node.Parent?.RefreshFolderUnreadRollup();
		RaiseBookmarkTrackingUi();
		ScheduleBookmarksSave();
	}

	private static BookmarkNode? ResolveFolderTarget(BookmarkNode? target) {
		if (target == null) {
			return null;
		}

		return target.IsFolder ? target : target.Parent;
	}

	private static bool IsDescendantOf(BookmarkNode ancestor, BookmarkNode node) {
		BookmarkNode? current = node;
		while (current != null) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}

			current = current.Parent;
		}

		return false;
	}

	private static string NextUniqueName(IEnumerable<BookmarkNode> siblings, string baseName) {
		HashSet<string> names = new(siblings.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
		if (!names.Contains(baseName)) {
			return baseName;
		}

		for (int i = 2; i < 10_000; i++) {
			string candidate = $"{baseName} ({i})";
			if (!names.Contains(candidate)) {
				return candidate;
			}
		}

		return $"{baseName} ({Guid.NewGuid():N})";
	}

	private void LoadBookmarks() {
		if (ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		SelectedBookmark = null;
		BookmarkRoots.Clear();

		ModuleBookmarksState? saved = appProfileService.Model.ModuleBookmarks
			.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));
		if (saved?.Roots is { Count: > 0 }) {
			foreach (BookmarkNodeState root in saved.Roots) {
				BookmarkRoots.Add(BookmarkNode.FromState(root));
			}
		}

		bookmarksLoaded = true;
		RaiseBookmarkTrackingUi();
	}

	private void ScheduleBookmarksSave() {
		if (!bookmarksLoaded || ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		ModuleBookmarksState state = new() {
			Module = module,
			Roots = BookmarkRoots.Select(r => r.ToState()).ToList(),
		};

		List<ModuleBookmarksState> all = appProfileService.Model.ModuleBookmarks
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();
		all.Add(state);
		appProfileService.Model.ModuleBookmarks = all;
		appProfileService.ScheduleSave();
	}
}
