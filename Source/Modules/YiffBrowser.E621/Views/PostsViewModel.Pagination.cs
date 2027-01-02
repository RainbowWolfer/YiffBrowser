using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Utilities.Timers;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	public bool IsLoadingPagination {
		get => GetProperty(() => IsLoadingPagination);
		set => SetProperty(() => IsLoadingPagination, value);
	}

	/// <summary>Known page count, or 0 while unknown (not fetched yet or the count request failed).</summary>
	public int MaxPage {
		get => GetProperty(() => MaxPage);
		set {
			SetProperty(() => MaxPage, value);
			RaiseCursorPaginationBounds();
		}
	}

	public int UncappedMaxPage {
		get => GetProperty(() => UncappedMaxPage);
		internal set {
			if (SetProperty(() => UncappedMaxPage, value)) {
				RaiseCursorPaginationBounds();
			}
		}
	}

	/// <summary>True once the page count was resolved authoritatively (including 0 results).</summary>
	public bool IsMaxPageKnown {
		get => GetProperty(() => IsMaxPageKnown);
		internal set {
			SetProperty(() => IsMaxPageKnown, value);
			RaiseCursorPaginationBounds();
		}
	}

	/// <summary>e621 refuses numbered pages past this.</summary>
	public const int SiteMaxPage = E621API.MaxNumberedPages;
	public static double SiteMaxPageDouble = SiteMaxPage;
	public const int InfiniteScrollBatchPauseThreshold = 15;

	private bool lastPageWasFull;
	private int loadedStartPage = 1;
	private int loadedEndPage = 1;
	private int pendingPageFloor = 1;
	private int continuousAutoAppendedPages;
	private ListPaginationMode activePaginationMode = ListPaginationMode.Paginator;
	private readonly Dictionary<int, int> postPageById = [];
	private readonly Dictionary<int, string> pageCursorsByPage = [];
	private string? infiniteScrollNextCursor;
	private CancellationTokenSource? appendPageCts;

	internal CursorPaginationDirection ActiveCursorDirection =>
		UsesLocalOrderedPagination || TabItem == null
			? CursorPaginationDirection.Unsupported
			: E621API.ClassifyCursorPagination(TabItem.Tags);

	internal bool SupportsCursorPagination => ActiveCursorDirection != CursorPaginationDirection.Unsupported;

	internal int HighestDiscoveredCursorPage => pageCursorsByPage.Count > 0 ? pageCursorsByPage.Keys.Max() : 0;

	internal string? TryGetPageCursor(int page) =>
		page > SiteMaxPage
		&& pageCursorsByPage.TryGetValue(page, out string? cursor)
		&& E621API.IsValidPageCursor(cursor)
			? cursor
			: null;

	internal void SeedPageCursor(int page, string? cursor) {
		if (page <= 1 || !SupportsCursorPagination || !E621API.IsValidPageCursor(cursor)) {
			return;
		}
		pageCursorsByPage[page] = cursor!.Trim().ToLowerInvariant();
		RaiseCursorPaginationBounds();
	}

	internal void SeedInfiniteScrollCursorForTesting(int loadedStart, int loadedEnd, bool wasFull, string? nextCursor) {
		loadedStartPage = Math.Max(1, loadedStart);
		loadedEndPage = Math.Max(loadedStartPage, loadedEnd);
		lastPageWasFull = wasFull;
		infiniteScrollNextCursor = SupportsCursorPagination && E621API.IsValidPageCursor(nextCursor)
			? nextCursor!.Trim().ToLowerInvariant()
			: null;
		RaiseCursorPaginationBounds();
		RaiseInfiniteScrollUi();
	}

	internal int MaxNavigablePage {
		get {
			if (UsesLocalOrderedPagination) {
				return Math.Max(1, MaxPage > 0 ? MaxPage : (IsMaxPageKnown ? 1 : int.MaxValue));
			}

			int numberedMax = MaxPage > 0 ? MaxPage : (IsMaxPageKnown ? 1 : SiteMaxPage);
			if (!SupportsCursorPagination) {
				return numberedMax;
			}

			int discovered = HighestDiscoveredCursorPage;
			if (discovered <= numberedMax) {
				return numberedMax;
			}

			if (IsMaxPageKnown && UncappedMaxPage > 0 && UncappedMaxPage < SiteMaxPage) {
				return numberedMax;
			}

			return discovered;
		}
	}

	public double JumpMaxPageDouble => Math.Max(1, UsesLocalOrderedPagination && MaxPage <= 0 ? SiteMaxPage : MaxNavigablePage);

	private void RaiseCursorPaginationBounds() {
		RaisePropertyChanged(() => PaginationMaxPage);
		RaisePropertyChanged(() => JumpMaxPageDouble);
		RaisePropertyChanged(() => CanGoRight);
		RaisePropertyChanged(() => CanJumpPage);
		RaisePropertyChanged(() => HasMorePagesToAppend);
		RaisePropertyChanged(() => ShowInfiniteScrollFooter);
		RaisePropertyChanged(() => CanClickInfiniteScrollFooter);
		nextPageCommand?.RaiseCanExecuteChanged();
		jumpCommand?.RaiseCanExecuteChanged();
		openNextPageInNewTabCommand?.RaiseCanExecuteChanged();
		openNextPageInBackgroundTabCommand?.RaiseCanExecuteChanged();
		openJumpPageInNewTabCommand?.RaiseCanExecuteChanged();
		openJumpPageInBackgroundTabCommand?.RaiseCanExecuteChanged();
		loadMorePostsCommand?.RaiseCanExecuteChanged();
	}

	public ListPaginationMode PostsPaginationMode =>
		Enum.IsDefined(typeof(ListPaginationMode), appSettingsService.Model.PostsPaginationMode)
			? appSettingsService.Model.PostsPaginationMode
			: ListPaginationMode.Paginator;

	public bool IsPaginatorMode => PostsPaginationMode == ListPaginationMode.Paginator;
	public bool IsInfiniteScrollMode => PostsPaginationMode == ListPaginationMode.InfiniteScroll;

	public int LoadedStartPage => loadedStartPage;
	public int LoadedEndPage => loadedEndPage;

	public string CurrentPageDisplayText =>
		IsInfiniteScrollMode && loadedEndPage > loadedStartPage
			? LocalizationService.Instance.Format(LocKeys.E621_Posts_PageRangeFormat, loadedStartPage, loadedEndPage)
			: CurrentPage.ToString();

	public string DownloadCurrentOrLoadedHeader =>
		LocalizationService.Instance.GetString(
			IsInfiniteScrollMode ? LocKeys.E621_Posts_DownloadLoadedPosts : LocKeys.E621_Posts_DownloadCurrentPage);

	public string DownloadOverlayTitle =>
		DownloadMode == DownloadMode.DownloadCurrentPage && IsInfiniteScrollMode
			? LocalizationService.Instance.GetString(LocKeys.E621_Posts_DownloadLoadedPosts)
			: DownloadMode.GetEnumDisplay();

	public bool IsAppendingPosts {
		get => GetProperty(() => IsAppendingPosts);
		private set {
			if (SetProperty(() => IsAppendingPosts, value)) {
				RaiseInfiniteScrollUi();
			}
		}
	}

	public bool LastAppendFailed {
		get => GetProperty(() => LastAppendFailed);
		private set {
			if (SetProperty(() => LastAppendFailed, value)) {
				RaiseInfiniteScrollUi();
			}
		}
	}

	public bool IsFooterKeyboardFocused {
		get => GetProperty(() => IsFooterKeyboardFocused);
		private set => SetProperty(() => IsFooterKeyboardFocused, value);
	}

	public bool HasMorePagesToAppend {
		get {
			if (Items.Count == 0 && TabItem?.Posts.Count == 0) {
				return false;
			}
			int nextPage = loadedEndPage + 1;
			if (UsesLocalOrderedPagination) {
				return MaxPage > 0 && nextPage <= MaxPage;
			}
			if (!lastPageWasFull) {
				return false;
			}
			if (SupportsCursorPagination && E621API.IsValidPageCursor(infiniteScrollNextCursor)) {
				if (IsMaxPageKnown) {
					int totalPages = UncappedMaxPage > 0 ? UncappedMaxPage : MaxPage;
					if (totalPages < SiteMaxPage) {
						return nextPage <= totalPages;
					}
					return totalPages > 0;
				}
				return true;
			}
			int maxAllowed = MaxPage > 0 ? MaxPage : (IsMaxPageKnown ? 1 : SiteMaxPage);
			return nextPage <= maxAllowed;
		}
	}

	public bool IsInfiniteBatchPaused =>
		IsInfiniteScrollMode
		&& HasMorePagesToAppend
		&& continuousAutoAppendedPages >= InfiniteScrollBatchPauseThreshold;

	public bool ShowInfiniteScrollFooter =>
		IsInfiniteScrollMode
		&& Items.Count > 0
		&& (HasMorePagesToAppend || IsAppendingPosts || LastAppendFailed);

	public bool CanClickInfiniteScrollFooter =>
		ShowInfiniteScrollFooter && !IsAppendingPosts;

	public string InfiniteScrollFooterText {
		get {
			LocalizationService loc = LocalizationService.Instance;
			if (IsAppendingPosts) {
				return loc.GetString(LocKeys.E621_Posts_LoadingMorePosts);
			}
			if (LastAppendFailed) {
				return loc.GetString(LocKeys.E621_Posts_LoadMorePostsFailed);
			}
			if (IsInfiniteBatchPaused) {
				int pagesLoaded = Math.Max(1, loadedEndPage - loadedStartPage + 1);
				return loc.Format(LocKeys.E621_Posts_InfiniteBatchLimitContinue, pagesLoaded);
			}
			return loc.GetString(LocKeys.E621_Posts_LoadMorePosts);
		}
	}

	private AsyncCommand? loadMorePostsCommand;
	public ICommand LoadMorePostsCommand => loadMorePostsCommand ??= new AsyncCommand(
		() => AppendNextPageAsync(manualTrigger: true),
		() => CanClickInfiniteScrollFooter);

	private void RaiseInfiniteScrollUi() {
		RaisePropertyChanged(() => PostsPaginationMode);
		RaisePropertyChanged(() => IsPaginatorMode);
		RaisePropertyChanged(() => IsInfiniteScrollMode);
		RaisePropertyChanged(() => LoadedStartPage);
		RaisePropertyChanged(() => LoadedEndPage);
		RaisePropertyChanged(() => CurrentPageDisplayText);
		RaisePropertyChanged(() => DownloadCurrentOrLoadedHeader);
		RaisePropertyChanged(() => DownloadOverlayTitle);
		RaisePropertyChanged(() => HasMorePagesToAppend);
		RaisePropertyChanged(() => IsInfiniteBatchPaused);
		RaisePropertyChanged(() => ShowInfiniteScrollFooter);
		RaisePropertyChanged(() => CanClickInfiniteScrollFooter);
		RaisePropertyChanged(() => InfiniteScrollFooterText);
		loadMorePostsCommand?.RaiseCanExecuteChanged();
	}

	private bool UsesLocalOrderedPagination => IsPoolTab || IsSetTab || IsCollectionTab;

	/// <summary>
	/// Upper bound for the pagination control. HandyControl clamps <c>PageIndex</c> to it, so an
	/// unknown count must never collapse to 1; allow one page past a full page instead.
	/// </summary>
	public int PaginationMaxPage {
		get {
			if (MaxPage > 0) {
				return SupportsCursorPagination ? Math.Max(MaxPage, MaxNavigablePage) : MaxPage;
			}
			if (IsMaxPageKnown) {
				return 1;
			}
			int highestPage = Math.Max(Math.Max(CurrentPage, loadedEndPage), pendingPageFloor);
			if (SupportsCursorPagination) {
				highestPage = Math.Max(highestPage, HighestDiscoveredCursorPage);
			}
			int cap = SupportsCursorPagination ? Math.Max(SiteMaxPage, HighestDiscoveredCursorPage) : SiteMaxPage;
			return Math.Clamp(highestPage + (lastPageWasFull ? 1 : 0), 1, cap);
		}
	}

	public int CurrentPage {
		get => GetProperty(() => CurrentPage);
		set {
			int upperBound = UsesLocalOrderedPagination
				? Math.Max(1, MaxPage > 0 ? MaxPage : int.MaxValue)
				: (SupportsCursorPagination ? Math.Max(SiteMaxPage, HighestDiscoveredCursorPage) : SiteMaxPage);
			int clamped = NumberHelper.Clamp(value, 1, upperBound);
			int previous = GetProperty(() => CurrentPage);
			pendingPageFloor = clamped;
			RaisePropertyChanged(() => PaginationMaxPage);
			RaisePropertyChanged(() => JumpMaxPageDouble);
			SetProperty(() => CurrentPage, clamped);
			RaisePropertyChanged(() => CurrentPageDisplayText);
			RaisePropertyChanged(() => CanGoLeft);
			RaisePropertyChanged(() => CanGoRight);
			previousPageCommand?.RaiseCanExecuteChanged();
			nextPageCommand?.RaiseCanExecuteChanged();
			RaisePropertyChanged(() => PageStatsPopupTitle);
			RaisePropertyChanged(() => PreviousPageNewTabHeader);
			RaisePropertyChanged(() => PreviousPageBackgroundTabHeader);
			RaisePropertyChanged(() => CurrentPageNewTabHeader);
			RaisePropertyChanged(() => CurrentPageBackgroundTabHeader);
			RaisePropertyChanged(() => NextPageNewTabHeader);
			RaisePropertyChanged(() => NextPageBackgroundTabHeader);
			RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
			openPreviousPageInNewTabCommand?.RaiseCanExecuteChanged();
			openPreviousPageInBackgroundTabCommand?.RaiseCanExecuteChanged();
			openNextPageInNewTabCommand?.RaiseCanExecuteChanged();
			openNextPageInBackgroundTabCommand?.RaiseCanExecuteChanged();
			TabItem?.CurrentPage = clamped;

			if (previous != clamped && TabItem != null) {
				TabItem.ParentViewModel.ScheduleSessionSave();
			}
		}
	}

	public bool CanGoLeft => CurrentPage > 1;

	public bool CanGoRight => CurrentPage < MaxNavigablePage;

	public string PreviousPageNewTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInNewTab, Math.Max(1, CurrentPage - 1));
	public string PreviousPageBackgroundTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, Math.Max(1, CurrentPage - 1));
	public string CurrentPageNewTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInNewTab, CurrentPage);
	public string CurrentPageBackgroundTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, CurrentPage);
	public string NextPageNewTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInNewTab, CurrentPage + 1);
	public string NextPageBackgroundTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, CurrentPage + 1);
	public string JumpPageNewTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInNewTab, Math.Max(1, PaginationInputPage));
	public string JumpPageBackgroundTabHeader => LocalizationService.Instance.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, Math.Max(1, PaginationInputPage));

	public int PaginationInputPage {
		get => GetProperty(() => PaginationInputPage);
		set {
			SetProperty(() => PaginationInputPage, value);
			RaisePropertyChanged(() => CanJumpPage);
			RaisePropertyChanged(() => JumpPageNewTabHeader);
			RaisePropertyChanged(() => JumpPageBackgroundTabHeader);
			jumpCommand?.RaiseCanExecuteChanged();
			openJumpPageInNewTabCommand?.RaiseCanExecuteChanged();
			openJumpPageInBackgroundTabCommand?.RaiseCanExecuteChanged();
		}
	}

	private DelegateCommand? previousPageCommand;
	public ICommand PreviousPageCommand => previousPageCommand ??= new DelegateCommand(PreviousPage, () => CanGoLeft);
	private DelegateCommand? nextPageCommand;
	public ICommand NextPageCommand => nextPageCommand ??= new DelegateCommand(NextPage, () => CanGoRight);

	private DelegateCommand? openPreviousPageInNewTabCommand;
	public IDelegateCommand OpenPreviousPageInNewTabCommand => openPreviousPageInNewTabCommand ??= new(() => OpenPreviousPageInNewTab(true), () => CanGoLeft);
	private DelegateCommand? openPreviousPageInBackgroundTabCommand;
	public IDelegateCommand OpenPreviousPageInBackgroundTabCommand => openPreviousPageInBackgroundTabCommand ??= new(() => OpenPreviousPageInNewTab(false), () => CanGoLeft);

	private DelegateCommand? openCurrentPageInNewTabCommand;
	public IDelegateCommand OpenCurrentPageInNewTabCommand => openCurrentPageInNewTabCommand ??= new(() => OpenCurrentPageInNewTab(true));
	private DelegateCommand? openCurrentPageInBackgroundTabCommand;
	public IDelegateCommand OpenCurrentPageInBackgroundTabCommand => openCurrentPageInBackgroundTabCommand ??= new(() => OpenCurrentPageInNewTab(false));

	private DelegateCommand? openNextPageInNewTabCommand;
	public IDelegateCommand OpenNextPageInNewTabCommand => openNextPageInNewTabCommand ??= new(() => OpenNextPageInNewTab(true), () => CanGoRight);
	private DelegateCommand? openNextPageInBackgroundTabCommand;
	public IDelegateCommand OpenNextPageInBackgroundTabCommand => openNextPageInBackgroundTabCommand ??= new(() => OpenNextPageInNewTab(false), () => CanGoRight);

	private DelegateCommand? openJumpPageInNewTabCommand;
	public IDelegateCommand OpenJumpPageInNewTabCommand => openJumpPageInNewTabCommand ??= new(() => OpenJumpPageInNewTab(true), CanJump);
	private DelegateCommand? openJumpPageInBackgroundTabCommand;
	public IDelegateCommand OpenJumpPageInBackgroundTabCommand => openJumpPageInBackgroundTabCommand ??= new(() => OpenJumpPageInNewTab(false), CanJump);

	public bool CanJumpPage => CanJump();

	internal void OpenPreviousPageInNewTab(bool activate) {
		if (CanGoLeft) {
			OpenSpecificPageInNewTab(CurrentPage - 1, activate);
		}
	}

	internal void OpenCurrentPageInNewTab(bool activate) => OpenSpecificPageInNewTab(CurrentPage, activate);

	internal void OpenNextPageInNewTab(bool activate) {
		if (CanGoRight) {
			OpenSpecificPageInNewTab(CurrentPage + 1, activate);
		}
	}

	internal void OpenJumpPageInNewTab(bool activate) {
		if (CanJump()) {
			OpenSpecificPageInNewTab(PaginationInputPage, activate);
		}
	}

	internal void OpenSpecificPageInNewTab(int page, bool activate) {
		int maxAllowed = MaxNavigablePage;
		if (page < 1 || page > maxAllowed || TabItem == null) {
			return;
		}

		if (PaginationButtonPopupService?.Object is { IsOpen: true } popup && activate) {
			popup.Hide();
		}

		TabItem.ParentViewModel.OpenTabAtPage(TabItem, page, activate);
	}

	private void PreviousPage() {
		if (!CanGoLeft) {
			return;
		}
		CurrentPage -= 1;
		RequestUserRefresh(reloadPageCount: false, resetScroll: true, isSamePageRefresh: false);
	}

	private void NextPage() {
		int maxAllowed = MaxNavigablePage;
		if (CurrentPage >= maxAllowed) {
			return;
		}

		CurrentPage += 1;
		RequestUserRefresh(reloadPageCount: false, resetScroll: true, isSamePageRefresh: false);
	}

	internal void OnNearBottomScrolled() {
		if (!IsInfiniteScrollMode
			|| disposed
			|| IsAppendingPosts
			|| TabItem?.LoadingStatus.ShowLoading == true
			|| LastAppendFailed
			|| IsInfiniteBatchPaused
			|| !HasMorePagesToAppend) {
			return;
		}

		_ = AppendNextPageAsync(manualTrigger: false);
	}

	internal async Task<bool> AppendNextPageAsync(bool manualTrigger = false, bool advanceKeyboardCursorOnComplete = false) {
		if (disposed
			|| !IsInfiniteScrollMode
			|| IsAppendingPosts
			|| TabItem == null
			|| TabItem.LoadingStatus.ShowLoading
			|| !HasMorePagesToAppend) {
			return false;
		}

		if (manualTrigger) {
			continuousAutoAppendedPages = 0;
		} else if (IsInfiniteBatchPaused || LastAppendFailed) {
			return false;
		}

		if (appendPageCts is { } oldCts) {
			appendPageCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		CancellationTokenSource cts = paginationLoadingCts != null
			? CancellationTokenSource.CreateLinkedTokenSource(paginationLoadingCts.Token)
			: new CancellationTokenSource();
		appendPageCts = cts;
		CancellationToken token = cts.Token;

		int nextPage = loadedEndPage + 1;
		int pageLimit = loadedPageLimit > 0 ? loadedPageLimit : ResolvePostsPerPage();
		int previousItemsCount = Items.Count;
		IsAppendingPosts = true;
		LastAppendFailed = false;
		try {
			(E621Post[] posts, int rawFetchedCount, string? usedCursor, string? resolvedNextCursor) =
				await FetchSpecificPagePostsAsync(nextPage, pageLimit, token);
			token.ThrowIfCancellationRequested();

			if (usedCursor != null && nextPage > SiteMaxPage) {
				pageCursorsByPage[nextPage] = usedCursor;
			}

			HashSet<int> existingIds = [.. TabItem.Posts.Select(p => p.ID)];
			int addedCount = 0;
			foreach (E621Post post in posts) {
				if (post.HasNoValidURLs()) {
					continue;
				}
				if (existingIds.Add(post.ID)) {
					postPageById[post.ID] = nextPage;
					TabItem.Posts.Add(post);
					addedCount++;
				}
			}

			loadedEndPage = nextPage;
			if (!manualTrigger) {
				continuousAutoAppendedPages++;
			}

			if (!UsesLocalOrderedPagination) {
				lastPageWasFull = rawFetchedCount >= pageLimit;
				if (SupportsCursorPagination && lastPageWasFull && E621API.IsValidPageCursor(resolvedNextCursor)) {
					infiniteScrollNextCursor = resolvedNextCursor;
					if (nextPage >= SiteMaxPage) {
						pageCursorsByPage[nextPage + 1] = resolvedNextCursor!;
					}
				} else if (!lastPageWasFull) {
					infiniteScrollNextCursor = null;
					int actualFinalPage = rawFetchedCount == 0 ? Math.Max(1, nextPage - 1) : nextPage;
					if (actualFinalPage <= SiteMaxPage && (MaxPage == 0 || actualFinalPage < MaxPage)) {
						MaxPage = actualFinalPage;
					}
					if (UncappedMaxPage == 0 || actualFinalPage < UncappedMaxPage) {
						UncappedMaxPage = actualFinalPage;
					}
					IsMaxPageKnown = true;
				}
			}

			if (addedCount > 0) {
				SyncCardsWithTagLists();
				UpdateMultiSelectingText();
				RaiseSelectionCommandsCanExecuteChanged();
				PostsListBoxService?.Object?.ScheduleRefreshDownloadVisibility();
			}

			IsFooterKeyboardFocused = false;
			RaisePropertyChanged(() => PaginationMaxPage);
			RaiseInfiniteScrollUi();
			TabItem.ParentViewModel.ScheduleSessionSave();

			if (advanceKeyboardCursorOnComplete && Items.Count > previousItemsCount && PostsListBoxService?.Object is { } listBox) {
				_ = ResolveUiDispatcher()?.BeginInvoke(() => {
					if (!disposed && CurrentPost == null) {
						if (!listBox.MoveKeyboardCursor(NavDirection.Down)) {
							listBox.SetKeyboardCursorIndex(previousItemsCount, bringIntoView: true, focusContainer: true);
						}
					}
				}, DispatcherPriority.Loaded);
			}

			return addedCount > 0;
		} catch (OperationCanceledException) {
			return false;
		} catch (Exception ex) {
			Log.Warn(ex, "Failed to append posts page {Page}", nextPage);
			if (!token.IsCancellationRequested) {
				LastAppendFailed = true;
				TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_LoadErrorTitle));
			}
			return false;
		} finally {
			if (ReferenceEquals(appendPageCts, cts)) {
				IsAppendingPosts = false;
				RaiseInfiniteScrollUi();
			}
		}
	}

	private async Task<(E621Post[] Posts, int RawFetchedCount, string? UsedCursor, string? ResolvedNextCursor)> FetchSpecificPagePostsAsync(
		int page,
		int pageLimit,
		CancellationToken token
	) {
		if (TabItem.Kind == PostTabKind.Pool) {
			int[] ids = TabItem.Pool?.PostIDs?.ToArray() ?? [];
			E621Post[] slice = await FetchOrderedIdsSliceAsync(ids, page, pageLimit, token);
			return (slice, slice.Length, null, null);
		}
		if (TabItem.Kind == PostTabKind.Set) {
			int[] ids = TabItem.PostSet?.PostIds?.ToArray() ?? [];
			E621Post[] slice = await FetchOrderedIdsSliceAsync(ids, page, pageLimit, token);
			return (slice, slice.Length, null, null);
		}
		if (TabItem.Kind == PostTabKind.Collection) {
			int[] ids = !string.IsNullOrWhiteSpace(TabItem.CollectionId)
				? (LocalCollectionService.Get(ModuleType).FindById(TabItem.CollectionId)?.PostIds.ToArray() ?? [])
				: TabItem.PinnedPostIds.ToArray();
			using IDisposable priorityScope = YiffBrowser.BaseFramework.Services.NetCode.UseHighPriority(TabItem.Api.GetApiHost());
			E621Post[] slice = await FetchOrderedIdsSliceAsync(ids, page, pageLimit, token);
			return (slice, slice.Length, null, null);
		}
		if (TabItem.Kind == PostTabKind.Downloads) {
			E621Post[] localSlice = await FetchDownloadsLibrarySliceAsync(page, pageLimit, token);
			return (localSlice, localSlice.Length, null, null);
		}
		if (TabItem.Kind == PostTabKind.Subscriptions) {
			E621Post[] subSlice = await FetchSubscriptionsTimelineSliceAsync(page, pageLimit, token);
			return (subSlice, subSlice.Length, null, null);
		}

		string? pageCursor = SupportsCursorPagination && E621API.IsValidPageCursor(infiniteScrollNextCursor)
			? infiniteScrollNextCursor!.Trim().ToLowerInvariant()
			: TryGetPageCursor(page);

		if (page > SiteMaxPage && pageCursor == null) {
			return ([], 0, null, null);
		}

		E621PostParameters parameters = new() {
			Tags = TabItem.Tags,
			Page = page,
			PageCursor = pageCursor,
			PageLimit = pageLimit,
		};
		using IDisposable onlinePriority = YiffBrowser.BaseFramework.Services.NetCode.UseHighPriority(TabItem.Api.GetApiHost());
		E621Post[] posts = await TabItem.Api.GetPostsByTagsAsync(parameters, token);
		return (posts, parameters.RawFetchedCount, pageCursor, parameters.ResolvedNextCursor);
	}

	private async Task<E621Post[]> FetchOrderedIdsSliceAsync(int[] ids, int page, int pageLimit, CancellationToken token) {
		int skip = Math.Max(0, (page - 1) * pageLimit);
		int[] pageIds = ids.Skip(skip).Take(pageLimit).ToArray();
		if (pageIds.Length == 0) {
			await Task.Yield();
			return [];
		}
		return await TabItem.Api.GetPostsByIdsAsync(pageIds, token);
	}

	private DelegateCommand<ValueEventArgs<int>>? pageUpdatedCommand;
	public IDelegateCommand PageUpdatedCommand => pageUpdatedCommand ??= new(PageUpdated);
	private void PageUpdated(ValueEventArgs<int> args) {
		RequestUserRefresh(reloadPageCount: false, resetScroll: true, isSamePageRefresh: false);
		PaginationButtonPopupService?.Object?.Hide();
	}


	private DelegateCommand? paginationButtonPopupLoadedCommand;
	public IDelegateCommand PaginationButtonPopupLoadedCommand => paginationButtonPopupLoadedCommand ??= new(PaginationButtonPopupLoaded);
	private void PaginationButtonPopupLoaded() {
		if (PaginationButtonPopupService?.Object is not { } popup) {
			return;
		}
		if (popup.SourceButton is { IsVisible: false }) {
			return;
		}

		if (popup.Child is FrameworkElement child) {
			// MenuDropAlignment == true means menus align right (drop toward the left of the pointer).
			bool isRightAligned = SystemParameters.MenuDropAlignment;

			popup.HorizontalOffset = 0;

			if (isRightAligned) {
				// Right-handed pen/touch convention: shift popup right to stay centered.
				popup.HorizontalOffset = child.ActualWidth * 0.5;
			} else {
				// Left-handed / standard desktop convention: shift popup left to center under button.
				popup.HorizontalOffset = -child.ActualWidth * 0.5;
			}
		}

	}


	private DelegateCommand? jumpCommand;
	public IDelegateCommand JumpCommand => jumpCommand ??= new(Jump, CanJump);
	private void Jump() {
		if (CanJump()) {
			CurrentPage = PaginationInputPage;
			RequestUserRefresh(reloadPageCount: false, resetScroll: true, isSamePageRefresh: false);
			PaginationButtonPopupService?.Object?.Hide();
		}
	}
	private bool CanJump() => PaginationInputPage >= 1 && PaginationInputPage <= MaxNavigablePage;
}
