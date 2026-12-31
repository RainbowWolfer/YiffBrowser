using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	public string QuickFilterQuery {
		get => GetProperty(() => QuickFilterQuery) ?? string.Empty;
		set {
			string normalized = value ?? string.Empty;
			if (SetProperty(() => QuickFilterQuery, normalized)) {
				ApplyQuickFilterChanged();
			}
		}
	}

	public PageMediaFilter QuickFilterMedia {
		get => GetProperty(() => QuickFilterMedia);
		set {
			if (SetProperty(() => QuickFilterMedia, value)) {
				ApplyQuickFilterChanged();
			}
		}
	}

	public PageDownloadFilter QuickFilterDownload {
		get => GetProperty(() => QuickFilterDownload);
		set {
			if (SetProperty(() => QuickFilterDownload, value)) {
				ApplyQuickFilterChanged();
			}
		}
	}

	public bool QuickFilterHighlightedOnly {
		get => GetProperty(() => QuickFilterHighlightedOnly);
		set {
			if (SetProperty(() => QuickFilterHighlightedOnly, value)) {
				ApplyQuickFilterChanged();
			}
		}
	}

	public PageQuickSort QuickFilterSort {
		get => GetProperty(() => QuickFilterSort);
		set {
			if (SetProperty(() => QuickFilterSort, value)) {
				ApplyQuickFilterChanged();
			}
		}
	}

	public PageQuickFilterState CurrentQuickFilterState => new(
		QuickFilterQuery,
		QuickFilterMedia,
		QuickFilterDownload,
		QuickFilterHighlightedOnly,
		QuickFilterSort);

	public bool HasActiveQuickFilter => CurrentQuickFilterState.IsActive;
	public bool HasActiveQuickFilterCriteria => CurrentQuickFilterState.HasFilterCriteria;

	public string QuickFilterBadgeText {
		get {
			if (!HasActiveQuickFilter) {
				return string.Empty;
			}
			int total = PageStats.VisibleCount > 0 ? PageStats.VisibleCount : (TabItem?.Posts.Count ?? 0);
			if (HasActiveQuickFilterCriteria && total > 0) {
				return $"{VisiblePosts.Count}/{total}";
			}
			return LocalizationService.Instance.GetString(LocKeys.E621_Posts_QuickFilter_SortedBadge);
		}
	}

	public string QuickFilterSummaryText {
		get {
			int total = TabItem?.Posts.Count ?? 0;
			return LocalizationService.Instance.FormatNamed(
				LocKeys.E621_Posts_QuickFilter_SummaryFormat,
				("shown", VisiblePosts.Count),
				("total", total));
		}
	}

	private DelegateCommand? clearQuickFilterCommand;
	public IDelegateCommand ClearQuickFilterCommand => clearQuickFilterCommand ??= new(ClearQuickFilter, () => HasActiveQuickFilter);

	private void ClearQuickFilter() {
		if (!HasActiveQuickFilter) {
			return;
		}
		bool changed = false;
		changed |= SetProperty(() => QuickFilterQuery, string.Empty);
		changed |= SetProperty(() => QuickFilterMedia, PageMediaFilter.All);
		changed |= SetProperty(() => QuickFilterDownload, PageDownloadFilter.All);
		changed |= SetProperty(() => QuickFilterHighlightedOnly, false);
		changed |= SetProperty(() => QuickFilterSort, PageQuickSort.Default);
		if (changed) {
			ApplyQuickFilterChanged();
		}
	}

	private void ApplyQuickFilterChanged() {
		RaiseQuickFilterUi();
		SyncCardsWithTagLists();
		RaiseQuickFilterUi();
	}

	private void RaiseQuickFilterUi() {
		RaisePropertyChanged(() => HasActiveQuickFilter);
		RaisePropertyChanged(() => HasActiveQuickFilterCriteria);
		RaisePropertyChanged(() => CanReorderCollectionCards);
		RaisePropertyChanged(() => IsQuickFilterEmptyResult);
		RaisePropertyChanged(() => IsEmptyResult);
		RaisePropertyChanged(() => QuickFilterBadgeText);
		RaisePropertyChanged(() => QuickFilterSummaryText);
		clearQuickFilterCommand?.RaiseCanExecuteChanged();
	}

	private TagListsService? tagLists;
	private HiddenPostsService? hiddenPosts;
	private LocalCollectionService? collectionService;
	private UserPostSetsService? userPostSetsService;

	public PageStatsSnapshot PageStats {
		get => GetProperty(() => PageStats) ?? PageStatsSnapshot.Empty;
		private set {
			SetProperty(() => PageStats, value);
			RaisePageStatsUi();
		}
	}

	public bool HasFetchedPagePosts => PageStats.FetchedCount > 0;
	public bool HasPageBlacklistedPosts => PageStats.BlacklistedCount > 0;
	public bool HasPageHighlightedPosts => PageStats.HighlightedCount > 0;
	public bool HasPageManuallyHiddenPosts => PageStats.ManuallyHiddenCount > 0;
	public bool HasPageExemptPosts => PageStats.ExemptCount > 0;
	public bool HasPageDownloadedPosts => PageStats.DownloadedCount > 0;
	public bool HasPageMatchedHighlightRules => PageStats.MatchedHighlights.Count > 0;
	public bool HasPageMatchedBlacklistRules => PageStats.MatchedBlacklistRules.Count > 0;

	public string PageStatsPostsLabel =>
		PageStats.VisibleCount != PageStats.FetchedCount
			? LocalizationService.Instance.Format(LocKeys.E621_Posts_PageStats_CountFractionFormat, PageStats.VisibleCount, PageStats.FetchedCount)
			: PageStats.VisibleCount.ToString();

	public string PageStatsPopupTitle {
		get {
			LocalizationService loc = LocalizationService.Instance;
			if (IsCollectionTab && MaxPage <= 1) {
				return loc.GetString(LocKeys.E621_Posts_PageStats_TitleCollection);
			}
			if (IsInfiniteScrollMode && loadedEndPage > loadedStartPage) {
				return loc.Format(LocKeys.E621_Posts_PageStats_TitleRangeFormat, loadedStartPage, loadedEndPage);
			}
			return loc.Format(LocKeys.E621_Posts_PageStats_TitlePageFormat, CurrentPage);
		}
	}

	public string PageStatsBlacklistedDetailText {
		get {
			if (PageStats.BlacklistedCount <= 0) {
				return "0";
			}
			LocalizationService loc = LocalizationService.Instance;
			return AppSettingsService.Instance.Model.BlacklistDisplayMode == BlacklistDisplayMode.Hide
				? loc.Format(LocKeys.E621_Posts_PageStats_BlacklistedModeHiddenFormat, PageStats.BlacklistedCount)
				: loc.Format(LocKeys.E621_Posts_PageStats_BlacklistedModeCoveredFormat, PageStats.BlacklistedCount);
		}
	}

	private DelegateCommand<HighlightBadge?>? inspectPageHighlightRuleCommand;
	public IDelegateCommand InspectPageHighlightRuleCommand => inspectPageHighlightRuleCommand ??= new(badge => {
		if (badge != null) {
			TabItem?.ParentViewModel.ShowTagsManagementHighlight(badge.GroupId, badge.RuleId);
		}
	}, b => b != null);

	private DelegateCommand? openPageTagsManagementCommand;
	public IDelegateCommand OpenPageTagsManagementCommand => openPageTagsManagementCommand ??= new(() => {
		int targetTab = PageStats.BlacklistedCount > 0
			? 0
			: PageStats.HighlightedCount > 0
				? 1
				: PageStats.ManuallyHiddenCount > 0
					? 2
					: PageStats.ExemptCount > 0
						? 3
						: 0;
		TabItem?.ParentViewModel.ShowTagsManagementTab(targetTab);
	});

	private void RaisePageStatsUi() {
		RaisePropertyChanged(() => HasFetchedPagePosts);
		RaisePropertyChanged(() => HasPageBlacklistedPosts);
		RaisePropertyChanged(() => HasPageHighlightedPosts);
		RaisePropertyChanged(() => HasPageManuallyHiddenPosts);
		RaisePropertyChanged(() => HasPageExemptPosts);
		RaisePropertyChanged(() => HasPageDownloadedPosts);
		RaisePropertyChanged(() => HasPageMatchedHighlightRules);
		RaisePropertyChanged(() => HasPageMatchedBlacklistRules);
		RaisePropertyChanged(() => PageStatsPostsLabel);
		RaisePropertyChanged(() => PageStatsPopupTitle);
		RaisePropertyChanged(() => PageStatsBlacklistedDetailText);
		RaiseQuickFilterUi();
	}

	internal void UpdatePageStats() {
		if (disposed || TabItem?.Posts == null || TabItem.Posts.Count == 0) {
			PageStats = PageStatsSnapshot.Empty;
			return;
		}

		ModuleTagListsState? state = TagListsService.TryGet(ModuleType)?.EnsureLoaded();
		HiddenPostsService? hiddenSvc = IoC.Container != null ? HiddenPostsService.Get(ModuleType) : null;
		ExemptPostsService? exemptSvc = ExemptPostsService.TryGet(ModuleType);
		bool bypassHidden = HiddenPostsService.ShouldBypassHiddenFilter(TabItem.Kind, TabItem.Tags);
		BlacklistDisplayMode mode = AppSettingsService.Instance?.Model.BlacklistDisplayMode ?? BlacklistDisplayMode.Overlay;

		PageStats = PageStatsCalculator.Compute(
			fetchedPosts: TabItem.Posts,
			tagListsState: state,
			blacklistMode: mode,
			bypassHiddenFilter: bypassHidden,
			isManuallyHidden: hiddenSvc != null ? hiddenSvc.IsHidden : null,
			isExempt: exemptSvc != null ? exemptSvc.IsExempt : null,
			isDownloaded: IsPostDownloaded);
	}

	internal void SyncVisiblePostsForHeadless() {
		if (!isHeadlessHost || TabItem?.Posts == null) {
			return;
		}
		TagListsService? lists = TagListsService.TryGet(ModuleType);
		HiddenPostsService? hidden = HiddenPostsService.TryGet(ModuleType);
		bool bypassHidden = HiddenPostsService.ShouldBypassHiddenFilter(TabItem.Kind, TabItem.Tags);
		BlacklistDisplayMode mode = AppSettingsService.Instance?.Model.BlacklistDisplayMode ?? appSettingsService.Model.BlacklistDisplayMode;
		List<E621Post> baseWanted = [];
		Dictionary<int, bool> highlightedById = [];
		foreach (E621Post post in TabItem.Posts) {
			if (!bypassHidden && hidden?.IsHidden(post.ID) == true) {
				continue;
			}
			PostTagAppearance appearance = lists?.Evaluate(post) ?? PostTagAppearance.Empty;
			if (appearance.IsBlacklisted && mode == BlacklistDisplayMode.Hide) {
				continue;
			}
			baseWanted.Add(post);
			highlightedById[post.ID] = appearance.Highlights.Count > 0;
		}
		List<E621Post> wanted = PageQuickFilter.Apply(
			baseWanted,
			static p => p,
			IsPostDownloaded,
			p => highlightedById.TryGetValue(p.ID, out bool h) && h,
			CurrentQuickFilterState);
		SyncObservablePosts(VisiblePosts, wanted);
		UpdatePageStats();
		RaiseQuickFilterUi();
		TagListsVersion++;
	}

	private void SubscribeTagLists() {
		UnsubscribeTagLists();
		UnsubscribeCollections();
		tagLists = TagListsService.TryGet(ModuleType);
		tagLists?.EnsureLoaded();
		if (tagLists != null) {
			tagLists.Changed += OnTagListsChanged;
		}
		hiddenPosts = HiddenPostsService.TryGet(ModuleType);
		if (hiddenPosts != null) {
			hiddenPosts.Changed += OnTagListsChanged;
		}
		viewedHistory = ViewedHistoryService.TryGet(ModuleType);
		viewedHistory?.EnsureLoaded();
		if (viewedHistory != null) {
			viewedHistory.Changed += OnViewedHistoryChanged;
		}
	}

	private ViewedHistoryService? viewedHistory;

	private void UnsubscribeTagLists() {
		tagLists?.Changed -= OnTagListsChanged;
		tagLists = null;
		hiddenPosts?.Changed -= OnTagListsChanged;
		hiddenPosts = null;
		if (viewedHistory != null) {
			viewedHistory.Changed -= OnViewedHistoryChanged;
			viewedHistory = null;
		}
	}

	private void OnViewedHistoryChanged(object? sender, EventArgs e) {
		void Apply() {
			if (!disposed) {
				RefreshViewedBadges();
			}
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply, DispatcherPriority.Background);
		}
	}

	internal bool ShouldShowViewedBadge(E621Post? post) =>
		post != null
		&& post.ID > 0
		&& AppSettingsService.Instance.Model.ShowViewedPostBadge
		&& (viewedHistory ?? ViewedHistoryService.TryGet(ModuleType))?.IsViewed(post.ID) == true;

	private void RefreshViewedBadges() {
		bool show = AppSettingsService.Instance.Model.ShowViewedPostBadge;
		ViewedHistoryService? svc = show ? (viewedHistory ?? ViewedHistoryService.TryGet(ModuleType)) : null;
		foreach (PostCardControl card in Items) {
			card.IsViewed = show && svc?.IsViewed(card.Post.ID) == true;
		}
	}

	private void SubscribeCollections() {
		UnsubscribeCollections();
		collectionService = LocalCollectionService.Get(ModuleType);
		collectionService.EnsureLoaded();
		if (IsLocalCollectionTab) {
			collectionService.Changed += OnLocalCollectionsChanged;
		}
		if (IsSetTab) {
			userPostSetsService = UserPostSetsService.Get(ModuleType);
			userPostSetsService.SetMembershipChanged += OnUserSetMembershipChanged;
		}
	}

	private void UnsubscribeCollections() {
		if (collectionService != null) {
			collectionService.Changed -= OnLocalCollectionsChanged;
			collectionService = null;
		}
		if (userPostSetsService != null) {
			userPostSetsService.SetMembershipChanged -= OnUserSetMembershipChanged;
			userPostSetsService = null;
		}
	}

	private void OnUserSetMembershipChanged(object? sender, PostSetMembershipChangedEventArgs e) {
		if (disposed) {
			return;
		}

		void Sync() {
			if (disposed || !IsSetTab || TabItem == null || TabItem.SetId != e.SetId) {
				return;
			}

			if (e.UpdatedSet != null) {
				TabItem.PostSet = e.UpdatedSet;
				if (!string.Equals(TabItem.Title, e.UpdatedSet.DisplayName, StringComparison.Ordinal)) {
					TabItem.Title = e.UpdatedSet.DisplayName;
				}
			} else if (TabItem.PostSet != null) {
				UserPostSetsService.ApplyLocalPostIdsMutation(TabItem.PostSet, e.PostIds, e.Removed);
			}

			List<int>? setPostIds = TabItem.PostSet?.PostIds;
			if (setPostIds == null || !TryApplyLocalCollectionChangeInPlace(setPostIds)) {
				Refresh(reloadPageCount: true, resetScroll: false);
			}
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Sync();
		} else {
			_ = dispatcher.BeginInvoke(Sync);
		}
	}

	private void OnLocalCollectionsChanged(object? sender, EventArgs e) {
		if (disposed) {
			return;
		}

		void Sync() {
			if (disposed || !IsLocalCollectionTab || TabItem == null || TabItem.CollectionId is not { } colId) {
				return;
			}

			LocalCollection? col = collectionService?.FindById(colId);
			if (col == null) {
				RaiseCollectionHeader();
				return;
			}

			if (!string.Equals(TabItem.Title, col.Name, StringComparison.Ordinal)) {
				TabItem.Title = col.Name;
				TabItem.CustomTitle = col.Name;
			}

			bool idsChanged = !TabItem.PinnedPostIds.SequenceEqual(col.PostIds);
			if (idsChanged) {
				TabItem.PinnedPostIds.Clear();
				TabItem.PinnedPostIds.AddRange(col.PostIds);
				if (!TryApplyLocalCollectionChangeInPlace(col.PostIds)) {
					Refresh(reloadPageCount: false, resetScroll: false);
				}
			} else {
				RaiseCollectionHeader();
			}
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Sync();
		} else {
			_ = dispatcher.BeginInvoke(Sync);
		}
	}

	private bool TryApplyLocalCollectionChangeInPlace(IReadOnlyList<int> updatedPostIds) {
		if (TabItem == null
			|| IsAppendingPosts
			|| paginationLoadingCts != null
			|| loadedStartPage != CurrentPage
			|| loadedEndPage != CurrentPage) {
			return false;
		}

		int pageLimit = ResolvePostsPerPage();
		int newMaxPage = Math.Max(1, (int)Math.Ceiling(updatedPostIds.Count / (double)pageLimit));
		if (CurrentPage > newMaxPage) {
			return false;
		}

		int skip = (CurrentPage - 1) * pageLimit;
		int[] desiredPageIds = updatedPostIds.Skip(skip).Take(pageLimit).ToArray();

		Dictionary<int, E621Post> loadedById = [];
		foreach (E621Post post in TabItem.Posts) {
			loadedById.TryAdd(post.ID, post);
		}

		foreach (int id in desiredPageIds) {
			if (!loadedById.ContainsKey(id)) {
				return false;
			}
		}

		MaxPage = newMaxPage;
		IsMaxPageKnown = true;
		TabItem.Posts.Clear();
		postPageById.Clear();
		foreach (int id in desiredPageIds) {
			E621Post post = loadedById[id];
			postPageById[id] = CurrentPage;
			TabItem.Posts.Add(post);
		}

		SyncCardsWithTagLists();
		RaiseCollectionHeader();
		RaiseSelectionCommandsCanExecuteChanged();
		RaiseInfiniteScrollUi();
		RaisePropertyChanged(() => CanGoRight);
		nextPageCommand?.RaiseCanExecuteChanged();
		RaisePropertyChanged(() => IsEmptyResult);
		TabItem.ParentViewModel.ScheduleSessionSave();
		return true;
	}

	private bool tagListSyncQueued;

	private void OnTagListsChanged(object? sender, EventArgs e) => QueueTagListSync();

	private void QueueTagListSync() {
		if (disposed || tagListSyncQueued) {
			return;
		}

		tagListSyncQueued = true;
		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null) {
			tagListSyncQueued = false;
			SyncCardsWithTagLists();
			return;
		}

		_ = dispatcher.BeginInvoke(() => {
			tagListSyncQueued = false;
			if (!disposed) {
				SyncCardsWithTagLists();
			}
		}, DispatcherPriority.Background);
	}

	internal void SyncCardsWithTagLists() {
		if (disposed || TabItem?.Posts == null) {
			return;
		}

		if (isHeadlessHost) {
			SyncVisiblePostsForHeadless();
			return;
		}

		TagListsService lists = TagListsService.Get(ModuleType);
		HiddenPostsService hidden = HiddenPostsService.Get(ModuleType);
		bool bypassHidden = HiddenPostsService.ShouldBypassHiddenFilter(TabItem.Kind, TabItem.Tags);
		BlacklistDisplayMode mode = AppSettingsService.Instance.Model.BlacklistDisplayMode;
		List<(E621Post Post, PostTagAppearance Appearance)> baseWanted = [];
		foreach (E621Post post in TabItem.Posts) {
			if (!bypassHidden && hidden.IsHidden(post.ID)) {
				continue;
			}
			PostTagAppearance appearance = lists.Evaluate(post);
			if (appearance.IsBlacklisted && mode == BlacklistDisplayMode.Hide) {
				continue;
			}

			baseWanted.Add((post, appearance));
		}

		List<(E621Post Post, PostTagAppearance Appearance)> wanted = PageQuickFilter.Apply(
			baseWanted,
			static pair => pair.Post,
			pair => IsPostDownloaded(pair.Post),
			static pair => pair.Appearance.Highlights.Count > 0,
			CurrentQuickFilterState);

		SyncVisiblePosts(wanted);

		bool sameCards = Items.Count == wanted.Count;
		if (sameCards) {
			for (int i = 0; i < wanted.Count; i++) {
				if (Items[i].Post.ID != wanted[i].Post.ID) {
					sameCards = false;
					break;
				}
			}
		}

		if (sameCards) {
			for (int i = 0; i < wanted.Count; i++) {
				Items[i].ApplyTagLists(wanted[i].Appearance);
			}

			UpdatePageStats();
			RaiseQuickFilterUi();
			TagListsVersion++;
			return;
		}

		HashSet<int> wantedIds = wanted.Select(item => item.Post.ID).ToHashSet();
		for (int i = Items.Count - 1; i >= 0; i--) {
			if (!wantedIds.Contains(Items[i].Post.ID)) {
				Items[i].Dispose();
				Items.RemoveAt(i);
			}
		}

		Dictionary<int, PostCardControl> existing = [];
		foreach (PostCardControl card in Items) {
			existing.TryAdd(card.Post.ID, card);
		}

		for (int i = 0; i < wanted.Count; i++) {
			(E621Post post, PostTagAppearance appearance) = wanted[i];
			if (i < Items.Count && Items[i].Post.ID == post.ID) {
				Items[i].ApplyTagLists(appearance);
				continue;
			}

			if (existing.TryGetValue(post.ID, out PostCardControl? card)) {
				int from = Items.IndexOf(card);
				if (from >= 0 && from != i) {
					Items.Move(from, i);
				}

				card.ApplyTagLists(appearance);
				continue;
			}

			try {
				card = new PostCardControl(this, ViewConfigService, post) {
					IsDownloaded = IsPostDownloaded(post),
					IsViewed = ShouldShowViewedBadge(post),
				};
				card.ApplyTagLists(appearance);
				Items.Insert(i, card);
				existing[post.ID] = card;
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		}

		UpdatePageStats();
		RaiseQuickFilterUi();
		TagListsVersion++;
	}

	private void SyncVisiblePosts(List<(E621Post Post, PostTagAppearance Appearance)> wanted) {
		List<E621Post> wantedPosts = new(wanted.Count);
		foreach ((E621Post post, _) in wanted) {
			wantedPosts.Add(post);
		}
		SyncObservablePosts(VisiblePosts, wantedPosts);
	}

	internal static void SyncObservablePosts(ObservableCollection<E621Post> target, IReadOnlyList<E621Post> wanted) {
		bool same = target.Count == wanted.Count;
		if (same) {
			for (int i = 0; i < wanted.Count; i++) {
				if (target[i].ID != wanted[i].ID) {
					same = false;
					break;
				}
			}
		}
		if (same) {
			return;
		}

		if (wanted.Count == 0) {
			target.Clear();
			return;
		}

		HashSet<int> wantedIds = wanted.Select(post => post.ID).ToHashSet();
		for (int i = target.Count - 1; i >= 0; i--) {
			if (!wantedIds.Contains(target[i].ID)) {
				target.RemoveAt(i);
			}
		}

		Dictionary<int, E621Post> existing = [];
		foreach (E621Post post in target) {
			existing.TryAdd(post.ID, post);
		}

		for (int i = 0; i < wanted.Count; i++) {
			E621Post post = wanted[i];
			if (i < target.Count && target[i].ID == post.ID) {
				continue;
			}
			if (existing.TryGetValue(post.ID, out E621Post? present)) {
				int from = target.IndexOf(present);
				if (from >= 0 && from != i) {
					target.Move(from, i);
				}
				continue;
			}
			target.Insert(i, post);
			existing[post.ID] = post;
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		void Apply() {
			if (disposed) {
				return;
			}

			DownloadConfig?.AppSettingsDownloadFolder = args.Model.DownloadFolderPath;

			DownloadIndexService.EnsureRoot(args.Model.DownloadFolderPath);

			foreach (PostCardControl card in Items) {
				card.GifAutoPlayType = args.Model.GifAutoPlayType;
			}
			RefreshViewedBadges();

			ListPaginationMode newMode = PostsPaginationMode;
			if (activePaginationMode != newMode) {
				activePaginationMode = newMode;
				IsFooterKeyboardFocused = false;
				LastAppendFailed = false;
				if (appendPageCts is { } aCts) {
					appendPageCts = null;
					aCts.Cancel();
					aCts.Dispose();
				}
				IsAppendingPosts = false;

				if (newMode == ListPaginationMode.InfiniteScroll) {
					loadedStartPage = CurrentPage;
					loadedEndPage = CurrentPage;
					continuousAutoAppendedPages = 0;
					RaiseInfiniteScrollUi();
				} else {
					if (loadedEndPage > loadedStartPage) {
						int targetPage = ResolveActiveViewportPage();
						CurrentPage = targetPage;
						Refresh(reloadPageCount: false, resetScroll: true);
						return;
					}
					RaiseInfiniteScrollUi();
				}
			} else {
				RaiseInfiniteScrollUi();
			}

			QueueTagListSync();
			RefreshDownloadedBadges();
			downloadPostCommand?.RaiseCanExecuteChanged();
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void OnDownloadIndexChanged(object? sender, EventArgs e) {
		void Refresh() {
			RefreshDownloadedBadges();
			if (IsDownloadsTab) {
				ScheduleLibraryIndexChangedRefresh();
			}
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Refresh();
		} else {
			_ = dispatcher.BeginInvoke(Refresh);
		}
	}

	private bool isRefreshingDownloadedBadges;

	public bool IsPostDownloaded(E621Post? post) {
		if (post == null) {
			return false;
		}
		if (post.IsLocalLibraryPost) {
			return true;
		}

		string site = E621API.GetHost(ModuleType);
		return DownloadIndexService.IsDownloaded(site, post.ID.ToString());
	}

	private void RefreshDownloadedBadges() {
		if (isRefreshingDownloadedBadges) {
			return;
		}

		isRefreshingDownloadedBadges = true;
		try {
			string site = E621API.GetHost(ModuleType);
			foreach (PostCardControl card in Items) {
				card.IsDownloaded = card.Post.IsLocalLibraryPost
					|| DownloadIndexService.IsDownloaded(site, card.Post.ID.ToString());
			}

			DownloadIndexVersion++;
			UpdatePageStats();
			if (QuickFilterDownload != PageDownloadFilter.All) {
				SyncCardsWithTagLists();
			}
		} finally {
			isRefreshingDownloadedBadges = false;
		}
	}
}
