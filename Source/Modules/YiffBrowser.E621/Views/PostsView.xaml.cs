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
using RW.Common.WPF.Utilities.Timers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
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
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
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
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsView : UserControl, IPostTabContent {
	private readonly PostsViewModel viewModel;

	public PostsView(PostTabItem postTabItem) {
		InitializeComponent();

		viewModel = IoC.Resolve<PostsViewModel>()!;
		DataContext = viewModel;
		viewModel.Initialize(postTabItem);

		Pagination.OpenPageInNewTabRequested += OnPaginationOpenPageInNewTabRequested;
		PostsListBox.NearBottomScrolled += OnPostsListBoxNearBottomScrolled;
		IsVisibleChanged += OnPostsViewIsVisibleChanged;
	}

	public void Dispose() {
		IsVisibleChanged -= OnPostsViewIsVisibleChanged;
		HideTransientPopups();
		PostsListBox.NearBottomScrolled -= OnPostsListBoxNearBottomScrolled;
		Pagination.OpenPageInNewTabRequested -= OnPaginationOpenPageInNewTabRequested;
		VideoDisplayer.ReleaseIn(this);
		PostDetailView.DisposeIn(this);
		viewModel.Dispose();
	}

	private void OnPostsViewIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (!IsVisible) {
			HideTransientPopups();
		}
	}

	private void HideTransientPopups() {
		if (QuickFilterPopup is { IsOpen: true }) {
			QuickFilterPopup.Hide();
		}
		if (PageStatsPopup is { IsOpen: true }) {
			PageStatsPopup.Hide();
		}
		if (ViewConfigPopup is { IsOpen: true }) {
			ViewConfigPopup.Hide();
		}
		if (PaginationPopup is { IsOpen: true }) {
			PaginationPopup.Hide();
		}
	}

	private void OnPostsListBoxNearBottomScrolled(object? sender, EventArgs e) =>
		viewModel.OnNearBottomScrolled();

	private void OnPaginationOpenPageInNewTabRequested(int page, bool activate) =>
		viewModel.OpenSpecificPageInNewTab(page, activate);

	private void PaginationButtonPopup_Closed(object? sender, EventArgs e) {
		_ = Dispatcher.BeginInvoke(() => {
			if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
				YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
					Window.GetWindow(this),
					reclaimFromOwnedWindow: true);
			}
			if (!viewModel.CurrentHasPost
				&& !ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
				&& LeftHandNavigationHelper.FindOpenContextMenu() == null) {
				PostsListBox.EnsureKeyboardCursor(bringIntoView: false, focusContainer: true);
			}
		}, DispatcherPriority.Input);
	}

	private void PageStatsPopup_Opened(object? sender, EventArgs e) {
		if (PageStatsPopup?.Child is FrameworkElement child && PageStatsButton != null) {
			child.UpdateLayout();
			if (child.ActualWidth > PageStatsButton.ActualWidth) {
				PageStatsPopup.HorizontalOffset = PageStatsButton.ActualWidth - child.ActualWidth;
			} else {
				PageStatsPopup.HorizontalOffset = 0;
			}
		}
	}

	private void QuickFilterPopup_Opened(object? sender, EventArgs e) {
		if (QuickFilterPopup?.Child is FrameworkElement child && QuickFilterButton != null) {
			child.UpdateLayout();
			if (child.ActualWidth > QuickFilterButton.ActualWidth) {
				QuickFilterPopup.HorizontalOffset = QuickFilterButton.ActualWidth - child.ActualWidth;
			} else {
				QuickFilterPopup.HorizontalOffset = 0;
			}
		}
		_ = Dispatcher.BeginInvoke(() => {
			if (QuickFilterSearchBox != null && QuickFilterPopup?.IsOpen == true) {
				QuickFilterSearchBox.Focus();
				Keyboard.Focus(QuickFilterSearchBox);
				QuickFilterSearchBox.SelectAll();
			}
		}, DispatcherPriority.Input);
	}

	private void QuickFilterPopup_Closed(object? sender, EventArgs e) => PaginationButtonPopup_Closed(sender, e);

	private void QuickFilterButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (viewModel.HasActiveQuickFilter) {
			viewModel.ClearQuickFilterCommand.Execute(null);
			e.Handled = true;
		}
	}

	private void QuickFilterSearchBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Escape && QuickFilterPopup?.IsOpen == true) {
			QuickFilterPopup.Hide();
			e.Handled = true;
		}
	}

	internal bool OpenQuickFilterPopup() {
		if (QuickFilterPopup == null) {
			return false;
		}
		QuickFilterPopup.Show();
		return true;
	}

	internal bool CloseQuickFilterPopup() {
		if (QuickFilterPopup is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}

	private void PreviousPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoLeft) {
			e.Handled = true;
		}
	}

	private void PreviousPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoLeft) {
			e.Handled = true;
			viewModel.OpenPreviousPageInNewTab(activate: false);
		}
	}

	private void CurrentPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			e.Handled = true;
		}
	}

	private void CurrentPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			e.Handled = true;
			viewModel.OpenCurrentPageInNewTab(activate: false);
		}
	}

	private void NextPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoRight) {
			e.Handled = true;
		}
	}

	private void NextPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoRight) {
			e.Handled = true;
			viewModel.OpenNextPageInNewTab(activate: false);
		}
	}

	private void JumpPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanJumpPage) {
			e.Handled = true;
		}
	}

	private void JumpPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanJumpPage) {
			e.Handled = true;
			viewModel.OpenJumpPageInNewTab(activate: false);
		}
	}

	private void JumpPageButton_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		e.Handled = true;
		if (viewModel.CanJumpPage) {
			OpenJumpPageContextMenu(sender as FrameworkElement, fromMousePoint: false);
		}
	}

	private void JumpPageButton_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (!viewModel.CanJumpPage) {
			return;
		}

		e.Handled = true;
		OpenJumpPageContextMenu(sender as FrameworkElement, fromMousePoint: true);
	}

	private void OpenJumpPageContextMenu(FrameworkElement? target, bool fromMousePoint) {
		int targetPage = Math.Max(1, viewModel.PaginationInputPage);
		ContextMenu menu = new();
		if (Application.Current?.TryFindResource("ContextMenu.Custom") is Style customStyle) {
			menu.Style = customStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		MenuItem openForeground = new() { Header = loc.Format(LocKeys.E621_Posts_OpenPageInNewTab, targetPage) };
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(openForeground, RW.Icons.IconNameEnum.Open_Regular);
		openForeground.Click += (_, _) => viewModel.OpenSpecificPageInNewTab(targetPage, activate: true);

		MenuItem openBackground = new() { Header = loc.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, targetPage) };
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(openBackground, RW.Icons.IconNameEnum.TabAdd_Regular);
		openBackground.Click += (_, _) => viewModel.OpenSpecificPageInNewTab(targetPage, activate: false);

		menu.Items.Add(openForeground);
		menu.Items.Add(openBackground);
		if (fromMousePoint || target == null) {
			menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
		} else {
			menu.PlacementTarget = target;
			menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
		}
		menu.IsOpen = true;
	}

	private PostCardControl? middlePressedCard;

	private void PostCardItem_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && sender is PostCardListBoxItem { DataContext: PostCardControl card }) {
			middlePressedCard = card;
			e.Handled = true;
		}
	}

	private void PostCardItem_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			PostCardControl? pressed = middlePressedCard;
			middlePressedCard = null;
			if (pressed != null && sender is PostCardListBoxItem { DataContext: PostCardControl card } && ReferenceEquals(pressed, card)) {
				e.Handled = true;
				viewModel.OpenPostInNewTab(card.Post, activate: false);
			}
		}
	}

	private void PostCardItem_DragThresholdExceeded(object sender, MouseEventArgs e) {
		if (e.LeftButton != MouseButtonState.Pressed
			|| e.StylusDevice != null
			|| sender is not PostCardListBoxItem { DataContext: PostCardControl card } item) {
			return;
		}

		List<E621Post> targets = viewModel.ResolveCardActionTargets(card);
		PostFileDragHelper.TryBeginDrag(
			item,
			targets,
			viewModel.ModuleType,
			msg => viewModel.TabItem?.ParentViewModel.ShowToast(msg));
	}

	private void PostCardItem_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		if (sender is not PostCardListBoxItem { DataContext: PostCardControl card, ContextMenu: { } menu }) {
			return;
		}

		MenuItem? addMenu = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "AddToCollectionMenu"));
		if (addMenu != null) {
			PopulateAddToCollectionSubmenu(addMenu, card);
		}

		MenuItem? exemptItem = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "ExemptPostMenuItem"));
		MenuItem? hideItem = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "HidePostMenuItem"));
		if (exemptItem != null || hideItem != null) {
			List<E621Post> targets = viewModel.ResolveCardActionTargets(card);
			LocalizationService loc = LocalizationService.Instance;

			if (exemptItem != null) {
				ExemptPostsService exemptSvc = ExemptPostsService.Get(viewModel.ModuleType);
				bool allExempt = targets.Count > 0 && targets.All(p => exemptSvc.IsExempt(p.ID));
				if (targets.Count > 1) {
					exemptItem.Header = loc.Format(
						allExempt ? LocKeys.E621_Posts_UnexemptSelectedPosts : LocKeys.E621_Posts_ExemptSelectedPosts,
						targets.Count);
				} else {
					exemptItem.Header = loc.GetString(allExempt ? LocKeys.E621_Posts_UnexemptPost : LocKeys.E621_Posts_ExemptPost);
				}
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					exemptItem,
					allExempt ? RW.Icons.IconNameEnum.SubtractCircle_Regular : RW.Icons.IconNameEnum.CheckmarkCircle_Regular);
			}

			if (hideItem != null) {
				HiddenPostsService hiddenSvc = HiddenPostsService.Get(viewModel.ModuleType);
				bool allHidden = targets.Count > 0 && targets.All(p => hiddenSvc.IsHidden(p.ID));
				if (targets.Count > 1) {
					hideItem.Header = loc.Format(
						allHidden ? LocKeys.E621_Posts_UnhideSelectedPosts : LocKeys.E621_Posts_HideSelectedPosts,
						targets.Count);
				} else {
					hideItem.Header = loc.GetString(allHidden ? LocKeys.E621_Posts_UnhidePost : LocKeys.E621_Posts_HidePost);
				}
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					hideItem,
					allHidden ? RW.Icons.IconNameEnum.EyeOpen : RW.Icons.IconNameEnum.Block);
			}
		}
	}

	private void PopulateAddToCollectionSubmenu(MenuItem addMenu, PostCardControl card) {
		addMenu.Items.Clear();
		List<E621Post> targetPosts = viewModel.ResolveCardActionTargets(card);
		bool multi = targetPosts.Count > 1;
		LocalizationService loc = LocalizationService.Instance;
		addMenu.Header = multi
			? loc.Format(LocKeys.E621_Posts_AddSelectedToCollection, targetPosts.Count)
			: loc.GetString(LocKeys.E621_Posts_AddToCollection);

		LocalCollectionService service = LocalCollectionService.Get(viewModel.ModuleType);
		IReadOnlyList<LocalCollection> collections = service.GetAll();

		if (collections.Count == 0) {
			MenuItem emptyHint = new() {
				Header = loc.GetString(LocKeys.E621_Posts_NoCollectionsYet),
				IsEnabled = false,
			};
			addMenu.Items.Add(emptyHint);
		} else {
			foreach (LocalCollection col in collections) {
				bool allPresent = targetPosts.All(p => col.PostIds.Contains(p.ID));
				MenuItem item = new() {
					Header = $"{col.Name} ({col.PostCount})",
				};
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					item,
					allPresent ? RW.Icons.IconNameEnum.Checkmark_Regular : RW.Icons.IconNameEnum.Bookmark_Regular);
				string colId = col.Id;
				item.Click += (_, _) => viewModel.AddPostsToCollection(targetPosts, colId);
				addMenu.Items.Add(item);
			}
		}

		addMenu.Items.Add(new Separator());
		MenuItem createNew = new() {
			Header = loc.GetString(LocKeys.E621_Posts_NewCollectionEllipsis),
		};
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(createNew, RW.Icons.IconNameEnum.Add_Regular);
		createNew.Click += (_, _) => PromptCreateCollectionAndAdd(targetPosts);
		addMenu.Items.Add(createNew);
	}

	private void PromptCreateCollectionAndAdd(IReadOnlyList<E621Post> posts) {
		string? name = PromptForCollectionName(LocalizationService.Instance.GetString(LocKeys.E621_Collections_NewCollectionTitle), string.Empty);
		if (!string.IsNullOrWhiteSpace(name)) {
			viewModel.CreateCollectionWithPosts(posts, name);
		}
	}

	internal string? PromptForCollectionName(string title, string initialValue) {
		Window? owner = Window.GetWindow(this);
		return LocalCollectionDialogs.PromptName(owner, title, initialValue);
	}

	private void SavePinnedAsCollection_Click(object sender, RoutedEventArgs e) {
		LocalizationService loc = LocalizationService.Instance;
		string defaultName = viewModel.TabItem?.Title ?? loc.GetString(LocKeys.E621_Collections_NewCollectionTitle);
		string? name = PromptForCollectionName(loc.GetString(LocKeys.E621_Collections_SaveAsLocalCollectionTitle), defaultName);
		if (!string.IsNullOrWhiteSpace(name)) {
			viewModel.SavePinnedTabAsCollection(name);
		}
	}

	internal PostsViewModel ViewModel => viewModel;
	internal PostCardListBox ListBox => PostsListBox;

	public int CurrentPage => viewModel.CurrentPage;

	public void RefreshPosts() {
		if (viewModel.RefreshCommand.CanExecute(null)) {
			viewModel.RefreshCommand.Execute(null);
		}
	}

	public TabSessionState CaptureSessionState(PostTabItem tabItem) => viewModel.CaptureSessionState(tabItem, this);

	public string? TryGetPageCursor(int page) => viewModel.TryGetPageCursor(page);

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
		private set {
			Volatile.Write(ref cachedApiHost, E621API.GetApiHost(value));
			SetProperty(() => ModuleType, value);
		}
	}

	public E621Post? CurrentPost {
		get => GetProperty(() => CurrentPost);
		set {
			E621Post? previous = GetProperty(() => CurrentPost);
			if (previous != null && (value == null || value.ID != previous.ID)) {
				tagLists?.Hide(previous.ID);
			}
			if (value != null && (previous == null || previous.ID != value.ID)) {
				tagLists?.Hide(value.ID);
			}

			SetProperty(() => CurrentPost, value);
			if (value != null) {
				SessionStatsService.Instance.RecordPostViewed(value, ModuleType);
			}
			RaisePropertyChanged(() => CurrentHasPost);
			detailVideoPlaying = false;
			SyncTabDetailIndicator();
			CurrentPostChanged?.Invoke(this, value);
			if (!isRestoringDetailSession && previous?.ID != value?.ID) {
				TabItem?.ParentViewModel.ScheduleSessionSave();
			}
		}
	}

	private bool detailVideoPlaying;
	private bool isRestoringDetailSession;
	private bool hasCompletedInitialLoad;
	private PostDetailViewModel? detailViewModel;
	private PostDetailSessionState? pendingDetailRestore;

	internal void AttachDetailViewModel(PostDetailViewModel vm) {
		detailViewModel = vm;
		if (pendingDetailRestore != null) {
			vm.SetPendingRestoreSession(pendingDetailRestore);
		}
	}

	internal void DetachDetailViewModel(PostDetailViewModel vm) {
		if (ReferenceEquals(detailViewModel, vm)) {
			detailViewModel = null;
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

	public bool IsEmptyResult => Items.Count == 0 && !IsQuickFilterEmptyResult;

	public bool IsQuickFilterEmptyResult => HasActiveQuickFilterCriteria && (TabItem?.Posts.Count ?? 0) > 0 && VisiblePosts.Count == 0;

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
		RaisePropertyChanged(() => IsQuickFilterEmptyResult);
		RaisePropertyChanged(() => IsEmptyResult);
		RaisePropertyChanged(() => QuickFilterBadgeText);
		RaisePropertyChanged(() => QuickFilterSummaryText);
		clearQuickFilterCommand?.RaiseCanExecuteChanged();
	}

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

	#region Maintenance State & Auto-Retry

	private DispatcherTimer? maintenanceRetryTimer;

	public string CurrentApiHost => E621API.GetApiHost(ModuleType);
	public string CurrentDisplayHost => E621API.GetHost(ModuleType);

	public string MaintenanceCardBadgeText => LocalizationService.Instance.GetString(
		TabItem?.LoadingStatus.IsMaintenance == true ? LocKeys.E621_Maintenance_BadgeMaintenance : LocKeys.E621_Maintenance_BadgeUnavailable);

	public string MaintenanceCardMessage {
		get {
			string? serverMsg = TabItem?.LoadingStatus.ServerMessage;
			if (!string.IsNullOrWhiteSpace(serverMsg)) {
				return serverMsg!;
			}

			return LocalizationService.Instance.GetString(LocKeys.E621_Maintenance_DefaultMessage);
		}
	}

	public bool HasOfficialSocialStatusLinks => ModuleType is ModuleType.E621 or ModuleType.E926;

	public bool IsAutoRetryOnMaintenanceEnabled {
		get => GetProperty(() => IsAutoRetryOnMaintenanceEnabled);
		set {
			if (SetProperty(() => IsAutoRetryOnMaintenanceEnabled, value)) {
				if (value && TabItem?.LoadingStatus.IsServerOutage == true && !TabItem.LoadingStatus.ShowLoading) {
					StartMaintenanceAutoRetry(TabItem.LoadingStatus.RetryAfterSeconds);
				} else if (!value) {
					StopMaintenanceAutoRetry();
				}
				RaisePropertyChanged(() => AutoRetryStatusText);
			}
		}
	}

	public int MaintenanceRetryRemainingSeconds {
		get => GetProperty(() => MaintenanceRetryRemainingSeconds);
		private set {
			if (SetProperty(() => MaintenanceRetryRemainingSeconds, value)) {
				RaisePropertyChanged(() => AutoRetryStatusText);
			}
		}
	}

	public string AutoRetryStatusText =>
		IsAutoRetryOnMaintenanceEnabled && MaintenanceRetryRemainingSeconds > 0
			? LocalizationService.Instance.Format(LocKeys.E621_Maintenance_AutoRefreshCountdown, MaintenanceRetryRemainingSeconds)
			: LocalizationService.Instance.GetString(LocKeys.E621_Maintenance_AutoRefresh);

	private DelegateCommand? openSiteInBrowserCommand;
	public ICommand OpenSiteInBrowserCommand => openSiteInBrowserCommand ??= new DelegateCommand(() => $"https://{CurrentDisplayHost}/".OpenInBrowser());

	private DelegateCommand? openOfficialBlueskyCommand;
	public ICommand OpenOfficialBlueskyCommand => openOfficialBlueskyCommand ??= new DelegateCommand(() => "https://bsky.app/profile/e621.net".OpenInBrowser());

	private DelegateCommand? openOfficialTwitterCommand;
	public ICommand OpenOfficialTwitterCommand => openOfficialTwitterCommand ??= new DelegateCommand(() => "https://x.com/e621dotnet".OpenInBrowser());

	private void RaiseMaintenanceProperties() {
		RaisePropertyChanged(() => CurrentApiHost);
		RaisePropertyChanged(() => CurrentDisplayHost);
		RaisePropertyChanged(() => MaintenanceCardBadgeText);
		RaisePropertyChanged(() => MaintenanceCardMessage);
		RaisePropertyChanged(() => HasOfficialSocialStatusLinks);
		RaisePropertyChanged(() => AutoRetryStatusText);
	}

	private void StartMaintenanceAutoRetry(int? retryAfterSeconds) {
		StopMaintenanceAutoRetry();
		if (disposed || isHeadlessHost || !IsAutoRetryOnMaintenanceEnabled || TabItem?.LoadingStatus.IsServerOutage != true) {
			return;
		}

		int delaySeconds = Math.Clamp(retryAfterSeconds ?? 60, 15, 180);
		MaintenanceRetryRemainingSeconds = delaySeconds;

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null) {
			return;
		}

		maintenanceRetryTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) {
			Interval = TimeSpan.FromSeconds(1),
		};
		maintenanceRetryTimer.Tick += OnMaintenanceRetryTimerTick;
		maintenanceRetryTimer.Start();
	}

	private void StopMaintenanceAutoRetry() {
		if (maintenanceRetryTimer is { } timer) {
			maintenanceRetryTimer = null;
			timer.Stop();
			timer.Tick -= OnMaintenanceRetryTimerTick;
		}
		MaintenanceRetryRemainingSeconds = 0;
	}

	private void OnMaintenanceRetryTimerTick(object? sender, EventArgs e) {
		if (disposed
			|| !IsAutoRetryOnMaintenanceEnabled
			|| TabItem == null
			|| !TabItem.LoadingStatus.IsServerOutage
			|| TabItem.LoadingStatus.ShowLoading) {
			StopMaintenanceAutoRetry();
			return;
		}

		int next = MaintenanceRetryRemainingSeconds - 1;
		if (next > 0) {
			MaintenanceRetryRemainingSeconds = next;
			return;
		}

		StopMaintenanceAutoRetry();
		Refresh(reloadPageCount: true, resetScroll: false);
	}

	private void OnSiteStatusChanged(object? sender, SiteHealthSnapshot snapshot) {
		if (disposed || isHeadlessHost || !snapshot.IsHealthy) {
			return;
		}

		string targetHost = Volatile.Read(ref cachedApiHost);
		if (targetHost.Length > 0 && !string.Equals(snapshot.Host, targetHost, StringComparison.OrdinalIgnoreCase)) {
			return;
		}

		void TryRecover() {
			if (disposed
				|| !string.Equals(snapshot.Host, CurrentApiHost, StringComparison.OrdinalIgnoreCase)
				|| !IsAutoRetryOnMaintenanceEnabled
				|| TabItem == null
				|| !TabItem.LoadingStatus.IsServerOutage
				|| TabItem.LoadingStatus.ShowLoading) {
				return;
			}

			StopMaintenanceAutoRetry();
			Refresh(reloadPageCount: true, resetScroll: false);
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			TryRecover();
		} else {
			_ = dispatcher.BeginInvoke(TryRecover, DispatcherPriority.Background);
		}
	}

	#endregion

	public ObservableCollection<CommonTagItem> CommonTags { get; } = [];

	public bool IsCommonTagsOpen {
		get => GetProperty(() => IsCommonTagsOpen);
		private set => SetProperty(() => IsCommonTagsOpen, value);
	}

	public bool HasCommonTags => CommonTags.Count > 0;

	public string CommonTagsSummary {
		get => GetProperty(() => CommonTagsSummary);
		private set => SetProperty(() => CommonTagsSummary, value);
	}

	private int lastCommonTagsPostCount;
	private bool autoOpenedSinglePost;

	public DownloadMode DownloadMode {
		get => GetProperty(() => DownloadMode);
		set {
			if (SetProperty(() => DownloadMode, value)) {
				RaisePropertyChanged(() => DownloadOverlayTitle);
			}
		}
	}

	public DownloadConfigViewModel? DownloadConfig {
		get => GetProperty(() => DownloadConfig);
		set {
			DownloadConfig?.Dispose();
			SetProperty(() => DownloadConfig, value);
			value?.Initialize();
			if (value != null) {
				DownloadDialogRootService?.Object?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}
		}
	}

	private CancellationTokenSource? paginationLoadingCts;
	private readonly PageRequestCooldownGate requestCooldownGate = new(PageRequestCooldownGate.DefaultCooldownMs);
	private DispatcherTimerController? refreshCooldownTimer;
	private DispatcherTimerController? scheduledPageRefreshTimer;
	private (bool ReloadPageCount, bool ResetScroll)? pendingScheduledRefresh;
	private TagListsService? tagLists;
	private HiddenPostsService? hiddenPosts;
	private LocalCollectionService? collectionService;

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

	public bool IsRefreshCoolingDown {
		get => GetProperty(() => IsRefreshCoolingDown);
		private set {
			if (SetProperty(() => IsRefreshCoolingDown, value)) {
				refreshCommand?.RaiseCanExecuteChanged();
			}
		}
	}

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
		}
	}

	private void RaiseImmersiveMenuProperties() {
		RaisePropertyChanged(() => IsImmersiveFullScreen);
		RaisePropertyChanged(() => EffectiveCollectionHeaderVisible);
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

	private void RaiseCollectionHeader() {
		RaisePropertyChanged(() => IsPoolTab);
		RaisePropertyChanged(() => IsSetTab);
		RaisePropertyChanged(() => IsCollectionTab);
		RaisePropertyChanged(() => IsLocalCollectionTab);
		RaisePropertyChanged(() => IsAdHocPinnedTab);
		RaisePropertyChanged(() => CollectionHeaderVisible);
		RaisePropertyChanged(() => EffectiveCollectionHeaderVisible);
		RaisePropertyChanged(() => CollectionTitle);
		RaisePropertyChanged(() => CollectionMeta);
		RaisePropertyChanged(() => CollectionDescription);
		RaisePropertyChanged(() => HasDTextCollectionDescription);
		RaisePropertyChanged(() => HasPlainCollectionDescription);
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
	}

	private void UnsubscribeCollections() {
		if (collectionService != null) {
			collectionService.Changed -= OnLocalCollectionsChanged;
			collectionService = null;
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
				Refresh(reloadPageCount: false, resetScroll: false);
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
		void Refresh() => RefreshDownloadedBadges();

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
			UpdatePageStats();
			if (QuickFilterDownload != PageDownloadFilter.All) {
				SyncCardsWithTagLists();
			}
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
		openSelectedInNewTabCommand?.RaiseCanExecuteChanged();
		openSelectedInBackgroundTabCommand?.RaiseCanExecuteChanged();
		showCommonTagsCommand?.RaiseCanExecuteChanged();
		downloadCurrentPageCommand?.RaiseCanExecuteChanged();
		selectPostCommand?.RaiseCanExecuteChanged();
		deselectPostCommand?.RaiseCanExecuteChanged();
		SelectionVersion++;
		SelectionChanged?.Invoke(this, EventArgs.Empty);
	}


	//private DelegateCommand? loadedCommand;
	//public IDelegateCommand LoadedCommand => loadedCommand ??= new(Loaded);
	//private void Loaded() {

	//}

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

	private DelegateCommand<E621Post?>? openPostInNewTabCommand;
	public IDelegateCommand OpenPostInNewTabCommand => openPostInNewTabCommand ??= new(post => OpenPostInNewTab(post, activate: true), CanOpenPost);

	private DelegateCommand<E621Post?>? openPostInBackgroundTabCommand;
	public IDelegateCommand OpenPostInBackgroundTabCommand => openPostInBackgroundTabCommand ??= new(post => OpenPostInNewTab(post, activate: false), CanOpenPost);

	internal void OpenPostInNewTab(E621Post? post, bool activate) {
		if (post != null && TabItem != null) {
			TabItem.ParentViewModel.OpenSinglePostInNewTab(post, TabItem, activate);
		}
	}

	private DelegateCommand? openSelectedInNewTabCommand;
	public IDelegateCommand OpenSelectedInNewTabCommand => openSelectedInNewTabCommand ??= new(() => OpenSelectedInNewTab(activate: true), CanDownloadSelected);

	private DelegateCommand? openSelectedInBackgroundTabCommand;
	public IDelegateCommand OpenSelectedInBackgroundTabCommand => openSelectedInBackgroundTabCommand ??= new(() => OpenSelectedInNewTab(activate: false), CanDownloadSelected);

	private void OpenSelectedInNewTab(bool activate) {
		E621Post[] selectedPosts = SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToArray();
		if (selectedPosts.Length > 0 && TabItem != null) {
			TabItem.ParentViewModel.OpenPinnedPostsInNewTab(selectedPosts, TabItem, activate);
		}
	}

	private DelegateCommand<PostCardControl?>? removeFromCollectionCommand;
	public IDelegateCommand RemoveFromCollectionCommand => removeFromCollectionCommand ??= new(RemoveFromCollection, CanRemoveFromCollection);
	private bool CanRemoveFromCollection(PostCardControl? card) => IsCollectionTab && card != null;
	private void RemoveFromCollection(PostCardControl? card) {
		if (!CanRemoveFromCollection(card) || TabItem == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card!);
		int[] targetIds = targets.Select(p => p.ID).ToArray();

		if (IsLocalCollectionTab && TabItem.CollectionId is { } colId) {
			int removed = LocalCollectionService.Get(ModuleType).RemovePosts(colId, targetIds);
			if (removed > 0) {
				TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_RemovedFromCollectionToast, removed));
			}
			return;
		}

		if (IsAdHocPinnedTab) {
			HashSet<int> toRemove = [.. targetIds];
			int removed = TabItem.PinnedPostIds.RemoveAll(toRemove.Contains);
			if (removed > 0) {
				for (int i = TabItem.Posts.Count - 1; i >= 0; i--) {
					if (toRemove.Contains(TabItem.Posts[i].ID)) {
						TabItem.Posts.RemoveAt(i);
					}
				}
				SyncCardsWithTagLists();
				RaiseCollectionHeader();
				RaisePropertyChanged(() => IsEmptyResult);
				TabItem.ParentViewModel.ScheduleSessionSave();
				TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_RemovedPostsToast, removed));
			}
		}
	}

	internal List<E621Post> ResolveCardActionTargets(PostCardControl card) {
		if (card.IsSelected && SelectedItems.Count > 1) {
			return SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToList();
		}
		return [card.Post];
	}

	internal void AddPostsToCollection(IReadOnlyList<E621Post> posts, string collectionId) {
		if (posts.Count == 0 || string.IsNullOrWhiteSpace(collectionId)) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection? col = service.FindById(collectionId);
		if (col == null) {
			return;
		}

		int added = service.AddPosts(collectionId, posts.Select(p => p.ID));
		if (added > 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_AddedToCollectionToast, added, col.Name));
		} else {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_AlreadyInCollectionToast, col.Name));
		}
	}

	internal void CreateCollectionWithPosts(IReadOnlyList<E621Post> posts, string name) {
		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection created = service.Create(name, posts.Select(p => p.ID));
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_CreatedCollectionToast, created.Name, created.PostCount));
	}

	internal void SavePinnedTabAsCollection(string name) {
		if (TabItem == null || TabItem.PinnedPostIds.Count == 0) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection created = service.Create(name, TabItem.PinnedPostIds);
		TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_SavedCollectionToast, created.Name, created.PostCount));
	}

	private DelegateCommand<E621Post?>? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost(E621Post? post) {
		if (post == null) {
			return;
		}

		string folder = appSettingsService.Model.DownloadFolderPath;
		if (folder.IsBlank()) {
			TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_SetDownloadFolderToast));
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

	internal bool TryResolveDownloadedFilePath(E621Post? post, out string? filePath) {
		filePath = null;
		if (post == null || post.ID <= 0) {
			return false;
		}

		string site = E621API.GetHost(ModuleType);
		if (DownloadIndexService.IsDownloaded(site, post.ID.ToString(), out string? resolved)
			&& !string.IsNullOrWhiteSpace(resolved)
			&& System.IO.File.Exists(resolved)) {
			filePath = resolved;
			return true;
		}

		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_DownloadedFileMissingToast));
		return false;
	}

	private DelegateCommand<E621Post?>? openDownloadedFileCommand;
	public IDelegateCommand OpenDownloadedFileCommand => openDownloadedFileCommand ??= new(OpenDownloadedFile, IsPostDownloaded);
	private void OpenDownloadedFile(E621Post? post) {
		if (TryResolveDownloadedFilePath(post, out string? path)) {
			ExplorerFileHelper.TryOpenFile(path);
		}
	}

	private DelegateCommand<E621Post?>? revealDownloadedFileCommand;
	public IDelegateCommand RevealDownloadedFileCommand => revealDownloadedFileCommand ??= new(RevealDownloadedFile, IsPostDownloaded);
	private void RevealDownloadedFile(E621Post? post) {
		if (TryResolveDownloadedFilePath(post, out string? path)) {
			ExplorerFileHelper.TryRevealInExplorer(path);
		}
	}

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

	private DelegateCommand<E621Post?>? reverseSearchSauceNaoCommand;
	public IDelegateCommand ReverseSearchSauceNaoCommand => reverseSearchSauceNaoCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.SauceNao, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchE621IqdbCommand;
	public IDelegateCommand ReverseSearchE621IqdbCommand => reverseSearchE621IqdbCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.E621Iqdb, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchGoogleLensCommand;
	public IDelegateCommand ReverseSearchGoogleLensCommand => reverseSearchGoogleLensCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.GoogleLens, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchYandexCommand;
	public IDelegateCommand ReverseSearchYandexCommand => reverseSearchYandexCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.Yandex, post), CanReverseSearchPost);

	private void ExecuteReverseSearch(ReverseImageSearchEngine engine, E621Post? post) =>
		ReverseImageSearchHelper.OpenInBrowser(engine, post, msg => TabItem?.ParentViewModel.ShowToast(msg));

	private static bool CanReverseSearchPost(E621Post? post) => ReverseImageSearchHelper.HasSearchableImageUrl(post);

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

	private AsyncCommand<E621Post?>? copyPostImageCommand;
	public ICommand CopyPostImageCommand => copyPostImageCommand ??= new AsyncCommand<E621Post?>(CopyPostImageAsync, p => p != null);
	private Task CopyPostImageAsync(E621Post? post) =>
		PostImageClipboardHelper.CopyPostImageAsync(post, msg => TabItem?.ParentViewModel.ShowToast(msg));

	private DelegateCommand<PostCardControl?>? toggleExemptPostCommand;
	public IDelegateCommand ToggleExemptPostCommand => toggleExemptPostCommand ??= new(ToggleExemptPost, c => c?.Post != null);
	private void ToggleExemptPost(PostCardControl? card) {
		if (card?.Post == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card);
		if (targets.Count == 0) {
			return;
		}

		ExemptPostsService service = ExemptPostsService.Get(ModuleType);
		bool allExempt = targets.All(p => service.IsExempt(p.ID));
		LocalizationService loc = LocalizationService.Instance;

		if (allExempt) {
			int removed = service.UnexemptMany(targets.Select(p => p.ID));
			if (removed > 0) {
				TabItem?.ParentViewModel.ShowToast(removed == 1
					? loc.Format(LocKeys.E621_Posts_UnexemptedSingleToast, targets[0].ID)
					: loc.Format(LocKeys.E621_Posts_UnexemptedMultipleToast, removed));
			}
			return;
		}

		int added = service.ExemptMany(targets);
		if (targets.Count > 1 && IsMultiSelecting) {
			IsMultiSelecting = false;
		}
		if (added > 0) {
			TabItem?.ParentViewModel.ShowToast(added == 1
				? loc.Format(LocKeys.E621_Posts_ExemptedSingleToast, targets[0].ID)
				: loc.Format(LocKeys.E621_Posts_ExemptedMultipleToast, added));
		}
	}

	internal void ToggleExemptPostFromDetail(E621Post post) {
		if (post == null || post.ID <= 0) {
			return;
		}

		ExemptPostsService service = ExemptPostsService.Get(ModuleType);
		LocalizationService loc = LocalizationService.Instance;
		if (service.IsExempt(post.ID)) {
			service.Unexempt(post.ID);
			TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_Posts_UnexemptedSingleToast, post.ID));
		} else {
			service.Exempt(post);
			TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_Posts_ExemptedSingleToast, post.ID));
		}
	}

	private DelegateCommand<PostCardControl?>? toggleHidePostCommand;
	public IDelegateCommand ToggleHidePostCommand => toggleHidePostCommand ??= new(ToggleHidePost, c => c?.Post != null);
	private void ToggleHidePost(PostCardControl? card) {
		if (card?.Post == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card);
		if (targets.Count == 0) {
			return;
		}

		HiddenPostsService service = HiddenPostsService.Get(ModuleType);
		bool allHidden = targets.All(p => service.IsHidden(p.ID));

		if (allHidden) {
			int unhidden = service.UnhideMany(targets.Select(p => p.ID));
			if (unhidden > 0) {
				LocalizationService loc = LocalizationService.Instance;
				TabItem?.ParentViewModel.ShowToast(unhidden == 1
					? loc.Format(LocKeys.E621_Posts_UnhiddenSingleToast, targets[0].ID)
					: loc.Format(LocKeys.E621_Posts_UnhiddenMultipleToast, unhidden));
			}
			return;
		}

		int hiddenCount = service.HideMany(targets);
		if (targets.Count > 1 && IsMultiSelecting) {
			IsMultiSelecting = false;
		}
		if (hiddenCount > 0) {
			LocalizationService loc = LocalizationService.Instance;
			TabItem?.ParentViewModel.ShowToast(hiddenCount == 1
				? loc.Format(LocKeys.E621_Posts_HiddenSingleToast, targets[0].ID)
				: loc.Format(LocKeys.E621_Posts_HiddenMultipleToast, hiddenCount));
		}
	}

	internal void ToggleHidePostFromDetail(E621Post post) {
		if (post == null || post.ID <= 0) {
			return;
		}

		HiddenPostsService service = HiddenPostsService.Get(ModuleType);
		if (service.IsHidden(post.ID)) {
			service.Unhide(post.ID);
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_UnhiddenSingleToast, post.ID));
			return;
		}

		bool bypassHidden = TabItem != null && HiddenPostsService.ShouldBypassHiddenFilter(TabItem.Kind, TabItem.Tags);
		E621Post? nextPost = null;
		if (!bypassHidden) {
			IList<E621Post> list = NavigationPosts;
			int idx = -1;
			for (int i = 0; i < list.Count; i++) {
				if (list[i].ID == post.ID) {
					idx = i;
					break;
				}
			}

			if (idx >= 0) {
				if (idx + 1 < list.Count) {
					nextPost = list[idx + 1];
				} else if (idx - 1 >= 0) {
					nextPost = list[idx - 1];
				}
			}
		}

		service.Hide(post);
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_HiddenSingleToast, post.ID));

		if (!bypassHidden) {
			SyncCardsWithTagLists();
			if (nextPost != null && !service.IsHidden(nextPost.ID)) {
				ViewPostDetailDirect(nextPost);
			} else {
				QuitPostDetailView();
			}
		}
	}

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
				posts = await LoadPoolPageAsync(poolId, pageLimit, forceReload: reloadPageCount, token);
			} else if (TabItem.Kind == PostTabKind.Set && TabItem.SetId is int setId) {
				posts = await LoadSetPageAsync(setId, pageLimit, forceReload: reloadPageCount, token);
			} else if (TabItem.Kind == PostTabKind.Collection) {
				posts = await LoadCollectionPageAsync(pageLimit, forceReload: reloadPageCount, token);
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
		if (target == null) {
			try {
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

	private DelegateCommand<E621Post?>? viewPostDetailCommand;
	public ICommand ViewPostDetailCommand => viewPostDetailCommand ??= new DelegateCommand<E621Post?>(ViewPostDetail);
	private DelegateCommand<E621Post?>? viewPostDetailCommandDirect;
	public ICommand ViewPostDetailCommandDirect => viewPostDetailCommandDirect ??= new DelegateCommand<E621Post?>(ViewPostDetailDirect);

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

	private DelegateCommand? quitPostDetailViewCommand;
	public ICommand QuitPostDetailViewCommand => quitPostDetailViewCommand ??= new DelegateCommand(QuitPostDetailView);
	public void QuitPostDetailView() {
		E621Post? leaving = CurrentPost;
		CurrentPost = null;
		ScheduleRestoreGridFocusAfterDetailExit(leaving);
	}

	private void ScheduleRestoreGridFocusAfterDetailExit(E621Post? leaving) {
		if (DispatcherService?.Dispatcher is not { } dispatcher) {
			return;
		}

		void ApplyFocus(bool bringIntoView, bool guardExistingInput) {
			if (disposed || CurrentPost != null || PostsListBoxService?.Object is not { } listBox) {
				return;
			}
			if (guardExistingInput
				&& (ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
					|| LeftHandNavigationHelper.FindOpenContextMenu() != null)) {
				return;
			}

			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(listBox),
				reclaimFromOwnedWindow: true);

			if (listBox.IsVisible) {
				listBox.UpdateLayout();
			}

			PostCardControl? item = FindCard(leaving);
			if (item != null) {
				listBox.SetKeyboardCursorToItem(item, bringIntoView: bringIntoView, focusContainer: true);
			} else if (!listBox.EnsureKeyboardCursor(bringIntoView: false, focusContainer: true) && listBox.IsVisible) {
				listBox.Focusable = true;
				listBox.Focus();
				Keyboard.Focus(listBox);
			}
		}

		_ = dispatcher.BeginInvoke(() => ApplyFocus(bringIntoView: true, guardExistingInput: false), DispatcherPriority.Loaded);
		_ = dispatcher.BeginInvoke(() => ApplyFocus(bringIntoView: false, guardExistingInput: true), DispatcherPriority.Input);
	}

	internal PostCardControl? GetFocusedPostCard() {
		if (PostsListBoxService?.Object is not { } listBox) {
			return null;
		}
		if (listBox.GetKeyboardCursorItem() is PostCardControl current) {
			return current;
		}
		if (listBox.EnsureKeyboardCursor(bringIntoView: true, focusContainer: true)
			&& listBox.GetKeyboardCursorItem() is PostCardControl ensured) {
			return ensured;
		}
		return null;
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
			E621Post[] slice = await FetchOrderedIdsSliceAsync(ids, page, pageLimit, token);
			return (slice, slice.Length, null, null);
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

	internal bool TryAdvanceFromBottomByKeyboard(PostCardListBox listBox) {
		if (!IsInfiniteScrollMode) {
			return false;
		}

		if (listBox.ScrollViewer is { } sv) {
			LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
		}

		if (!HasMorePagesToAppend && !LastAppendFailed) {
			return false;
		}

		if (!IsInfiniteBatchPaused && !LastAppendFailed) {
			if (!IsAppendingPosts) {
				_ = AppendNextPageAsync(manualTrigger: false, advanceKeyboardCursorOnComplete: true);
			}
			return true;
		}

		if (ShowInfiniteScrollFooter) {
			IsFooterKeyboardFocused = true;
			if (listBox.ScrollViewer is { } viewer) {
				LeftHandNavigationHelper.ScrollToBottom(viewer);
			}
			return true;
		}

		return false;
	}

	internal bool TryStepUpFromFooterByKeyboard(PostCardListBox listBox) {
		if (!IsFooterKeyboardFocused) {
			return false;
		}
		IsFooterKeyboardFocused = false;
		if (listBox.KeyboardCursorIndex >= 0 && listBox.KeyboardCursorIndex < listBox.Items.Count) {
			listBox.SetKeyboardCursorIndex(listBox.KeyboardCursorIndex, bringIntoView: true, focusContainer: true);
		} else if (listBox.Items.Count > 0) {
			listBox.SetKeyboardCursorIndex(listBox.Items.Count - 1, bringIntoView: true, focusContainer: true);
		}
		return true;
	}

	internal bool OpenFocusedPost() {
		if (IsFooterKeyboardFocused && CanClickInfiniteScrollFooter) {
			_ = AppendNextPageAsync(manualTrigger: true, advanceKeyboardCursorOnComplete: true);
			return true;
		}
		if (GetFocusedPostCard() is { Post: { } post }) {
			ViewPostDetailDirect(post);
			return true;
		}
		return false;
	}

	internal bool ToggleSelectFocusedCard() {
		if (GetFocusedPostCard() is not { } card) {
			return false;
		}
		if (!IsMultiSelecting) {
			IsMultiSelecting = true;
		}
		card.IsSelected = !card.IsSelected;
		return true;
	}

	internal bool DownloadFocusedOrSelected() {
		if (IsMultiSelecting && SelectedItems.Count > 0 && CanDownloadSelected()) {
			DownloadSelected();
			return true;
		}
		if (GetFocusedPostCard() is { Post: { } post } && DownloadPostCommand.CanExecute(post)) {
			DownloadPostCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool CopyFocusedPostLink() {
		if (GetFocusedPostCard() is { Post: { } post } && CopyPostLinkCommand.CanExecute(post)) {
			CopyPostLinkCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool CopyFocusedPostImage() {
		if (GetFocusedPostCard() is { Post: { } post } && CopyPostImageCommand.CanExecute(post)) {
			CopyPostImageCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool OpenFocusedPostInBrowser() {
		if (GetFocusedPostCard() is { Post: { } post } && OpenPostInBrowserCommand.CanExecute(post)) {
			OpenPostInBrowserCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool OpenJumpPagePopup() {
		if (PaginationButtonPopupService?.Object is { } popup) {
			if (popup.SourceButton is { IsVisible: false } hiddenButton && Window.GetWindow(hiddenButton) is { } hostWin) {
				popup.PlacementTarget = hostWin;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
				popup.HorizontalOffset = Math.Max(16, (hostWin.ActualWidth - 420) * 0.5);
				popup.VerticalOffset = 24;
			} else if (popup.SourceButton != null) {
				popup.PlacementTarget = popup.SourceButton;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
				popup.VerticalOffset = 8;
			}
			popup.Show();
			return true;
		}
		return false;
	}

	internal bool OpenQuickFilterPopup() {
		if (QuickFilterButtonPopupService?.Object is { } popup) {
			if (popup.SourceButton is { IsVisible: false } hiddenButton && Window.GetWindow(hiddenButton) is { } hostWin) {
				popup.PlacementTarget = hostWin;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
				popup.HorizontalOffset = Math.Max(16, (hostWin.ActualWidth - 310) * 0.5);
				popup.VerticalOffset = 24;
			} else if (popup.SourceButton != null) {
				popup.PlacementTarget = popup.SourceButton;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
				popup.VerticalOffset = 8;
			}
			popup.Show();
			return true;
		}
		return false;
	}

	internal bool TryDismissOverlay() {
		if (IsCommonTagsOpen) {
			IsCommonTagsOpen = false;
			return true;
		}
		if (DownloadMode != DownloadMode.None) {
			DismissDownloadCommand.Execute(null);
			return true;
		}
		if (QuickFilterButtonPopupService?.Object is { IsOpen: true } quickFilterPopup) {
			quickFilterPopup.Hide();
			return true;
		}
		if (PaginationButtonPopupService?.Object is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}


	internal IList<E621Post> NavigationPosts => VisiblePosts.Count > 0 ? VisiblePosts : TabItem.Posts;

	private DelegateCommand? nextPostCommand;
	public IDelegateCommand NextPostCommand => nextPostCommand ??= new(NextPost, CanNextPost);
	public void NextPost() {
		if (!CanNextPost()) {
			return;
		}
		IList<E621Post> list = NavigationPosts;
		if (list.Count == 0) {
			return;
		}

		int index = -1;
		for (int i = 0; i < list.Count; i++) {
			if (list[i].ID == CurrentPost.ID) {
				index = i;
				break;
			}
		}
		int targetIndex = index + 1;
		if (targetIndex >= list.Count) {
			if (IsInfiniteScrollMode) {
				if (HasMorePagesToAppend) {
					_ = AdvanceToNextPostAcrossPageBoundaryAsync(CurrentPost.ID);
				} else if (!IsAppendingPosts) {
					TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_EndOfPosts));
				}
				return;
			}
			targetIndex = 0;
		}

		ViewPostDetailDirect(list[targetIndex]);
	}

	private async Task AdvanceToNextPostAcrossPageBoundaryAsync(int triggerPostId) {
		if (IsAppendingPosts) {
			return;
		}
		bool appended = await AppendNextPageAsync(manualTrigger: true);
		if (disposed || CurrentPost?.ID != triggerPostId) {
			return;
		}

		IList<E621Post> updated = NavigationPosts;
		int idx = -1;
		for (int i = 0; i < updated.Count; i++) {
			if (updated[i].ID == triggerPostId) {
				idx = i;
				break;
			}
		}

		if (appended && idx >= 0 && idx + 1 < updated.Count) {
			ViewPostDetailDirect(updated[idx + 1]);
		} else if (!HasMorePagesToAppend) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_EndOfPosts));
		}
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanNextPost() => CurrentPost != null && NavigationPosts.Count > 0;


	private DelegateCommand? previousPostCommand;
	public IDelegateCommand PreviousPostCommand => previousPostCommand ??= new(PreviousPost, CanPreviousPost);
	public void PreviousPost() {
		if (!CanPreviousPost()) {
			return;
		}
		IList<E621Post> list = NavigationPosts;
		if (list.Count == 0) {
			return;
		}

		int index = -1;
		for (int i = 0; i < list.Count; i++) {
			if (list[i].ID == CurrentPost.ID) {
				index = i;
				break;
			}
		}
		int targetIndex = index - 1;
		if (targetIndex < 0) {
			if (IsInfiniteScrollMode) {
				return;
			}
			targetIndex = list.Count - 1;
		}

		ViewPostDetailDirect(list[targetIndex]);
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanPreviousPost() => CurrentPost != null && NavigationPosts.Count > 0;




	private DelegateCommand? locateLastViewedCommand;
	public IDelegateCommand LocateLastViewedCommand => locateLastViewedCommand ??= new(LocateLastViewed, CanLocateLastViewed);
	private void LocateLastViewed() {
		if (CanLocateLastViewed()) {
			if (Items.FirstOrDefault(x => x.Post.ID == LastViewedPost.ID) is { } found) {
				PostsListBoxService?.Object?.SetKeyboardCursorToItem(found, bringIntoView: true, focusContainer: true);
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
			RequestUserRefresh(reloadPageCount: false, resetScroll: true, isSamePageRefresh: false);
			PaginationButtonPopupService?.Object?.Hide();
		}
	}
	private bool CanJump() => PaginationInputPage >= 1 && PaginationInputPage <= MaxNavigablePage;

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
			int pageLimit = ResolvePostsPerPage();
			bool limitMatchesLoadedTab = loadedPageLimit == pageLimit;
			DownloadMode = DownloadMode.CustomDownload;
			DownloadConfig = new CustomDownloadViewModel(TabItem.Api, pageLimit: pageLimit) {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				CurrentPage = CurrentPage,
				MaxPage = limitMatchesLoadedTab ? MaxPage : 0,
				IsMaxPageKnown = limitMatchesLoadedTab && IsMaxPageKnown,
				PoolId = TabItem.PoolId,
				SetId = TabItem.SetId,
				OrderedPostIds = TabItem.Pool?.PostIDs?.ToArray()
					?? TabItem.PostSet?.PostIds?.ToArray()
					?? (TabItem.PinnedPostIds.Count > 0 ? TabItem.PinnedPostIds.ToArray() : null),
			};
		}
	}
	private bool CanCustomDownload() => true;

	private DelegateCommand? dismissDownloadCommand;
	public IDelegateCommand DismissDownloadCommand => dismissDownloadCommand ??= new(DismissDownload);
	public void DismissDownload() {
		DownloadMode = DownloadMode.None;
		DownloadConfig = null;
		IsCommonTagsOpen = false;
	}

	private DelegateCommand? showCommonTagsCommand;
	public IDelegateCommand ShowCommonTagsCommand => showCommonTagsCommand ??= new(ShowCommonTags, CanShowCommonTags);
	private bool CanShowCommonTags() => SelectedItems.Count >= 1;
	private void ShowCommonTags() {
		E621Post[] selectedPosts = SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToArray();
		if (selectedPosts.Length == 0) {
			return;
		}

		CommonTags.Clear();
		foreach (CommonTagItem item in CommonTagsHelper.ComputeCommonTags(selectedPosts)) {
			CommonTags.Add(item);
		}

		lastCommonTagsPostCount = selectedPosts.Length;
		CommonTagsSummary = LocalizationService.Instance.Format(LocKeys.E621_CommonTags_SummaryFormat, CommonTags.Count, selectedPosts.Length);
		RaisePropertyChanged(() => HasCommonTags);
		searchCommonTagsCommand?.RaiseCanExecuteChanged();
		copyCommonTagsCommand?.RaiseCanExecuteChanged();
		IsCommonTagsOpen = true;
	}

	private DelegateCommand? closeCommonTagsCommand;
	public ICommand CloseCommonTagsCommand => closeCommonTagsCommand ??= new DelegateCommand(() => IsCommonTagsOpen = false);

	private DelegateCommand? selectAllCommonTagsCommand;
	public ICommand SelectAllCommonTagsCommand => selectAllCommonTagsCommand ??= new DelegateCommand(() => {
		foreach (CommonTagItem item in CommonTags) {
			item.IsSelected = true;
		}
	});

	private DelegateCommand? clearCommonTagsSelectionCommand;
	public ICommand ClearCommonTagsSelectionCommand => clearCommonTagsSelectionCommand ??= new DelegateCommand(() => {
		foreach (CommonTagItem item in CommonTags) {
			item.IsSelected = false;
		}
	});

	private DelegateCommand? copyCommonTagsCommand;
	public IDelegateCommand CopyCommonTagsCommand => copyCommonTagsCommand ??= new(CopyCommonTags, () => CommonTags.Count > 0);
	private void CopyCommonTags() {
		string[] tags = GetActiveCommonTagNames();
		if (tags.Length == 0) {
			return;
		}
		string.Join(" ", tags).CopyToClipboard();
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_CommonTags_CopiedToast, tags.Length));
	}

	private DelegateCommand? searchCommonTagsCommand;
	public IDelegateCommand SearchCommonTagsCommand => searchCommonTagsCommand ??= new(SearchCommonTags, () => CommonTags.Count > 0);
	private void SearchCommonTags() {
		string[] tags = GetActiveCommonTagNames();
		if (tags.Length == 0) {
			return;
		}
		IsCommonTagsOpen = false;
		TabItem?.ParentViewModel.SearchSubmit(tags);
	}

	private string[] GetActiveCommonTagNames() {
		string[] selected = CommonTags.Where(t => t.IsSelected).Select(t => t.Name).ToArray();
		return selected.Length > 0 ? selected : CommonTags.Select(t => t.Name).ToArray();
	}


	private DelegateCommand? openSettingsCommand;
	public IDelegateCommand OpenSettingsCommand => openSettingsCommand ??= new(OpenSettings);
	private void OpenSettings() => AppSettingsDialog.ShowOKCancel(this, null);

}
