using DevExpress.Mvvm;
using RW.Common.WPF.Utilities.Timers;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	private CancellationTokenSource? paginationLoadingCts;
	private readonly PageRequestCooldownGate requestCooldownGate = new(PageRequestCooldownGate.DefaultCooldownMs);
	private DispatcherTimerController? refreshCooldownTimer;
	private DispatcherTimerController? scheduledPageRefreshTimer;
	private (bool ReloadPageCount, bool ResetScroll)? pendingScheduledRefresh;

	public bool IsRefreshCoolingDown {
		get => GetProperty(() => IsRefreshCoolingDown);
		private set {
			if (SetProperty(() => IsRefreshCoolingDown, value)) {
				refreshCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	private DelegateCommand? refreshCommand;
	public ICommand RefreshCommand => refreshCommand ??= new DelegateCommand(
		() => RequestUserRefresh(reloadPageCount: true, resetScroll: true, isSamePageRefresh: true),
		() => !IsRefreshCoolingDown);

	/// <summary>Tags and page limit the current <see cref="MaxPage"/> was fetched for; null when not attempted.</summary>
	private string? pageCountTagsKey;
	private int loadedPageLimit = AppSettingsModel.DefaultPostsPerPage;

	private int ResolvePostsPerPage() => AppSettingsModel.NormalizePostsPerPage(appSettingsService.Model.PostsPerPage);

	private CancellationTokenSource? pageCountCts;

	private void Refresh() => Refresh(reloadPageCount: false, resetScroll: false);

	private void CancelActivePostLoads(bool cancelPageCount = false) {
		if (appendPageCts is { } oldAppendCts) {
			appendPageCts = null;
			oldAppendCts.Cancel();
			oldAppendCts.Dispose();
		}
		if (paginationLoadingCts is { } oldCts) {
			paginationLoadingCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		if (cancelPageCount && pageCountCts is { } oldCountCts) {
			pageCountCts = null;
			oldCountCts.Cancel();
			oldCountCts.Dispose();
			IsLoadingPagination = false;
		}
	}

	private void StartRefreshCooldownIndicator(TimeSpan duration) {
		refreshCooldownTimer?.Dispose();
		refreshCooldownTimer = null;

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (isHeadlessHost || dispatcher == null || duration <= TimeSpan.Zero) {
			IsRefreshCoolingDown = false;
			return;
		}

		IsRefreshCoolingDown = true;
		refreshCooldownTimer = new DispatcherTimerController(
			DispatcherPriority.Normal,
			duration,
			() => {
				refreshCooldownTimer?.Stop();
				IsRefreshCoolingDown = false;
			},
			dispatcher);
		refreshCooldownTimer.Start();
	}

	private void CancelScheduledTrailingRefresh() {
		scheduledPageRefreshTimer?.Dispose();
		scheduledPageRefreshTimer = null;
		pendingScheduledRefresh = null;
	}

	internal void RequestUserRefresh(bool reloadPageCount, bool resetScroll, bool isSamePageRefresh) {
		if (disposed) {
			return;
		}
		if (IsSubscriptionsTab && reloadPageCount && isSamePageRefresh) {
			if (CheckSubscriptionsNowCommand.CanExecute(null)) {
				CheckSubscriptionsNowCommand.Execute(null);
			}
			return;
		}

		PageRequestGateDecision decision = requestCooldownGate.TryAcquire(isSamePageRefresh, out TimeSpan remaining);
		if (decision == PageRequestGateDecision.RejectedByCooldown) {
			return;
		}

		if (decision == PageRequestGateDecision.ExecuteImmediately) {
			CancelScheduledTrailingRefresh();
			StartRefreshCooldownIndicator(remaining);
			ExecuteRefreshCore(reloadPageCount, resetScroll);
			return;
		}

		// Page changed within the 0.5s cooldown window: immediately abort obsolete network loads
		// and coalesce the rapid page flips into a single request at the end of the 0.5s window.
		CancelActivePostLoads(cancelPageCount: reloadPageCount);
		StopMaintenanceAutoRetry();
		IsAppendingPosts = false;
		LastAppendFailed = false;
		IsFooterKeyboardFocused = false;
		continuousAutoAppendedPages = 0;
		activePaginationMode = PostsPaginationMode;
		loadedStartPage = CurrentPage;
		loadedEndPage = CurrentPage;
		TabItem.LoadingStatus.Initialize();
		if (resetScroll) {
			ScrollListToTop(immediateOnly: true);
		}
		RaiseInfiniteScrollUi();
		RaisePageStatsUi();

		bool mergedReloadCount = reloadPageCount || (pendingScheduledRefresh?.ReloadPageCount ?? false);
		bool mergedResetScroll = resetScroll || (pendingScheduledRefresh?.ResetScroll ?? false);
		pendingScheduledRefresh = (mergedReloadCount, mergedResetScroll);

		if (scheduledPageRefreshTimer != null) {
			return;
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (isHeadlessHost || dispatcher == null) {
			pendingScheduledRefresh = null;
			requestCooldownGate.MarkDispatchedNow();
			ExecuteRefreshCore(mergedReloadCount, mergedResetScroll);
			return;
		}

		scheduledPageRefreshTimer = new DispatcherTimerController(
			DispatcherPriority.Normal,
			remaining,
			() => {
				scheduledPageRefreshTimer?.Dispose();
				scheduledPageRefreshTimer = null;
				if (disposed || pendingScheduledRefresh is not { } pending) {
					pendingScheduledRefresh = null;
					return;
				}
				pendingScheduledRefresh = null;
				requestCooldownGate.MarkDispatchedNow();
				StartRefreshCooldownIndicator(TimeSpan.FromMilliseconds(PageRequestCooldownGate.DefaultCooldownMs));
				ExecuteRefreshCore(pending.ReloadPageCount, pending.ResetScroll);
			},
			dispatcher);
		scheduledPageRefreshTimer.Start();
	}

	private async Task LoadPageCountAsync(int pageLimit) {
		if (pageCountCts is { } oldCts) {
			pageCountCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		CancellationTokenSource cts = new();
		pageCountCts = cts;
		string[] tags = TabItem.Tags;

		IsLoadingPagination = true;
		try {
			using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
			E621Paginator? r = await TabItem.Api.GetPaginatorAsync(tags, pageLimit, cts.Token);
			if (!cts.IsCancellationRequested) {
				UncappedMaxPage = r?.UncappedMaxPage ?? 0;
				MaxPage = r?.MaxPage ?? 0;
				IsMaxPageKnown = r?.IsKnown == true;
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Log.Warn(ex, "Failed to load page count");
			if (!cts.IsCancellationRequested) {
				// Unknown count; the next refresh on this search retries.
				IsMaxPageKnown = false;
				pageCountTagsKey = null;
			}
		} finally {
			if (ReferenceEquals(pageCountCts, cts)) {
				IsLoadingPagination = false;
			}
		}
	}

	private void Refresh(bool reloadPageCount, bool resetScroll = false) {
		if (disposed) {
			return;
		}
		CancelScheduledTrailingRefresh();
		requestCooldownGate.MarkDispatchedNow();
		StartRefreshCooldownIndicator(TimeSpan.FromMilliseconds(PageRequestCooldownGate.DefaultCooldownMs));
		ExecuteRefreshCore(reloadPageCount, resetScroll);
	}

	private async void ExecuteRefreshCore(bool reloadPageCount, bool resetScroll = false) {
		if (disposed) {
			return;
		}
		CancelActivePostLoads(cancelPageCount: reloadPageCount);
		CancellationTokenSource cts = new();
		paginationLoadingCts = cts;
		CancellationToken token = cts.Token;
		int requestPage = CurrentPage;

		StopMaintenanceAutoRetry();
		IsAppendingPosts = false;
		LastAppendFailed = false;
		IsFooterKeyboardFocused = false;
		continuousAutoAppendedPages = 0;
		activePaginationMode = PostsPaginationMode;
		loadedStartPage = requestPage;
		loadedEndPage = requestPage;
		TabItem.LoadingStatus.Initialize();
		IsMultiSelecting = false;
		if (resetScroll) {
			ScrollListToTop(immediateOnly: true);
		}

		try {
			foreach (PostCardControl item in Items) {
				item.Dispose();
			}
			Items.Clear();
			TabItem.Posts.Clear();
			VisiblePosts.Clear();
			postPageById.Clear();
			UpdatePageStats();

			int pageLimit = ResolvePostsPerPage();
			if (loadedPageLimit != pageLimit) {
				string? preservedCurrentCursor = TryGetPageCursor(requestPage);
				pageCursorsByPage.Clear();
				if (preservedCurrentCursor != null) {
					pageCursorsByPage[requestPage] = preservedCurrentCursor;
				}
			}
			loadedPageLimit = pageLimit;
			infiniteScrollNextCursor = null;
			E621Post[] posts;

			if (TabItem.Kind == PostTabKind.Pool && TabItem.PoolId is int poolId) {
				using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
				posts = await LoadPoolPageAsync(poolId, pageLimit, forceReload: reloadPageCount, token);
			} else if (TabItem.Kind == PostTabKind.Set && TabItem.SetId is int setId) {
				using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
				posts = await LoadSetPageAsync(setId, pageLimit, forceReload: reloadPageCount, token);
			} else if (TabItem.Kind == PostTabKind.Collection) {
				using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
				posts = await LoadCollectionPageAsync(pageLimit, forceReload: reloadPageCount, token);
			} else if (TabItem.Kind == PostTabKind.Downloads) {
				posts = await LoadDownloadsLibraryPageAsync(pageLimit, token);
			} else if (TabItem.Kind == PostTabKind.Subscriptions) {
				posts = await LoadSubscriptionsTimelinePageAsync(pageLimit, token);
			} else {
				string? requestCursor = TryGetPageCursor(requestPage);
				if (requestPage > SiteMaxPage && requestCursor == null) {
					requestPage = SiteMaxPage;
					CurrentPage = SiteMaxPage;
				}

				E621PostParameters requestParams = new() {
					Tags = TabItem.Tags,
					Page = requestPage,
					PageCursor = requestCursor,
					PageLimit = pageLimit,
				};
				using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
				posts = await TabItem.Api.GetPostsByTagsAsync(requestParams, token);
				if (disposed || token.IsCancellationRequested || !ReferenceEquals(paginationLoadingCts, cts)) {
					return;
				}

				lastPageWasFull = requestParams.RawFetchedCount >= pageLimit;
				if (SupportsCursorPagination) {
					if (E621API.IsValidPageCursor(requestParams.ResolvedNextCursor)) {
						infiniteScrollNextCursor = requestParams.ResolvedNextCursor;
						if (lastPageWasFull && requestPage >= SiteMaxPage) {
							pageCursorsByPage[requestPage + 1] = requestParams.ResolvedNextCursor!;
						}
					} else {
						infiniteScrollNextCursor = null;
					}

					if (requestPage > SiteMaxPage + 1 && E621API.IsValidPageCursor(requestParams.ResolvedPreviousCursor)) {
						pageCursorsByPage.TryAdd(requestPage - 1, requestParams.ResolvedPreviousCursor!);
					}
				} else {
					infiniteScrollNextCursor = null;
				}

				RaiseCursorPaginationBounds();

				// Page count is a separate /posts/count.json call that rarely changes between
				// pages, so it runs once per search + pageLimit pair after the posts.
				string tagsKey = $"{pageLimit}|{string.Join(" ", TabItem.Tags)}";
				if (reloadPageCount || pageCountTagsKey != tagsKey) {
					pageCountTagsKey = tagsKey;
					_ = LoadPageCountAsync(pageLimit);
				}
			}

			if (disposed || token.IsCancellationRequested || !ReferenceEquals(paginationLoadingCts, cts)) {
				return;
			}

			foreach (E621Post post in posts) {
				token.ThrowIfCancellationRequested();
				if (post.HasNoValidURLs()) {
					continue;
				}

				postPageById[post.ID] = requestPage;
				TabItem.Posts.Add(post);
			}

			loadedStartPage = requestPage;
			loadedEndPage = requestPage;
			SyncCardsWithTagLists();

			if (PostsListBoxService?.Object is { } list) {
				list.Items.Refresh();
			}
			DownloadIndexVersion++;
			RaiseCollectionHeader();
			RaiseSelectionCommandsCanExecuteChanged();
			RaiseInfiniteScrollUi();
			RaisePropertyChanged(() => CanGoRight);
			nextPageCommand?.RaiseCanExecuteChanged();
			RaisePropertyChanged(() => IsEmptyResult);
			if (Items.Count == 0) {
				EmptyTip = SearchTipsHelper.GetRandom(EmptyTip);
			}

			TabItem.LoadingStatus.Done();
			TabItem.ParentViewModel?.RecordTabBaselineForBookmarks(TabItem, requestPage);

			bool firstLoad = !hasCompletedInitialLoad;
			hasCompletedInitialLoad = true;
			TabSessionState? restoredSession = firstLoad ? TabItem.RestoredSession : null;
			if (firstLoad) {
				TabItem.RestoredSession = null;
			}

			if (restoredSession?.ListScrollOffset is double scrollOffset and > 0.5) {
				RestoreListScrollOffset(scrollOffset);
			} else if (resetScroll) {
				ScrollListToTop(immediateOnly: false);
			}

			if (restoredSession?.OpenPostDetail is { PostId: > 0 } restoredDetail) {
				await RestoreOpenPostDetailAsync(restoredDetail, token);
			} else if (!autoOpenedSinglePost && TabItem.AutoOpenPostId is int autoId) {
				autoOpenedSinglePost = true;
				E621Post? target = TabItem.Posts.FirstOrDefault(p => p.ID == autoId) ?? TabItem.Posts.FirstOrDefault();
				if (target != null) {
					ViewPostDetailDirect(target);
				}
			}
		} catch (OperationCanceledException) {
			if (!disposed && !token.IsCancellationRequested && ReferenceEquals(paginationLoadingCts, cts)) {
				TabItem.LoadingStatus.Done();
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			if (!disposed && !token.IsCancellationRequested && ReferenceEquals(paginationLoadingCts, cts)) {
				TabItem.LoadingStatus.ErrorClose(ex);
				RaiseMaintenanceProperties();
				if (TabItem.LoadingStatus.IsServerOutage) {
					StartMaintenanceAutoRetry(TabItem.LoadingStatus.RetryAfterSeconds);
				}
			}
		} finally {
			if (ReferenceEquals(paginationLoadingCts, cts)) {
				paginationLoadingCts = null;
			}
			cts.Dispose();
		}
	}

	private void ScrollListToTop(bool immediateOnly) {
		void Reset() {
			if (disposed || PostsListBoxService?.Object is not { } listBox) {
				return;
			}
			listBox.ClearKeyboardCursor();
			if (FindScrollViewer(listBox) is { } sv) {
				LeftHandNavigationHelper.ScrollToTop(sv);
			}
		}

		Reset();
		if (!immediateOnly) {
			DispatcherService?.Dispatcher.BeginInvoke(Reset, DispatcherPriority.Loaded);
		}
	}

	private void RestoreListScrollOffset(double offset) {
		DispatcherService?.Dispatcher.BeginInvoke(() => {
			if (disposed || PostsListBoxService?.Object is not { } listBox) {
				return;
			}
			if (FindScrollViewer(listBox) is { } sv) {
				LeftHandNavigationHelper.SetVerticalOffset(sv, offset);
			}
		}, DispatcherPriority.Loaded);
	}

	private async Task RestoreOpenPostDetailAsync(PostDetailSessionState detailState, CancellationToken token) {
		if (disposed || CurrentPost != null) {
			return;
		}

		E621Post? target = TabItem.Posts.FirstOrDefault(p => p.ID == detailState.PostId);
		if (target == null && IsDownloadsTab) {
			string root = appSettingsService.Model.DownloadFolderPath;
			if (!string.IsNullOrWhiteSpace(root)) {
				DownloadedFileRecord? localRec = DownloadIndexService.GetRecordsSnapshot()
					.FirstOrDefault(r => r.PostId == detailState.PostId);
				if (localRec != null) {
					target = DownloadedPostSnapshotMapper.ToLocalE621Post(localRec, root);
				}
			}
		} else if (target == null) {
			try {
				using IDisposable priorityScope = NetCode.UseHighPriority(TabItem.Api.GetApiHost());
				E621Post[] fetched = await TabItem.Api.GetPostsByIdsAsync([detailState.PostId], token);
				token.ThrowIfCancellationRequested();
				target = fetched.FirstOrDefault(p => p.ID == detailState.PostId && !p.HasNoValidURLs());
			} catch (OperationCanceledException) {
				return;
			} catch (Exception ex) {
				Debug.WriteLine(ex);
				return;
			}
		}

		if (disposed || target == null || CurrentPost != null) {
			return;
		}

		isRestoringDetailSession = true;
		try {
			pendingDetailRestore = detailState;
			detailViewModel?.SetPendingRestoreSession(detailState);
			ViewPostDetailDirect(target);
		} finally {
			isRestoringDetailSession = false;
		}
	}

	private async Task<E621Post[]> LoadPoolPageAsync(int poolId, int pageLimit, bool forceReload, CancellationToken token) {
		E621Pool? pool = TabItem.Pool;
		if (forceReload || pool == null || pool.ID != poolId) {
			pool = await TabItem.Api.GetPoolAsync(poolId.ToString(), token);
			if (pool == null) {
				MaxPage = 1;
				IsMaxPageKnown = true;
				return [];
			}
			TabItem.Pool = pool;
		}

		return await LoadOrderedIdsPageAsync(pool.PostIDs?.ToArray() ?? [], pageLimit, token);
	}

	private async Task<E621Post[]> LoadSetPageAsync(int setId, int pageLimit, bool forceReload, CancellationToken token) {
		E621PostSet? set = TabItem.PostSet;
		if (forceReload || set == null || set.ID != setId) {
			set = await TabItem.Api.GetPostSetAsync(setId, token);
			if (set == null) {
				MaxPage = 1;
				IsMaxPageKnown = true;
				return [];
			}

			TabItem.PostSet = set;
		}

		return await LoadOrderedIdsPageAsync(set.PostIds?.ToArray() ?? [], pageLimit, token);
	}

	private async Task<E621Post[]> LoadCollectionPageAsync(int pageLimit, bool forceReload, CancellationToken token) {
		if (!string.IsNullOrWhiteSpace(TabItem.CollectionId)) {
			LocalCollection? col = LocalCollectionService.Get(ModuleType).FindById(TabItem.CollectionId);
			if (col == null) {
				MaxPage = 1;
				IsMaxPageKnown = true;
				await Task.Yield();
				return [];
			}

			TabItem.Title = col.Name;
			TabItem.CustomTitle = col.Name;
			TabItem.PinnedPostIds.Clear();
			TabItem.PinnedPostIds.AddRange(col.PostIds);
			return await LoadOrderedIdsPageAsync(col.PostIds.ToArray(), pageLimit, token);
		}

		if (!forceReload && TabItem.InitialPosts is { Count: > 0 } initial) {
			TabItem.InitialPosts = null;
			MaxPage = 1;
			IsMaxPageKnown = true;
			await Task.Yield();
			return initial.ToArray();
		}

		return await LoadOrderedIdsPageAsync(TabItem.PinnedPostIds.ToArray(), pageLimit, token);
	}

	private async Task<E621Post[]> LoadOrderedIdsPageAsync(int[] ids, int pageLimit, CancellationToken token) {
		int maxPage = Math.Max(1, (int)Math.Ceiling(ids.Length / (double)pageLimit));
		MaxPage = maxPage;
		IsMaxPageKnown = true;
		if (CurrentPage > maxPage) {
			CurrentPage = maxPage;
		}

		int skip = (CurrentPage - 1) * pageLimit;
		int[] pageIds = ids.Skip(skip).Take(pageLimit).ToArray();
		if (pageIds.Length == 0) {
			await Task.Yield();
			return [];
		}

		return await TabItem.Api.GetPostsByIdsAsync(pageIds, token);
	}
}
