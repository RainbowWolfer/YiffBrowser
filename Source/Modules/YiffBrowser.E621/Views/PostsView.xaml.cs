using DevExpress.Mvvm;
using DevExpress.Mvvm.Native;
using HandyControl.Data;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.ViewModelServices;
using RW.Common;
using RW.Common.Helpers;
using RW.Common.WPF.Controls;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.BaseFramework.ViewModelServices;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

internal partial class PostsView : UserControl, IPostTabContent {
	private readonly PostsViewModel viewModel;

	public PostsView(PostTabItem postTabItem) {
		InitializeComponent();

		viewModel = IoC.Resolve<PostsViewModel>()!;
		viewModel.Initialize(postTabItem);
		DataContext = viewModel;
	}

	public void Dispose() {
		VideoDisplayer.ReleaseIn(this);
		viewModel.Dispose();
	}

	public int CurrentPage => viewModel.CurrentPage;

	public void RefreshPosts() {
		if (viewModel.RefreshCommand.CanExecute(null)) {
			viewModel.RefreshCommand.Execute(null);
		}
	}

	private void ListBoxItem_RequestBringIntoView(object sender, RequestBringIntoViewEventArgs e) {
		//e.Handled = true;
	}

	private void TextBlock_DragLeave(object sender, DragEventArgs e) {

	}
}

