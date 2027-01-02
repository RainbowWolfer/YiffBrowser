using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.ViewModelServices;
using RW.Common;
using RW.Common.Helpers;
using RW.Common.WPF.Controls;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModelServices;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel(
	IViewConfigService viewConfigService,
	IEventAggregator eventAggregator,
	IAppSettingsService appSettingsService,
	IDownloadService downloadService,
	IDownloadIndexService downloadIndexService
) : ViewModelBase, IDisposable {
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(PostsViewModel));

	public IUIObjectService<PostCardListBox>? PostsListBoxService => GetService<ITypedUIObjectService>(nameof(PostsListBoxService))?.As<PostCardListBox>();
	public IUIObjectService<ButtonPopup>? PaginationButtonPopupService => GetService<ITypedUIObjectService>(nameof(PaginationButtonPopupService))?.As<ButtonPopup>();
	public IUIObjectService<ButtonPopup>? QuickFilterButtonPopupService => GetService<ITypedUIObjectService>(nameof(QuickFilterButtonPopupService))?.As<ButtonPopup>();


	public IUIObjectService<Grid>? DownloadDialogRootService => GetService<ITypedUIObjectService>(nameof(DownloadDialogRootService))?.As<Grid>();


	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();

	public IDialogServiceEx AppSettingsDialog => GetService<IDialogServiceEx>(nameof(AppSettingsDialog));


	public IViewConfigService ViewConfigService { get; } = viewConfigService;
	public IDownloadService DownloadService { get; } = downloadService;
	public IDownloadIndexService DownloadIndexService { get; } = downloadIndexService;

	/// <summary>Bumped when the download index changes so slide-panel badges refresh.</summary>
	public int DownloadIndexVersion {
		get => GetProperty(() => DownloadIndexVersion);
		private set => SetProperty(() => DownloadIndexVersion, value);
	}

	/// <summary>Bumped when post multi-selection changes so slide-panel badges refresh.</summary>
	public int SelectionVersion {
		get => GetProperty(() => SelectionVersion);
		private set => SetProperty(() => SelectionVersion, value);
	}

	/// <summary>Bumped when blacklist / highlight evaluation runs so slide-panel badges refresh.</summary>
	public int TagListsVersion {
		get => GetProperty(() => TagListsVersion);
		private set => SetProperty(() => TagListsVersion, value);
	}

	public event TypedEventHandler<PostsViewModel, E621Post?>? CurrentPostChanged;
	public event TypedEventHandler<PostsViewModel, EventArgs>? SelectionChanged;

	public ObservableCollection<PostCardControl> Items { get; } = [];
	public ObservableCollection<PostCardControl> SelectedItems { get; } = [];
	/// <summary>Posts currently visible after applying <see cref="BlacklistDisplayMode.Hide"/>.</summary>
	public ObservableCollection<E621Post> VisiblePosts { get; } = [];
	private readonly Dispatcher? capturedUiDispatcher =
		Application.Current?.Dispatcher
		?? (SynchronizationContext.Current is DispatcherSynchronizationContext ? Dispatcher.CurrentDispatcher : null);
	private string cachedApiHost = string.Empty;
	private bool isHeadlessHost;
	private bool disposed;
	private E621MainViewModel? subscribedMainViewModel;

	internal Dispatcher? UiDispatcherOverride { get; set; }

	/// <summary>
	/// Resolves the owning UI <see cref="Dispatcher"/> without touching DevExpress <see cref="DispatcherService"/>
	/// (which queries an attached WPF <see cref="DependencyObject"/> and throws <see cref="InvalidOperationException"/>
	/// via <c>VerifyAccess()</c> when called from a background thread).
	/// </summary>
	private Dispatcher? ResolveUiDispatcher() => UiDispatcherOverride ?? capturedUiDispatcher ?? Application.Current?.Dispatcher;

	public PostTabItem TabItem {
		get => GetProperty(() => TabItem);
		private set => SetProperty(() => TabItem, value);
	}

	public ModuleType ModuleType {
		get => GetProperty(() => ModuleType);
		private set {
			Volatile.Write(ref cachedApiHost, E621API.GetApiHost(value));
			SetProperty(() => ModuleType, value);
		}
	}

	internal int ResolveActiveViewportPage(PostCardListBox? listBox = null) {
		if (CurrentPost != null && postPageById.TryGetValue(CurrentPost.ID, out int detailPage) && detailPage >= 1) {
			return detailPage;
		}
		PostCardListBox? resolvedListBox = listBox ?? PostsListBoxService?.Object;
		if (resolvedListBox?.GetFirstVisibleCard() is { Post.ID: int visiblePostId }
			&& postPageById.TryGetValue(visiblePostId, out int visiblePage)
			&& visiblePage >= 1) {
			return visiblePage;
		}
		return CurrentPage;
	}

	internal TabSessionState CaptureSessionState(PostTabItem tabItem, DependencyObject hostRoot) {
		PostCardListBox? listBox = PostsListBoxService?.Object;
		int sessionPage = IsInfiniteScrollMode && loadedEndPage > loadedStartPage
			? ResolveActiveViewportPage(listBox)
			: CurrentPage;

		TabSessionState state = new() {
			Tags = tabItem.Tags,
			CurrentPage = sessionPage,
			PageCursor = TryGetPageCursor(sessionPage),
			Kind = (int)tabItem.Kind,
			PoolId = tabItem.PoolId,
			SetId = tabItem.SetId,
			RelationsRootPostId = tabItem.RelationsRootPostId,
			CollectionId = tabItem.CollectionId,
			CustomTitle = tabItem.CustomTitle ?? tabItem.Title,
			PinnedPostIds = tabItem.PinnedPostIds.Count > 0 ? [.. tabItem.PinnedPostIds] : null,
		};

		if (!hasCompletedInitialLoad && tabItem.RestoredSession is { } pending) {
			state.PageCursor ??= pending.PageCursor;
			state.ListScrollOffset = pending.ListScrollOffset;
			state.OpenPostDetail = pending.OpenPostDetail;
			return state;
		}

		bool sameAsStartPage = sessionPage == loadedStartPage;
		if (sameAsStartPage && listBox != null && FindScrollViewer(listBox) is { } sv && sv.VerticalOffset > 0.5) {
			state.ListScrollOffset = sv.VerticalOffset;
		}

		if (CurrentPost != null) {
			state.OpenPostDetail = CaptureOpenDetailSessionState(hostRoot);
		}

		return state;
	}

	internal PostDetailSessionState? CaptureOpenDetailSessionState(DependencyObject hostRoot) {
		if (CurrentPost == null) {
			return null;
		}
		PostDetailViewModel? detail = detailViewModel ?? PostDetailView.FindViewModelIn(hostRoot);
		return detail?.CaptureDetailSessionState() ?? new PostDetailSessionState {
			PostId = CurrentPost.ID,
		};
	}

	internal Task RestoreOpenPostDetailForHostAsync(PostDetailSessionState detailState, CancellationToken token) =>
		RestoreOpenPostDetailAsync(detailState, token);

	private static ScrollViewer? FindScrollViewer(DependencyObject root) {
		if (root is ScrollViewer sv) {
			return sv;
		}
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (FindScrollViewer(child) is { } found) {
				return found;
			}
		}
		return null;
	}

	public bool IsEmptyResult => Items.Count == 0 && !IsQuickFilterEmptyResult;

	public bool IsQuickFilterEmptyResult => HasActiveQuickFilterCriteria && (TabItem?.Posts.Count ?? 0) > 0 && VisiblePosts.Count == 0;

	public EmptyStateTip EmptyTip {
		get => GetProperty(() => EmptyTip);
		private set => SetProperty(() => EmptyTip, value);
	}

	private DelegateCommand? nextEmptyTipCommand;
	public ICommand NextEmptyTipCommand => nextEmptyTipCommand ??= new DelegateCommand(NextEmptyTip);
	private void NextEmptyTip() => EmptyTip = SearchTipsHelper.GetRandom(EmptyTip);

	private DelegateCommand? feelingLuckyFromEmptyCommand;
	public ICommand FeelingLuckyFromEmptyCommand => feelingLuckyFromEmptyCommand ??= new DelegateCommand(FeelingLuckyFromEmpty);
	private void FeelingLuckyFromEmpty() => TabItem?.ParentViewModel.SearchSubmit(["order:random"]);

	private bool autoOpenedSinglePost;

	protected override void OnInitializeInRuntime() {
		base.OnInitializeInRuntime();

		MaxPage = 0;
		EmptyTip = SearchTipsHelper.GetRandom();
		SetProperty(() => IsAutoRetryOnMaintenanceEnabled, true);

		SelectedItems.CollectionChanged += SelectedItems_CollectionChanged;

		eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		DownloadIndexService.IndexChanged += OnDownloadIndexChanged;
		SiteStatusService.Instance.StatusChanged += OnSiteStatusChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		void Refresh() {
			if (disposed) {
				return;
			}
			RaisePropertyChanged(() => PreviousPageNewTabHeader);
			RaisePropertyChanged(() => PreviousPageBackgroundTabHeader);
			RaisePropertyChanged(() => CurrentPageNewTabHeader);
			RaisePropertyChanged(() => CurrentPageBackgroundTabHeader);
			RaisePropertyChanged(() => NextPageNewTabHeader);
			RaisePropertyChanged(() => NextPageBackgroundTabHeader);
			RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
			RaisePropertyChanged(() => JumpPageNewTabHeader);
			RaisePropertyChanged(() => JumpPageBackgroundTabHeader);
			RaiseInfiniteScrollUi();
			RaisePageStatsUi();
			RaisePropertyChanged(() => EmptyTip);
			RaiseMaintenanceProperties();
			RaiseCollectionHeader();
			RefreshDownloadsLibraryLocalization();
			RefreshSubscriptionsLocalization();
			if (lastCommonTagsPostCount > 0) {
				CommonTagsSummary = LocalizationService.Instance.Format(LocKeys.E621_CommonTags_SummaryFormat, CommonTags.Count, lastCommonTagsPostCount);
			}
			foreach (PostCardControl card in Items) {
				card.RefreshLocalization();
			}
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Refresh();
		} else {
			_ = dispatcher.BeginInvoke(Refresh);
		}
	}

	public void Initialize(PostTabItem postTabItem) => Initialize(postTabItem, autoRefresh: true, headless: false);

	public void Initialize(PostTabItem postTabItem, bool autoRefresh, bool headless = false) {
		isHeadlessHost = headless;
		TabItem = postTabItem;
		AttachMainViewModel(postTabItem.ParentViewModel);

		ModuleType = postTabItem.ViewParameter.ModuleType;
		InitializeDownloadsTabDefaults();
		InitializeSubscriptionsTabDefaults();

		activePaginationMode = PostsPaginationMode;
		string? initialCursor = postTabItem.InitialPageCursor ?? postTabItem.RestoredSession?.PageCursor;
		if (postTabItem.InitialPage > SiteMaxPage && E621API.IsValidPageCursor(initialCursor)) {
			SeedPageCursor(postTabItem.InitialPage, initialCursor);
		}
		CurrentPage = postTabItem.InitialPage;
		loadedStartPage = CurrentPage;
		loadedEndPage = CurrentPage;

		RaiseCollectionHeader();
		RaiseMaintenanceProperties();

		SubscribeTagLists();
		SubscribeCollections();

		if (autoRefresh) {
			Refresh();
		} else {
			SyncVisiblePostsForHeadless();
		}
	}

	public bool IsPoolTab => TabItem?.Kind == PostTabKind.Pool;

	public bool IsSetTab => TabItem?.Kind == PostTabKind.Set;

	public bool IsCollectionTab => TabItem?.Kind == PostTabKind.Collection;

	public bool IsLocalCollectionTab => IsCollectionTab && !string.IsNullOrWhiteSpace(TabItem?.CollectionId);

	public bool IsAdHocPinnedTab => IsCollectionTab && string.IsNullOrWhiteSpace(TabItem?.CollectionId);

	public bool CollectionHeaderVisible =>
		(IsPoolTab && TabItem?.Pool != null)
		|| (IsSetTab && TabItem?.PostSet != null)
		|| IsLocalCollectionTab
		|| (IsAdHocPinnedTab && TabItem?.PinnedPostIds.Count > 1);

	public bool IsImmersiveFullScreen => subscribedMainViewModel?.IsImmersiveFullScreen == true;

	public bool EffectiveCollectionHeaderVisible => CollectionHeaderVisible && !IsImmersiveFullScreen;

	public IconNameEnum ImmersiveFullscreenMenuIcon =>
		IsImmersiveFullScreen ? IconNameEnum.FullScreenMinimize_Regular : IconNameEnum.FullScreenMaximize_Regular;

	public string ImmersiveFullscreenMenuHeader =>
		LocalizationService.Instance.GetString(IsImmersiveFullScreen ? LocKeys.E621_Main_ExitImmersiveFullscreen : LocKeys.E621_Main_ImmersiveFullscreenMenu);

	private DelegateCommand? toggleImmersiveFullscreenCommand;
	public IDelegateCommand ToggleImmersiveFullscreenCommand => toggleImmersiveFullscreenCommand ??= new(() => subscribedMainViewModel?.ToggleImmersiveFullscreen());

	private void AttachMainViewModel(E621MainViewModel? mainViewModel) {
		DetachMainViewModel();
		subscribedMainViewModel = mainViewModel;
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
		}
		RaiseImmersiveMenuProperties();
	}

	private void DetachMainViewModel() {
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged -= OnMainViewModelPropertyChanged;
			subscribedMainViewModel = null;
		}
	}

	private void OnMainViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(E621MainViewModel.IsImmersiveFullScreen)) {
			RaiseImmersiveMenuProperties();
		} else if (e.PropertyName == nameof(E621MainViewModel.IsLoggedIn)) {
			RaisePropertyChanged(() => IsUserLoggedIn);
			RaisePropertyChanged(() => IsOwnedSetTab);
			removeFromSetCommand?.RaiseCanExecuteChanged();
		}
	}

	private void RaiseImmersiveMenuProperties() {
		RaisePropertyChanged(() => IsImmersiveFullScreen);
		RaisePropertyChanged(() => ShowPostGridSubToolbar);
		RaisePropertyChanged(() => EffectiveCollectionHeaderVisible);
		RaisePropertyChanged(() => EffectiveLibrarySidebarVisible);
		RaisePropertyChanged(() => EffectiveSubscriptionsSidebarVisible);
		RaisePropertyChanged(() => ShowLibraryBackfillBanner);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuIcon);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
	}

	public string CollectionTitle {
		get {
			if (IsSetTab) {
				return TabItem?.PostSet?.DisplayName ?? LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitleSetId, TabItem?.SetId);
			}
			if (IsPoolTab) {
				return TabItem?.Pool?.DisplayName ?? LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePoolId, TabItem?.PoolId);
			}
			if (IsLocalCollectionTab && collectionService?.FindById(TabItem?.CollectionId) is { } localCol) {
				return localCol.Name;
			}
			return TabItem?.Title ?? LocalizationService.Instance.GetString(LocKeys.E621_Tabs_TitleCollectionFallback);
		}
	}

	public string CollectionMeta {
		get {
			LocalizationService loc = LocalizationService.Instance;
			if (IsSetTab && TabItem?.PostSet is { } set) {
				string creator = set.CreatorName.IsNotBlank() ? set.CreatorName! : "set";
				return loc.Format(LocKeys.E621_Posts_CollectionMetaOwnerPosts, creator, set.PostCount);
			}

			if (IsPoolTab && TabItem?.Pool is { } pool) {
				return loc.Format(LocKeys.E621_Posts_CollectionMetaOwnerPosts, pool.Category, pool.PostCount);
			}

			if (IsLocalCollectionTab) {
				int count = collectionService?.FindById(TabItem?.CollectionId)?.PostCount ?? TabItem?.PinnedPostIds.Count ?? 0;
				return loc.Format(LocKeys.E621_Posts_CollectionMetaLocal, count);
			}

			if (IsAdHocPinnedTab) {
				int count = TabItem?.PinnedPostIds.Count ?? 0;
				return loc.Format(LocKeys.E621_Posts_CollectionMetaPinned, count);
			}

			return string.Empty;
		}
	}

	public string CollectionDescription {
		get {
			if (IsSetTab) {
				return TabItem?.PostSet?.Description ?? string.Empty;
			}
			if (IsPoolTab) {
				return TabItem?.Pool?.Description ?? string.Empty;
			}
			if (IsLocalCollectionTab && collectionService?.FindById(TabItem?.CollectionId) is { } localCol) {
				return localCol.Description;
			}
			return string.Empty;
		}
	}

	public bool HasDTextCollectionDescription => (IsPoolTab || IsSetTab) && CollectionDescription.IsNotBlank();
	public bool HasPlainCollectionDescription => !HasDTextCollectionDescription && CollectionDescription.IsNotBlank();
	public bool CanReorderCollectionCards => IsLocalCollectionTab && !HasActiveQuickFilter;
	public bool IsUserLoggedIn => subscribedMainViewModel?.IsLoggedIn == true || E621UserService.GetUserService(ModuleType).LoggedInUser != null;
	public bool IsOwnedSetTab =>
		IsSetTab
		&& IsUserLoggedIn
		&& TabItem?.PostSet is { CreatorId: > 0 } set
		&& E621UserService.GetUserService(ModuleType).LoggedInUser is { Id: > 0 } user
		&& set.CreatorId == user.Id;

	private void RaiseCollectionHeader() {
		RaisePropertyChanged(() => IsPoolTab);
		RaisePropertyChanged(() => IsSetTab);
		RaisePropertyChanged(() => IsUserLoggedIn);
		RaisePropertyChanged(() => IsOwnedSetTab);
		RaisePropertyChanged(() => IsCollectionTab);
		RaisePropertyChanged(() => IsLocalCollectionTab);
		RaisePropertyChanged(() => IsAdHocPinnedTab);
		RaisePropertyChanged(() => CanReorderCollectionCards);
		RaisePropertyChanged(() => CollectionHeaderVisible);
		RaisePropertyChanged(() => EffectiveCollectionHeaderVisible);
		RaisePropertyChanged(() => CollectionTitle);
		RaisePropertyChanged(() => CollectionMeta);
		RaisePropertyChanged(() => CollectionDescription);
		RaisePropertyChanged(() => HasDTextCollectionDescription);
		RaisePropertyChanged(() => HasPlainCollectionDescription);
		downloadCurrentCollectionCommand?.RaiseCanExecuteChanged();
		bookmarkCurrentPoolCommand?.RaiseCanExecuteChanged();
		RaisePoolSubscriptionHeaderProperties();
		removeFromSetCommand?.RaiseCanExecuteChanged();
	}

	public void Dispose() {
		if (disposed) {
			return;
		}
		disposed = true;
		DetachMainViewModel();
		StopMaintenanceAutoRetry();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		SiteStatusService.Instance.StatusChanged -= OnSiteStatusChanged;
		eventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		DownloadIndexService.IndexChanged -= OnDownloadIndexChanged;
		if (CurrentPost != null) {
			tagLists?.Hide(CurrentPost.ID);
		}
		UnsubscribeTagLists();
		UnsubscribeCollections();
		refreshCooldownTimer?.Dispose();
		refreshCooldownTimer = null;
		scheduledPageRefreshTimer?.Dispose();
		scheduledPageRefreshTimer = null;
		pendingScheduledRefresh = null;
		DisposeDownloadsTabResources();
		DisposeSubscriptionsTabResources();
		if (appendPageCts is { } aCts) {
			appendPageCts = null;
			aCts.Cancel();
			aCts.Dispose();
		}
		if (paginationLoadingCts is { } pCts) {
			paginationLoadingCts = null;
			pCts.Cancel();
			pCts.Dispose();
		}
		if (pageCountCts is { } cCts) {
			pageCountCts = null;
			cCts.Cancel();
			cCts.Dispose();
		}
		DownloadConfig = null;
		CurrentPost = null;

		// Cards stay subscribed to the static image cache, so a closed tab would never be collected.
		foreach (PostCardControl item in Items) {
			item.Dispose();
		}
		Items.Clear();
		SelectedItems.Clear();
		VisiblePosts.Clear();
		postPageById.Clear();
	}

	private DelegateCommand? openSettingsCommand;
	public IDelegateCommand OpenSettingsCommand => openSettingsCommand ??= new(OpenSettings);
	private void OpenSettings() {
		AppSettingsDialog.ShowOKCancel(this, null);
		if (DownloadConfig != null) {
			DownloadConfig.AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath;
		}
		if (IsDownloadsTab) {
			DownloadIndexService.EnsureRoot(appSettingsService.Model.DownloadFolderPath);
			RaisePropertyChanged(() => HasConfiguredDownloadFolder);
			RaisePropertyChanged(() => ShowPostGridSubToolbar);
			RaisePropertyChanged(() => LibraryRootPathText);
			scanAndSyncLibraryCommand?.RaiseCanExecuteChanged();
			pruneMissingLibraryCommand?.RaiseCanExecuteChanged();
			Refresh(reloadPageCount: false, resetScroll: true);
		}
	}
}