internal class PostsViewModel(
	IViewConfigService viewConfigService,
	IEventAggregator eventAggregator,
	IAppSettingsService appSettingsService,
	IDownloadService downloadService,
	IDownloadIndexService downloadIndexService
) : ViewModelBase, IDisposable {
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(PostsViewModel));

	public IUIObjectService<PostCardListBox> PostsListBoxService => GetService<ITypedUIObjectService>(nameof(PostsListBoxService)).As<PostCardListBox>();
	public IUIObjectService<ButtonPopup> PaginationButtonPopupService => GetService<ITypedUIObjectService>(nameof(PaginationButtonPopupService)).As<ButtonPopup>();


	public IUIObjectService<Grid> DownloadDialogRootService => GetService<ITypedUIObjectService>(nameof(DownloadDialogRootService)).As<Grid>();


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

	public event TypedEventHandler<PostsViewModel, E621Post?>? CurrentPostChanged;
	public event TypedEventHandler<PostsViewModel, EventArgs>? SelectionChanged;

	public ObservableCollection<PostCardControl> Items { get; } = [];
	public ObservableCollection<PostCardControl> SelectedItems { get; } = [];

	public PostTabItem TabItem {
		get => GetProperty(() => TabItem);
		private set => SetProperty(() => TabItem, value);
	}

	public bool IsLoadingPagination {
		get => GetProperty(() => IsLoadingPagination);
		set => SetProperty(() => IsLoadingPagination, value);
	}

	/// <summary>Known page count, or 0 while unknown (not scraped yet or scraping failed).</summary>
	public int MaxPage {
		get => GetProperty(() => MaxPage);
		set {
			SetProperty(() => MaxPage, value);
			RaisePropertyChanged(() => PaginationMaxPage);
		}
	}

	/// <summary>e621 refuses numbered pages past this.</summary>
	public const int SiteMaxPage = 750;
	public static double SiteMaxPageDouble = SiteMaxPage;

	private bool lastPageWasFull;

	/// <summary>
	/// Upper bound for the pagination control. HandyControl clamps <c>PageIndex</c> to it, so an
	/// unknown count must never collapse to 1; allow one page past a full page instead.
	/// </summary>
	public int PaginationMaxPage => MaxPage > 0
		? MaxPage
		: Math.Clamp(CurrentPage + (lastPageWasFull ? 1 : 0), 1, SiteMaxPage);

	public int CurrentPage {
		get => GetProperty(() => CurrentPage);
		set {
			int clamped = NumberHelper.Clamp(value, 1, SiteMaxPage);
			int previous = GetProperty(() => CurrentPage);
			SetProperty(() => CurrentPage, clamped);
			RaisePropertyChanged(() => CanGoLeft);
			RaisePropertyChanged(() => PaginationMaxPage);
			TabItem?.CurrentPage = clamped;

			if (previous != clamped && TabItem != null) {
				TabItem.ParentViewModel.ScheduleSessionSave();
			}
		}
	}

	public bool CanGoLeft => CurrentPage > 1;

	public int PaginationInputPage {
		get => GetProperty(() => PaginationInputPage);
		set => SetProperty(() => PaginationInputPage, value);
	}

	public bool IsMultiSelecting {
		get => GetProperty(() => IsMultiSelecting);
		set {
			SetProperty(() => IsMultiSelecting, value);
			UpdateMultiSelectingText();
			foreach (PostCardControl item in Items) {
				item.IsSelected = false;
			}
			RaiseSelectionCommandsCanExecuteChanged();
		}
	}

	public string MultiSelectingText {
		get => GetProperty(() => MultiSelectingText);
		set => SetProperty(() => MultiSelectingText, value);
	}

	public ModuleType ModuleType {
		get => GetProperty(() => ModuleType);
		private set => SetProperty(() => ModuleType, value);
	}

	public E621Post? CurrentPost {
		get => GetProperty(() => CurrentPost);
		set {
			SetProperty(() => CurrentPost, value);
			RaisePropertyChanged(() => CurrentHasPost);
			detailVideoPlaying = false;
			SyncTabDetailIndicator();
			CurrentPostChanged?.Invoke(this, value);
		}
	}

	private bool detailVideoPlaying;

	internal void SetDetailVideoPlaying(bool playing) {
		if (CurrentPost?.GetFileType().IsVideo() != true) {
			playing = false;
		}
		if (detailVideoPlaying == playing) {
			return;
		}
		detailVideoPlaying = playing;
		SyncTabDetailIndicator();
	}

	private void SyncTabDetailIndicator() => TabItem?.UpdateDetailIndicator(CurrentPost, detailVideoPlaying);

	public E621Post? LastViewedPost {
		get => GetProperty(() => LastViewedPost);
		set => SetProperty(() => LastViewedPost, value);
	}

	public bool CurrentHasPost => CurrentPost != null;

	public DownloadMode DownloadMode {
		get => GetProperty(() => DownloadMode);
		set => SetProperty(() => DownloadMode, value);
	}

	public DownloadConfigViewModel? DownloadConfig {
		get => GetProperty(() => DownloadConfig);
		set {
			DownloadConfig?.Dispose();
			SetProperty(() => DownloadConfig, value);
			value?.Initialize();
			if (value != null) {
				DownloadDialogRootService.Object.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}
		}
	}

	private CancellationTokenSource? paginationLoadingCts;
	private TagListsService? tagLists;

	protected override void OnInitializeInRuntime() {
		base.OnInitializeInRuntime();

		MaxPage = 0;

		SelectedItems.CollectionChanged += SelectedItems_CollectionChanged;

		eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		DownloadIndexService.IndexChanged += OnDownloadIndexChanged;
	}

	public void Initialize(PostTabItem postTabItem) => Initialize(postTabItem, autoRefresh: true);

	public void Initialize(PostTabItem postTabItem, bool autoRefresh) {
		TabItem = postTabItem;

		ModuleType = postTabItem.ViewParameter.ModuleType;

		CurrentPage = postTabItem.InitialPage;

		RaiseCollectionHeader();

		SubscribeTagLists();

		if (autoRefresh) {
			Refresh();
		}
	}

	public bool IsPoolTab => TabItem?.Kind == PostTabKind.Pool;

	public bool IsSetTab => TabItem?.Kind == PostTabKind.Set;

	public bool CollectionHeaderVisible =>
		(IsPoolTab && TabItem?.Pool != null) || (IsSetTab && TabItem?.PostSet != null);

	public string CollectionTitle => IsSetTab
		? TabItem?.PostSet?.DisplayName ?? $"Set #{TabItem?.SetId}"
		: TabItem?.Pool?.DisplayName ?? $"Pool #{TabItem?.PoolId}";

	public string CollectionMeta {
		get {
			if (IsSetTab && TabItem?.PostSet is { } set) {
				string creator = set.CreatorName.IsNotBlank() ? set.CreatorName! : "set";
				return $"{creator} · {set.PostCount} posts";
			}

			if (TabItem?.Pool is { } pool) {
				return $"{pool.Category} · {pool.PostCount} posts";
			}

			return string.Empty;
		}
	}

	public string CollectionDescription => IsSetTab
		? TabItem?.PostSet?.Description ?? string.Empty
		: TabItem?.Pool?.Description ?? string.Empty;

	private void RaiseCollectionHeader() {
		RaisePropertyChanged(() => IsPoolTab);
		RaisePropertyChanged(() => IsSetTab);
		RaisePropertyChanged(() => CollectionHeaderVisible);
		RaisePropertyChanged(() => CollectionTitle);
		RaisePropertyChanged(() => CollectionMeta);
		RaisePropertyChanged(() => CollectionDescription);
	}

	public void Dispose() {
		eventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		DownloadIndexService.IndexChanged -= OnDownloadIndexChanged;
		UnsubscribeTagLists();
		paginationLoadingCts?.Cancel();
		pageCountCts?.Cancel();

		// Cards stay subscribed to the static image cache, so a closed tab would never be collected.
		foreach (PostCardControl item in Items) {
			item.Dispose();
		}
		Items.Clear();
		SelectedItems.Clear();
	}

	private void SubscribeTagLists() {
		UnsubscribeTagLists();
		tagLists = TagListsService.Get(ModuleType);
		tagLists.EnsureLoaded();
		tagLists.Changed += OnTagListsChanged;
	}

	private void UnsubscribeTagLists() {
		tagLists?.Changed -= OnTagListsChanged;
		tagLists = null;
	}

	private bool tagListSyncQueued;

	private void OnTagListsChanged(object? sender, EventArgs e) => QueueTagListSync();

	private void QueueTagListSync() {
		if (tagListSyncQueued) {
			return;
		}

		tagListSyncQueued = true;
		Dispatcher? dispatcher = DispatcherService?.Dispatcher ?? Application.Current?.Dispatcher;
		if (dispatcher == null) {
			tagListSyncQueued = false;
			SyncCardsWithTagLists();
			return;
		}

		dispatcher.BeginInvoke(() => {
			tagListSyncQueued = false;
			SyncCardsWithTagLists();
		}, DispatcherPriority.Background);
	}

	private void SyncCardsWithTagLists() {
		if (TabItem?.Posts == null) {
			return;
		}

		TagListsService lists = TagListsService.Get(ModuleType);
		BlacklistDisplayMode mode = AppSettingsService.Instance.Model.BlacklistDisplayMode;
		List<(E621Post Post, PostTagAppearance Appearance)> wanted = [];
		foreach (E621Post post in TabItem.Posts) {
			PostTagAppearance appearance = lists.Evaluate(post);
			if (appearance.IsBlacklisted && mode == BlacklistDisplayMode.Hide) {
				continue;
			}

			wanted.Add((post, appearance));
		}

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
					IsDownloaded = IsPostDownloaded(post)
				};
				card.ApplyTagLists(appearance);
				Items.Insert(i, card);
				existing[post.ID] = card;
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		DownloadConfig?.AppSettingsDownloadFolder = args.Model.DownloadFolderPath;

		DownloadIndexService.EnsureRoot(args.Model.DownloadFolderPath);

		foreach (PostCardControl card in Items) {
			card.GifAutoPlayType = args.Model.GifAutoPlayType;
		}

		QueueTagListSync();
		RefreshDownloadedBadges();
		downloadPostCommand?.RaiseCanExecuteChanged();
	}

	private void OnDownloadIndexChanged(object? sender, EventArgs e) {
		void Refresh() => RefreshDownloadedBadges();

		if (DispatcherService is { } dispatcher) {
			dispatcher.Invoke(Refresh);
		} else {
			Refresh();
		}
	}

	private bool isRefreshingDownloadedBadges;

	public bool IsPostDownloaded(E621Post? post) {
		if (post == null) {
			return false;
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
				card.IsDownloaded = DownloadIndexService.IsDownloaded(site, card.Post.ID.ToString());
			}

			DownloadIndexVersion++;
		} finally {
			isRefreshingDownloadedBadges = false;
		}
	}

	private void SelectedItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private void UpdateMultiSelectingText() {
		if (IsMultiSelecting) {
			MultiSelectingText = $"{Items.Count(x => x.IsSelected)}/{Items.Count}";
		} else {
			MultiSelectingText = string.Empty;
		}
	}

	private void RaiseSelectionCommandsCanExecuteChanged() {
		selectAllCommand?.RaiseCanExecuteChanged();
		toggleSelectionCommand?.RaiseCanExecuteChanged();
		clearSelectionCommand?.RaiseCanExecuteChanged();
		downloadPostCommand?.RaiseCanExecuteChanged();
		downloadSelectedCommand?.RaiseCanExecuteChanged();
		downloadCurrentPageCommand?.RaiseCanExecuteChanged();
		selectPostCommand?.RaiseCanExecuteChanged();
		deselectPostCommand?.RaiseCanExecuteChanged();
		SelectionChanged?.Invoke(this, EventArgs.Empty);
	}


	//private DelegateCommand? loadedCommand;
	//public IDelegateCommand LoadedCommand => loadedCommand ??= new(Loaded);
	//private void Loaded() {

	//}

	public ICommand PreviousPageCommand => new DelegateCommand(PreviousPage);
	public ICommand NextPageCommand => new DelegateCommand(NextPage);

	private void PreviousPage() {
		CurrentPage -= 1;
		Refresh();
	}

	private void NextPage() {
		if (CurrentPage >= (MaxPage > 0 ? MaxPage : SiteMaxPage)) {
			return;
		}

		CurrentPage += 1;
		Refresh();
	}

	private DelegateCommand? selectAllCommand;
	public IDelegateCommand SelectAllCommand => selectAllCommand ??= new(SelectAll, CanSelectAll);
	private void SelectAll() {
		if (!CanSelectAll()) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		foreach (PostCardControl item in Items) {
			item.IsSelected = true;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanSelectAll() => Items.IsNotEmpty();

	private DelegateCommand? toggleSelectionCommand;
	public IDelegateCommand ToggleSelectionCommand => toggleSelectionCommand ??= new(ToggleSelection, CanToggleSelection);
	private void ToggleSelection() {
		if (!CanToggleSelection()) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		foreach (PostCardControl item in Items) {
			item.IsSelected = !item.IsSelected;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanToggleSelection() => IsMultiSelecting && Items.IsNotEmpty();

	private DelegateCommand? clearSelectionCommand;
	public IDelegateCommand ClearSelectionCommand => clearSelectionCommand ??= new(ClearSelection, CanClearSelection);
	private void ClearSelection() {
		if (!CanClearSelection()) {
			return;
		}

		foreach (PostCardControl item in Items) {
			item.IsSelected = false;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanClearSelection() => IsMultiSelecting && Items.Any(x => x.IsSelected);

	/// <summary>Turns on multi-select without wiping existing item selection flags.</summary>
	private void EnsureMultiSelectingWithoutClearing() {
		if (IsMultiSelecting) {
			return;
		}

		SetProperty(() => IsMultiSelecting, true);
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private DelegateCommand<E621Post?>? openPostCommand;
	public IDelegateCommand OpenPostCommand => openPostCommand ??= new(OpenPost, CanOpenPost);
	private void OpenPost(E621Post? post) {
		if (CanOpenPost(post)) {
			ViewPostDetailDirect(post);
		}
	}
	private bool CanOpenPost(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost(E621Post? post) {
		if (post == null) {
			return;
		}

		string folder = appSettingsService.Model.DownloadFolderPath;
		if (folder.IsBlank()) {
			TabItem.ParentViewModel.ShowToast("Set a download folder in Settings");
			OpenSettings();
			return;
		}

		string? subDirectory = DownloadGroupingHelper.ResolveSubDirectory(
			appSettingsService.Model,
			TabItem.Tags,
			post!);
		string site = E621API.GetHost(ModuleType);
		DownloadService.StartDownloads([new E621PostDownloadable(post!, site, subDirectory)], folder);
	}
	private bool CanDownloadPost(E621Post? post) => post?.File != null && post.File.URL.IsNotBlank();

	private DelegateCommand<PostCardControl?>? selectPostCommand;
	public IDelegateCommand SelectPostCommand => selectPostCommand ??= new(SelectPost, CanSelectPost);
	private void SelectPost(PostCardControl? card) {
		if (!CanSelectPost(card)) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		card!.IsSelected = true;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanSelectPost(PostCardControl? card) => card != null && !card.IsSelected;

	private DelegateCommand<PostCardControl?>? deselectPostCommand;
	public IDelegateCommand DeselectPostCommand => deselectPostCommand ??= new(DeselectPost, CanDeselectPost);
	private void DeselectPost(PostCardControl? card) {
		if (!CanDeselectPost(card)) {
			return;
		}

		card!.IsSelected = false;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanDeselectPost(PostCardControl? card) => card != null && card.IsSelected;

	private DelegateCommand<E621Post?>? openPostInBrowserCommand;
	public IDelegateCommand OpenPostInBrowserCommand => openPostInBrowserCommand ??= new(OpenPostInBrowser, CanOpenPostInBrowser);
	private void OpenPostInBrowser(E621Post? post) {
		if (CanOpenPostInBrowser(post)) {
			post!.GetPostLink(ModuleType).OpenInBrowser();
		}
	}
	private bool CanOpenPostInBrowser(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? copyPostIdCommand;
	public IDelegateCommand CopyPostIdCommand => copyPostIdCommand ??= new(CopyPostId, CanCopyPostId);
	private void CopyPostId(E621Post? post) {
		if (CanCopyPostId(post)) {
			post!.ID.ToString().CopyToClipboard();
		}
	}
	private bool CanCopyPostId(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? copyPostLinkCommand;
	public IDelegateCommand CopyPostLinkCommand => copyPostLinkCommand ??= new(CopyPostLink, CanCopyPostLink);
	private void CopyPostLink(E621Post? post) {
		if (CanCopyPostLink(post)) {
			post!.GetPostLink(ModuleType).CopyToClipboard();
		}
	}
	private bool CanCopyPostLink(E621Post? post) => post != null;

	public bool IsPostSelected(E621Post? post) => FindCard(post)?.IsSelected == true;

	public void SetPostSelected(E621Post? post, bool selected) {
		if (FindCard(post) is not { } card) {
			return;
		}

		if (selected) {
			EnsureMultiSelectingWithoutClearing();
		}
		card.IsSelected = selected;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private PostCardControl? FindCard(E621Post? post) => post == null ? null : Items.FirstOrDefault(x => x.Post.ID == post.ID);

	public ICommand RefreshCommand => new DelegateCommand(() => Refresh(reloadPageCount: true));

	/// <summary>Tags the current <see cref="MaxPage"/> was scraped for; null when not attempted.</summary>
	private string? pageCountTagsKey;

	private CancellationTokenSource? pageCountCts;

	private void Refresh() => Refresh(reloadPageCount: false);

	private async Task LoadPageCountAsync(int pageLimit) {
		pageCountCts?.Cancel();
		CancellationTokenSource cts = new();
		pageCountCts = cts;
		string[] tags = TabItem.Tags;

		IsLoadingPagination = true;
		try {
			E621Paginator? r = await TabItem.Api.GetPaginatorAsync(tags, pageLimit, CurrentPage, cts.Token);
			if (!cts.IsCancellationRequested) {
				MaxPage = r?.MaxPage ?? 0;
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Log.Warn(ex, "Failed to load page count");
			if (!cts.IsCancellationRequested) {
				// Unknown count; the next refresh on this search retries.
				pageCountTagsKey = null;
			}
		} finally {
			if (ReferenceEquals(pageCountCts, cts)) {
				IsLoadingPagination = false;
			}
		}
	}

	private async void Refresh(bool reloadPageCount) {
		paginationLoadingCts?.Cancel();
		paginationLoadingCts = new CancellationTokenSource();
		CancellationToken token = paginationLoadingCts.Token;

		TabItem.LoadingStatus.Initialize();
		IsMultiSelecting = false;

		try {
			foreach (PostCardControl item in Items) {
				item.Dispose();
			}
			Items.Clear();
			TabItem.Posts.Clear();

			int pageLimit = 75;
			E621Post[] posts;

			if (TabItem.Kind == PostTabKind.Pool && TabItem.PoolId is int poolId) {
				posts = await LoadPoolPageAsync(poolId, pageLimit, token);
			} else if (TabItem.Kind == PostTabKind.Set && TabItem.SetId is int setId) {
				posts = await LoadSetPageAsync(setId, pageLimit, token);
			} else {
				posts = await TabItem.Api.GetPostsByTagsAsync(new E621PostParameters() {
					Tags = TabItem.Tags,
					Page = CurrentPage,
					PageLimit = pageLimit,
				}, token);
				lastPageWasFull = posts.Length >= pageLimit;
				RaisePropertyChanged(() => PaginationMaxPage);

				// The count is scraped from the HTML listing, an expensive extra request that
				// rarely changes between pages, so it runs once per search after the posts.
				string tagsKey = string.Join(" ", TabItem.Tags);
				if (reloadPageCount || pageCountTagsKey != tagsKey) {
					pageCountTagsKey = tagsKey;
					_ = LoadPageCountAsync(pageLimit);
				}
			}

			token.ThrowIfCancellationRequested();

			foreach (E621Post post in posts) {
				token.ThrowIfCancellationRequested();
				if (post.HasNoValidURLs()) {
					continue;
				}

				TabItem.Posts.Add(post);
			}

			SyncCardsWithTagLists();

			if (PostsListBoxService.Object is { } list) {
				list.Items.Refresh();
			}
			DownloadIndexVersion++;
			RaiseCollectionHeader();
			RaiseSelectionCommandsCanExecuteChanged();

			TabItem.LoadingStatus.Done();
		} catch (OperationCanceledException) {
			if (!token.IsCancellationRequested) {
				TabItem.LoadingStatus.Done();
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			if (!token.IsCancellationRequested) {
				TabItem.LoadingStatus.ErrorClose(ex.Message);
			}
		}
	}

	private async Task<E621Post[]> LoadPoolPageAsync(int poolId, int pageLimit, CancellationToken token) {
		E621Pool? pool = TabItem.Pool;
		if (pool == null || pool.ID != poolId) {
			pool = await TabItem.Api.GetPoolAsync(poolId.ToString(), token);
			if (pool == null) {
				MaxPage = 1;
				return [];
			}
			TabItem.Pool = pool;
		}

		return await LoadOrderedIdsPageAsync(pool.PostIDs?.ToArray() ?? [], pageLimit, token);
	}

	private async Task<E621Post[]> LoadSetPageAsync(int setId, int pageLimit, CancellationToken token) {
		E621PostSet? set = TabItem.PostSet;
		if (set == null || set.ID != setId) {
			set = await TabItem.Api.GetPostSetAsync(setId, token);
			if (set == null) {
				MaxPage = 1;
				return [];
			}

			TabItem.PostSet = set;
		}

		return await LoadOrderedIdsPageAsync(set.PostIds?.ToArray() ?? [], pageLimit, token);
	}

	private async Task<E621Post[]> LoadOrderedIdsPageAsync(int[] ids, int pageLimit, CancellationToken token) {
		int maxPage = Math.Max(1, (int)Math.Ceiling(ids.Length / (double)pageLimit));
		MaxPage = maxPage;
		if (CurrentPage > maxPage) {
			CurrentPage = maxPage;
		}

		int skip = (CurrentPage - 1) * pageLimit;
		int[] pageIds = ids.Skip(skip).Take(pageLimit).ToArray();
		if (pageIds.Length == 0) {
			return [];
		}

		return await TabItem.Api.GetPostsByIdsAsync(pageIds, token);
	}

	public ICommand ViewPostDetailCommand => new DelegateCommand<E621Post?>(ViewPostDetail);
	public ICommand ViewPostDetailCommandDirect => new DelegateCommand<E621Post?>(ViewPostDetailDirect);

	private void ViewPostDetail(E621Post? post) {
		if (IsMultiSelecting) {
			return;
		}
		ViewPostDetailDirect(post);
	}

	private void ViewPostDetailDirect(E621Post? post) {
		LastViewedPost = post;
		CurrentPost = post;
	}

	public int CommentsTabRequestVersion { get; private set; }

	public void OpenPostComments(E621Post post) {
		CommentsTabRequestVersion++;
		RaisePropertyChanged(nameof(CommentsTabRequestVersion));
		ViewPostDetailDirect(post);
	}

	public ICommand QuitPostDetailViewCommand => new DelegateCommand(QuitPostDetailView);
	public void QuitPostDetailView() {
		if (CurrentPost != null) {
			int index = TabItem.Posts.IndexOf(x => x.ID == CurrentPost.ID);
			PostCardControl? item = Items.ElementAtOrDefault(index);
			if (item != null) {
				PostsListBoxService.Object.ScrollIntoView(item);
			}
		}
		CurrentPost = null;
	}


	private DelegateCommand? nextPostCommand;
	public IDelegateCommand NextPostCommand => nextPostCommand ??= new(NextPost, CanNextPost);
	public void NextPost() {
		if (CanNextPost()) {
			int index = TabItem.Posts.IndexOf(x => x.ID == CurrentPost.ID);
			int targetIndex = index + 1;

			if (targetIndex >= TabItem.Posts.Count) {
				targetIndex = 0;
			}

			E621Post post = TabItem.Posts[targetIndex];
			ViewPostDetailDirect(post);
		}
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanNextPost() => CurrentPost != null;


	private DelegateCommand? previousPostCommand;
	public IDelegateCommand PreviousPostCommand => previousPostCommand ??= new(PreviousPost, CanPreviousPost);
	public void PreviousPost() {
		if (CanPreviousPost()) {
			int index = TabItem.Posts.IndexOf(x => x.ID == CurrentPost.ID);
			int targetIndex = index - 1;

			if (targetIndex < 0) {
				targetIndex = TabItem.Posts.Count - 1;
			}

			E621Post post = TabItem.Posts[targetIndex];
			ViewPostDetailDirect(post);
		}
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanPreviousPost() => CurrentPost != null;




	private DelegateCommand? locateLastViewedCommand;
	public IDelegateCommand LocateLastViewedCommand => locateLastViewedCommand ??= new(LocateLastViewed, CanLocateLastViewed);
	private void LocateLastViewed() {
		if (CanLocateLastViewed()) {
			if (Items.FirstOrDefault(x => x.Post.ID == LastViewedPost.ID) is { } found) {
				PostsListBoxService.Object.ScrollIntoView(found);
			}
		}
	}
	[MemberNotNullWhen(true, nameof(LastViewedPost))]
	private bool CanLocateLastViewed() => LastViewedPost != null;

	private DelegateCommand? openLastViewedPostCommand;
	public IDelegateCommand OpenLastViewedPostCommand => openLastViewedPostCommand ??= new(OpenLastViewedPost, CanOpenLastViewedPost);
	private void OpenLastViewedPost() {
		if (CanOpenLastViewedPost()) {
			ViewPostDetailDirect(LastViewedPost);
		}
	}
	[MemberNotNullWhen(true, nameof(LastViewedPost))]
	private bool CanOpenLastViewedPost() => LastViewedPost != null;

	private DelegateCommand<FunctionEventArgs<int>>? pageUpdatedCommand;
	public IDelegateCommand PageUpdatedCommand => pageUpdatedCommand ??= new(PageUpdated);
	private void PageUpdated(FunctionEventArgs<int> args) {
		Refresh();
		PaginationButtonPopupService.Object.Hide();
	}


	private DelegateCommand? paginationButtonPopupLoadedCommand;
	public IDelegateCommand PaginationButtonPopupLoadedCommand => paginationButtonPopupLoadedCommand ??= new(PaginationButtonPopupLoaded);
	private void PaginationButtonPopupLoaded() {
		ButtonPopup popup = PaginationButtonPopupService.Object;

		if (popup.Child is FrameworkElement child) {
			// 如果 MenuDropAlignment 为 true，意味着菜单是“右对齐”的（即向左弹出）
			bool isRightAligned = SystemParameters.MenuDropAlignment;

			popup.HorizontalOffset = 0;

			if (isRightAligned) {
				// 右手习惯：菜单出现在鼠标/手指的左侧
				popup.HorizontalOffset = child.ActualWidth * 0.5;
			} else {
				// 左手习惯：菜单出现在鼠标/手指的右侧
				popup.HorizontalOffset = -child.ActualWidth * 0.5;
			}
		}

	}


	private DelegateCommand? jumpCommand;
	public IDelegateCommand JumpCommand => jumpCommand ??= new(Jump, CanJump);
	private void Jump() {
		if (CanJump()) {
			CurrentPage = PaginationInputPage;
			Refresh();
			PaginationButtonPopupService.Object.Hide();
		}
	}
	private bool CanJump() => PaginationInputPage >= 1 && PaginationInputPage <= (MaxPage > 0 ? MaxPage : SiteMaxPage);

	private DelegateCommand? downloadSelectedCommand;
	public IDelegateCommand DownloadSelectedCommand => downloadSelectedCommand ??= new(DownloadSelected, CanDownloadSelected);
	private void DownloadSelected() {
		if (CanDownloadSelected()) {
			DownloadMode = DownloadMode.DownloadSelected;
			DownloadConfig = new DownloadSelectedViewModel() {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				Posts = [.. SelectedItems.Select(x => x.Post)],
			};
		}
	}
	private bool CanDownloadSelected() => SelectedItems.IsNotEmpty();

	private DelegateCommand? downloadCurrentPageCommand;
	public IDelegateCommand DownloadCurrentPageCommand => downloadCurrentPageCommand ??= new(DownloadCurrentPage, CanDownloadCurrentPage);
	private void DownloadCurrentPage() {
		if (CanDownloadCurrentPage()) {
			DownloadMode = DownloadMode.DownloadCurrentPage;
			DownloadConfig = new DownloadCurrentPageViewModel() {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				Posts = [.. Items.Select(x => x.Post)],
			};
		}
	}
	private bool CanDownloadCurrentPage() => Items.IsNotEmpty();

	private DelegateCommand? customDownloadCommand;
	public IDelegateCommand CustomDownloadCommand => customDownloadCommand ??= new(CustomDownload, CanCustomDownload);
	private void CustomDownload() {
		if (CanCustomDownload()) {
			DownloadMode = DownloadMode.CustomDownload;
			DownloadConfig = new CustomDownloadViewModel(TabItem.Api, pageLimit: 75) {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				CurrentPage = CurrentPage,
				MaxPage = MaxPage,
				PoolId = TabItem.PoolId,
				SetId = TabItem.SetId,
				OrderedPostIds = TabItem.Pool?.PostIDs?.ToArray() ?? TabItem.PostSet?.PostIds?.ToArray(),
			};
		}
	}
	private bool CanCustomDownload() => true;

	private DelegateCommand? dismissDownloadCommand;
	public IDelegateCommand DismissDownloadCommand => dismissDownloadCommand ??= new(DismissDownload);
	public void DismissDownload() => DownloadMode = DownloadMode.None;


	private DelegateCommand? openSettingsCommand;
	public IDelegateCommand OpenSettingsCommand => openSettingsCommand ??= new(OpenSettings);
	private void OpenSettings() => AppSettingsDialog.ShowOKCancel(this, null);

}

internal abstract class DownloadConfigViewModel : BindableBase, IDisposable {
	private readonly IE621ProfileService profileService = IoC.GetService<IE621ProfileService>();

	public required PostsViewModel ParentViewModel { get; init; }

	public LoadingStatus LoadingStatus_GetPosts { get; } = new();


	private CancellationTokenSource? cts;

	public required string[] Tags { get; init; }

	public required string AppSettingsDownloadFolder {
		get => GetProperty(() => AppSettingsDownloadFolder);
		set {
			if (SetProperty(() => AppSettingsDownloadFolder, value)) {
				RaiseDestinationFolder();
			}
		}
	}

	public bool UseCustomPath {
		get => GetProperty(() => UseCustomPath);
		set {
			SetProperty(() => UseCustomPath, value);
			RaiseDestinationFolder();
		}
	}

	public string CustomPath {
		get => GetProperty(() => CustomPath);
		set {
			SetProperty(() => CustomPath, value);
			RaiseDestinationFolder();

			profileService.Model.LastCustomDownloadPath = value;
			profileService.SaveSettings();
		}
	}

	public string DestinationFolder => UseCustomPath ? CustomPath : AppSettingsDownloadFolder;

	public void RaiseDestinationFolder() => RaisePropertyChanged(() => DestinationFolder);

	public DownloadConfigViewModel() {
		UseCustomPath = false;

		CustomPath = profileService.Model.LastCustomDownloadPath.SafeString();
	}

	private AsyncCommand? confirmCommand;
	public IDelegateCommand ConfirmCommand => confirmCommand ??= new(Confirm, CanConfirm);
	protected async Task Confirm() {
		try {
			cts = new CancellationTokenSource();
			CancellationToken token = cts.Token;

			LoadingStatus_GetPosts.Initialize("Loading Posts");

			//await Task.Delay(4000, token);
			IEnumerable<E621Post> posts = await GetPostsAsync(token);
			AppSettingsModel settings = AppSettingsService.Instance.Model;
			string site = E621API.GetHost(ParentViewModel.ModuleType);
			IEnumerable<E621PostDownloadable> postsDownloadable = posts
				.Select(x => new E621PostDownloadable(
					x,
					site,
					DownloadGroupingHelper.ResolveSubDirectory(settings, Tags, x)))
				.Where(x => x.CanDownload);

			ParentViewModel.DownloadService.StartDownloads(postsDownloadable, DestinationFolder);

			ParentViewModel.DismissDownload();

			LoadingStatus_GetPosts.Done();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			LoadingStatus_GetPosts.ErrorClose(ex.Message);
		}
	}

	protected virtual bool CanConfirm() => DestinationFolder.IsNotBlank();



	public IDelegateCommand CancelLoadingCommand => field ??= new DelegateCommand(CancelLoading, CanCancelLoading);
	private void CancelLoading() {
		if (CanCancelLoading()) {
			cts?.Cancel();
			cts?.Dispose();
			cts = null;
		}
	}
	private bool CanCancelLoading() => true;

	public virtual void Dispose() {

	}

	public virtual void Initialize() {

	}


	public abstract Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token);
}

internal class DownloadSelectedViewModel : DownloadConfigViewModel {
	public required IReadOnlyList<E621Post> Posts { get; init; }

	public override async Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) => Posts;

	protected override bool CanConfirm() => base.CanConfirm() && Posts.IsNotEmpty();
}

internal class DownloadCurrentPageViewModel : DownloadConfigViewModel {
	public required IReadOnlyList<E621Post> Posts { get; init; }

	public override async Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) => Posts;


	protected override bool CanConfirm() => base.CanConfirm() && Posts.IsNotEmpty();
}

internal class CustomDownloadViewModel(E621API api, int pageLimit) : DownloadConfigViewModel {

	public required int CurrentPage { get; init; }

	public int? PoolId { get; init; }

	public int? SetId { get; init; }

	public int[]? OrderedPostIds { get; init; }

	public int FromPage {
		get => GetProperty(() => FromPage);
		set => SetProperty(() => FromPage, value);
	}

	public int ToPage {
		get => GetProperty(() => ToPage);
		set => SetProperty(() => ToPage, value);
	}

	/// <summary>Known page count, or 0 while unknown.</summary>
	public int MaxPage {
		get => GetProperty(() => MaxPage);
		set {
			SetProperty(() => MaxPage, value);
			RaisePropertyChanged(() => PageRangeMax);
			RaisePropertyChanged(() => MaxPageText);
		}
	}

	public int PageRangeMax => MaxPage > 0 ? MaxPage : PostsViewModel.SiteMaxPage;

	public string MaxPageText => MaxPage > 0 ? MaxPage.ToString() : "?";

	public LoadingStatus LoadingStatus { get; } = new();

	private readonly CancellationTokenSource cts = new();
	private AsyncCommand? refreshMaxPageCommand;

	public override void Initialize() {
		base.Initialize();

		FromPage = 1;
		ToPage = 1;

		if (MaxPage <= 0 || UsesOrderedIds) {
			_ = RefreshMaxPage();
		}
	}

	private bool UsesOrderedIds => PoolId is > 0 || SetId is > 0;

	public IDelegateCommand RefreshMaxPageCommand => refreshMaxPageCommand ??= new(RefreshMaxPage);
	private async Task RefreshMaxPage() {
		try {
			CancellationToken token = cts.Token;
			LoadingStatus.Initialize();

			if (UsesOrderedIds) {
				int[] ids = await ResolveOrderedIdsAsync(token);
				MaxPage = Math.Max(1, (int)Math.Ceiling(ids.Length / (double)pageLimit));
			} else {
				E621Paginator? r = await api.GetPaginatorAsync(Tags, pageLimit, CurrentPage, token);
				MaxPage = r != null && !token.IsCancellationRequested ? r.MaxPage : 0;
			}

			LoadingStatus.Done();
		} catch (OperationCanceledException) {

		} catch (Exception ex) {
			Debug.WriteLine(ex);
			LoadingStatus.ErrorClose(ex.Message);
		}
	}

	private async Task<int[]> ResolveOrderedIdsAsync(CancellationToken token) {
		if (OrderedPostIds is { Length: > 0 }) {
			return OrderedPostIds;
		}

		if (PoolId is int poolId and > 0) {
			E621Pool? pool = await api.GetPoolAsync(poolId.ToString(), token);
			return pool?.PostIDs?.ToArray() ?? [];
		}

		if (SetId is int setId and > 0) {
			E621PostSet? set = await api.GetPostSetAsync(setId, token);
			return set?.PostIds?.ToArray() ?? [];
		}

		return [];
	}


	private DelegateCommand? selectCurrentPageCommand;
	public IDelegateCommand SelectCurrentPageCommand => selectCurrentPageCommand ??= new(SelectCurrentPage);
	private void SelectCurrentPage() {
		FromPage = CurrentPage;
		ToPage = CurrentPage;
	}


	private DelegateCommand? selectAllPageCommand;
	public IDelegateCommand SelectAllPageCommand => selectAllPageCommand ??= new(SelectAllPage);
	private void SelectAllPage() {
		FromPage = 1;
		ToPage = MaxPage > 0 ? MaxPage : Math.Max(1, CurrentPage);
	}

	public override async Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) {
		List<E621Post> posts = [];

		int from = Math.Max(1, FromPage);
		int to = Math.Min(Math.Max(from, ToPage), PageRangeMax);

		int index = 0;
		int count = to - from + 1;

		if (UsesOrderedIds) {
			int[] ids = await ResolveOrderedIdsAsync(token);
			for (int i = from; i <= to; i++) {
				LoadingStatus_GetPosts.DownloadInfo = $"Loading Posts: Page {i} ({++index}/{count})";
				int[] pageIds = ids.Skip((i - 1) * pageLimit).Take(pageLimit).ToArray();
				if (pageIds.Length == 0) {
					continue;
				}

				posts.AddRange(await api.GetPostsByIdsAsync(pageIds, token));
			}

			return posts;
		}

		for (int i = from; i <= to; i++) {
			LoadingStatus_GetPosts.DownloadInfo = $"Loading Posts: Page {i} ({++index}/{count})";
			E621Post[] r = await api.GetPostsByTagsAsync(new E621PostParameters() {
				Tags = Tags,
				PageLimit = pageLimit,
				Page = i,
			}, token);
			posts.AddRange(r);
			if (r.Length < pageLimit) {
				// Short page: there is nothing further, whatever the requested range says.
				break;
			}
		}

		return posts;
	}

	protected override bool CanConfirm() => base.CanConfirm() && FromPage <= ToPage;

	public override void Dispose() {
		base.Dispose();

		cts.Cancel();
	}

}

sealed file class E621PostDownloadable(E621Post post, string site, string? subDirectory = null) : IDownloadable, INameTemplateItem {
	public string DownloadUrl => post.File!.URL!;
	public string TargetFileName => NameTemplateHandler.GenerateFilename(
		this,
		AppSettingsService.Instance.Model.FileNameTemplate);
	public string? PreviewUrl => post.Preview?.URL;
	public string? SubDirectory => subDirectory;
	public bool CanDownload => post.File != null && post.File.URL.IsNotBlank();

	public string? IndexSite => site;
	public string? IndexItemId => post.ID.ToString();
	public string? IndexMd5 => post.File?.Md5;

	public string Site => site;
	public string Id => post.ID.ToString();
	public string Md5 => post.File?.Md5 ?? string.Empty;
	public IEnumerable<string> Authors => DownloadGroupingHelper.GetAuthorsForFileName(post);
	public string Extension => post.File?.Ext ?? string.Empty;
}
