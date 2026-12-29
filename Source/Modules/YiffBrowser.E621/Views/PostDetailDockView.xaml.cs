using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class PostDetailDockView : UserControl, INotifyPropertyChanged {
	public static readonly DependencyProperty IsKeyboardFocusedItemProperty = DependencyProperty.RegisterAttached(
		"IsKeyboardFocusedItem",
		typeof(bool),
		typeof(PostDetailDockView),
		new FrameworkPropertyMetadata(false)
	);

	public static bool GetIsKeyboardFocusedItem(DependencyObject obj) => (bool)obj.GetValue(IsKeyboardFocusedItemProperty);
	public static void SetIsKeyboardFocusedItem(DependencyObject obj, bool value) => obj.SetValue(IsKeyboardFocusedItemProperty, value);

	private FrameworkElement? keyboardFocusedTarget;
	private FrameworkElement? regionHostElement;
	private int focusedCommentIndex = -1;
	private bool isLoadMoreFocused;
	private bool isKeyboardModeActive;

	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public ModuleType? ModuleType {
		get => (ModuleType?)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType?),
		typeof(PostDetailDockView),
		new PropertyMetadata(null, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view) {
			if (view.IsLoaded) {
				view.SubscribeUserService();
			}
			view.Raise(nameof(EffectiveModuleType));
			view.RaiseCommentUi();
			view.LoadCommentsIfVisible();
		}
	}

	public ModuleType EffectiveModuleType => ModuleType ?? Enums.ModuleType.E621;

	public int SelectedTabIndex {
		get => (int)GetValue(SelectedTabIndexProperty);
		set => SetValue(SelectedTabIndexProperty, value);
	}

	public static readonly DependencyProperty SelectedTabIndexProperty = DependencyProperty.Register(
		nameof(SelectedTabIndex),
		typeof(int),
		typeof(PostDetailDockView),
		new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedTabIndexChanged)
	);

	private static void OnSelectedTabIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view) {
			view.Raise(nameof(ShowDescriptionRawToggle));
			view.Raise(nameof(ActiveDockReloadToolTip));
			view.Raise(nameof(CanReloadActiveDockTab));
		}
	}

	public int CommentsTabRequest {
		get => (int)GetValue(CommentsTabRequestProperty);
		set => SetValue(CommentsTabRequestProperty, value);
	}

	public static readonly DependencyProperty CommentsTabRequestProperty = DependencyProperty.Register(
		nameof(CommentsTabRequest),
		typeof(int),
		typeof(PostDetailDockView),
		new PropertyMetadata(0, OnCommentsTabRequestChanged)
	);

	private static void OnCommentsTabRequestChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view && (int)e.NewValue > 0 && !Equals(e.OldValue, e.NewValue)) {
			view.RequestCommentsTab();
		}
	}

	private bool selectCommentsPending;

	private void RequestCommentsTab() {
		selectCommentsPending = true;
		if (DataContext is PostDetailViewModel detail) {
			detail.EnsureRightDockVisible();
		}
		TrySelectCommentsTab();
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Loaded);
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Input);
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.ContextIdle);
	}

	private void TrySelectCommentsTab() {
		if (!selectCommentsPending || CommentsTab == null) {
			return;
		}

		CommentsTab.IsSelected = true;

		// Collapsed detail (or first layout) can reset TabControl back to Description.
		// Keep retrying until the dock is actually visible and the comments tab sticks.
		if (!IsVisible || ActualHeight < 1 || !CommentsTab.IsSelected) {
			return;
		}

		selectCommentsPending = false;
		LoadCommentsIfVisible();
	}

	public E621Post Post {
		get => (E621Post)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(PostDetailDockView),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view) {
			CancelAndDisposeCts(ref view.dock_reload_cts);
			view.isReloadingDockMetadata = false;
			view.isDescriptionRawMode = false;
			view.Raise(nameof(Description));
			view.Raise(nameof(RawDescription));
			view.Raise(nameof(HasDescription));
			view.Raise(nameof(ShowDescriptionRawToggle));
			view.Raise(nameof(IsDescriptionRawMode));
			view.Raise(nameof(SourceTitle));
			view.Raise(nameof(SourceURLs));
			view.Raise(nameof(ActiveDockReloadToolTip));
			view.RaiseRelationsUi();
			view.commentsLoadedForPostId = 0;
			view.ClearComments();
			view.UpdateRelations();
			view.UpdatePalette();
			view.LoadCommentsIfVisible();
		}
	}

	internal void RefreshFromCurrentPostMetadata(bool reloadRelationsAndComments) {
		Raise(nameof(Description));
		Raise(nameof(RawDescription));
		Raise(nameof(HasDescription));
		Raise(nameof(ShowDescriptionRawToggle));
		Raise(nameof(SourceTitle));
		Raise(nameof(SourceURLs));
		Raise(nameof(DisplayCommentCount));
		Raise(nameof(HasDisplayCommentCount));
		UpdatePalette();

		if (reloadRelationsAndComments) {
			UpdateRelations();
			commentsLoadedForPostId = 0;
			knownExactMaxCommentsPage = null;
			if (CommentsTab is { IsSelected: true }) {
				int pageToLoad = IsCommentsPaginatorMode ? CommentsCurrentPage : 1;
				_ = LoadCommentsPageAsync(targetPage: pageToLoad, replace: true, resetScroll: false);
			} else {
				ClearComments();
			}
		}
	}

	public string Description => Post?.Description.NotBlankCheck() ?? LocalizationService.Instance.GetString(LocKeys.E621_DockView_NoDescription);
	public string RawDescription => Post?.Description ?? string.Empty;
	public bool HasDescription => Post?.Description.IsNotBlank() == true;
	public bool ShowDescriptionRawToggle => SelectedTabIndex == 0 && HasDescription;

	private bool isDescriptionRawMode;
	public bool IsDescriptionRawMode {
		get => isDescriptionRawMode;
		set {
			if (isDescriptionRawMode != value) {
				isDescriptionRawMode = value;
				Raise(nameof(IsDescriptionRawMode));
			}
		}
	}
	public string[] SourceURLs => Post?.Sources?.ToArray() ?? [];

	public string SourceTitle {
		get {
			LocalizationService loc = LocalizationService.Instance;
			if (SourceURLs.IsEmpty()) {
				return loc.GetString(LocKeys.E621_DockView_NoSource);
			} else if (SourceURLs.Length == 1) {
				return loc.GetString(LocKeys.E621_DockView_Source);
			} else {
				return loc.GetString(LocKeys.E621_DockView_Sources);
			}
		}
	}

	private readonly CommentLoadMoreFooterItem loadMoreFooterItem = new();

	public ObservableCollection<E621CommentViewModel> Comments { get; } = [];
	public CompositeCollection CommentListItems { get; }
	public ObservableCollection<RelationNeighborItem> ParentItems { get; } = [];
	public ObservableCollection<RelationNeighborItem> ChildItems { get; } = [];
	public ObservableCollection<PoolChipItem> PoolItems { get; } = [];
	public ObservableCollection<PaletteSwatch> PaletteSwatches { get; } = [];

	public bool HasPalette => PaletteSwatches.Count > 0;

	public string? PaletteCopiedHint {
		get => paletteCopiedHint;
		private set {
			if (paletteCopiedHint != value) {
				paletteCopiedHint = value;
				Raise(nameof(PaletteCopiedHint));
			}
		}
	}
	private string? paletteCopiedHint;
	private CancellationTokenSource? palette_cts;
	private DispatcherTimer? paletteHintTimer;

	public bool HasComments => Comments.Count > 0;
	public bool IsCommentsEmpty => !LoadingStatus.ShowLoading && Comments.Count == 0 && string.IsNullOrEmpty(LoadingStatus.ErrorMessage);
	public int DisplayCommentCount => Math.Max(Post?.CommentCount ?? 0, Comments.Count);
	public bool HasDisplayCommentCount => DisplayCommentCount > 0;
	public bool IsLoggedIn => ModuleType is ModuleType moduleType && E621UserService.GetUserService(moduleType).LoggedInUser != null;
	public bool HasMoreComments { get; private set; }
	public bool IsLoadingComments => isLoadingComments;
	public bool IsNotLoadingComments => !isLoadingComments;
	public bool IsLoadingMoreComments => isLoadingMoreComments;
	public bool IsNotLoadingMoreComments => !isLoadingMoreComments;
	public string LoadMoreCommentsText {
		get {
			if (isLoadingMoreComments) {
				return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadingMoreComments);
			}
			if (lastCommentLoadMoreFailed) {
				return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreCommentsRetry);
			}
			return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreComments);
		}
	}

	public static ListPaginationMode EffectiveCommentsPaginationMode =>
		AppSettingsService.Instance?.Model.CommentsPaginationMode ?? ListPaginationMode.Paginator;

	public static int EffectiveCommentPageSize =>
		AppSettingsModel.NormalizeCommentsPerPage(AppSettingsService.Instance?.Model.CommentsPerPage ?? AppSettingsModel.DefaultCommentsPerPage);

	public bool IsCommentsPaginatorMode => EffectiveCommentsPaginationMode == ListPaginationMode.Paginator;
	public bool IsCommentsInfiniteScrollMode => EffectiveCommentsPaginationMode == ListPaginationMode.InfiniteScroll;

	public int CommentsCurrentPage => Math.Max(1, commentsCurrentPage);

	public int CommentsMaxPage => CalculateCommentsMaxPage(
		Post?.CommentCount ?? 0,
		loadedCommentPageSize > 0 ? loadedCommentPageSize : EffectiveCommentPageSize,
		CommentsCurrentPage,
		knownExactMaxCommentsPage,
		lastCommentsBatchWasFull);

	public double CommentsMaxPageDouble => Math.Max(1, CommentsMaxPage);

	public int CommentsPaginatorIndex {
		get => CommentsCurrentPage;
		set {
			int clamped = Math.Clamp(value, 1, Math.Max(1, CommentsMaxPage));
			if (commentsCurrentPage != clamped) {
				commentsCurrentPage = clamped;
				commentsJumpInputPage = clamped;
				RaiseCommentUi();
			}
		}
	}

	public int CommentsJumpInputPage {
		get => commentsJumpInputPage;
		set {
			int clamped = Math.Clamp(value, 1, Math.Max(1, CommentsMaxPage));
			if (commentsJumpInputPage != clamped) {
				commentsJumpInputPage = clamped;
				Raise(nameof(CommentsJumpInputPage));
				Raise(nameof(CanJumpCommentsPage));
			}
		}
	}

	public bool CanGoPreviousCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsCurrentPage > 1;
	public bool CanGoNextCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsCurrentPage < CommentsMaxPage;
	public bool CanJumpCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsJumpInputPage >= 1 && CommentsJumpInputPage <= CommentsMaxPage;

	public bool ShowCommentsPaginatorBar =>
		IsCommentsPaginatorMode
		&& (HasComments || isLoadingComments)
		&& (CommentsMaxPage > 1 || CommentsCurrentPage > 1);

	public string CommentsPageButtonText =>
		(Post?.CommentCount ?? 0) > 0 || knownExactMaxCommentsPage.HasValue
			? LocalizationService.Instance.Format(LocKeys.E621_DockView_CommentsPageFormat, CommentsCurrentPage, CommentsMaxPage)
			: LocalizationService.Instance.Format(LocKeys.E621_DockView_CommentsPageUnknownMaxFormat, CommentsCurrentPage);

	internal static int CalculateCommentsMaxPage(
		int postCommentCount,
		int pageSize,
		int currentPage,
		int? knownExactMaxPage,
		bool lastPageWasFull
	) {
		int normalizedSize = Math.Max(1, pageSize);
		int current = Math.Max(1, currentPage);
		if (knownExactMaxPage is int exact and >= 1) {
			return Math.Min(E621API.MaxNumberedPages, Math.Max(1, exact));
		}

		if (postCommentCount > 0) {
			int estimated = (int)Math.Ceiling(postCommentCount / (double)normalizedSize);
			if (lastPageWasFull && current >= estimated && postCommentCount < current * normalizedSize) {
				return Math.Clamp(current + 1, 1, E621API.MaxNumberedPages);
			}
			return Math.Clamp(Math.Max(current, estimated), 1, E621API.MaxNumberedPages);
		}

		return Math.Clamp(current + (lastPageWasFull ? 1 : 0), 1, E621API.MaxNumberedPages);
	}

	public bool CanPostComment => IsLoggedIn && DraftComment.IsNotBlank() && !isPostingComment;

	private string draftComment = string.Empty;
	public string DraftComment {
		get => draftComment;
		set {
			if (draftComment == value) {
				return;
			}

			draftComment = value;
			Raise(nameof(DraftComment));
			Raise(nameof(CanPostComment));
		}
	}

	private string? commentPostError;
	public string? CommentPostError {
		get => commentPostError;
		set {
			commentPostError = value;
			Raise(nameof(CommentPostError));
		}
	}

	public bool HasRelations => ParentItems.Count > 0 || ChildItems.Count > 0;
	public bool HasPools => PoolItems.Count > 0;
	public bool IsRelationsCompletelyEmpty => !RelationsLoadingStatus.ShowLoading && !HasRelations && !HasPools;
	public bool ShowNoParentChildrenInline => !RelationsLoadingStatus.ShowLoading && !HasRelations && HasPools;

	private void RaiseRelationsUi() {
		Raise(nameof(HasRelations));
		Raise(nameof(HasPools));
		Raise(nameof(IsRelationsCompletelyEmpty));
		Raise(nameof(ShowNoParentChildrenInline));
		Raise(nameof(CanReloadActiveDockTab));
	}

	public string ActiveDockReloadToolTip => LocalizationService.Instance.GetString(SelectedTabIndex switch {
		1 => LocKeys.E621_DockView_ReloadCommentsToolTip,
		2 => LocKeys.E621_DockView_ReloadRelationsToolTip,
		_ => LocKeys.E621_DockView_ReloadDescriptionToolTip,
	});

	public bool CanReloadActiveDockTab => Post is { ID: > 0 } && ModuleType != null && !isReloadingDockMetadata && SelectedTabIndex switch {
		1 => !isLoadingComments,
		2 => !RelationsLoadingStatus.ShowLoading,
		_ => true,
	};

	public LoadingStatus LoadingStatus { get; } = new();
	public LoadingStatus RelationsLoadingStatus { get; } = new();

	private CancellationTokenSource? comment_cts;
	private CancellationTokenSource? relations_cts;
	private CancellationTokenSource? dock_reload_cts;
	private bool isReloadingDockMetadata;
	private E621UserService? subscribedUserService;
	private IEventAggregator? subscribedEventAggregator;
	private int commentsStartPage = 1;
	private int commentsEndPage;
	private int commentsCurrentPage = 1;
	private int commentsJumpInputPage = 1;
	private int? knownExactMaxCommentsPage;
	private bool lastCommentsBatchWasFull;
	private bool lastCommentLoadMoreFailed;
	private ListPaginationMode loadedCommentsMode = ListPaginationMode.Paginator;
	private int loadedCommentPageSize = AppSettingsModel.DefaultCommentsPerPage;
	private bool isPostingComment;
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(PostDetailDockView));

	private void SubscribeUserService() {
		E621UserService? target = ModuleType is ModuleType moduleType ? E621UserService.GetUserService(moduleType) : null;
		if (ReferenceEquals(subscribedUserService, target)) {
			return;
		}
		UnsubscribeUserService();
		subscribedUserService = target;
		if (subscribedUserService != null) {
			subscribedUserService.LoginChanged += OnUserLoginChanged;
		}
	}

	private void UnsubscribeUserService() {
		if (subscribedUserService != null) {
			subscribedUserService.LoginChanged -= OnUserLoginChanged;
			subscribedUserService = null;
		}
	}

	private void OnUserLoginChanged(E621User? user, E621Post? avatar) => RaiseCommentUi();

	private static void CancelAndDisposeCts(ref CancellationTokenSource? cts) {
		if (cts is { } oldCts) {
			cts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	private void DockTabs_SelectionChanged(object sender, SelectionChangedEventArgs e) {
		if (!ReferenceEquals(e.OriginalSource, sender)) {
			return;
		}
		if (selectCommentsPending && CommentsTab is { IsSelected: false }) {
			Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Input);
		}
		LoadCommentsIfVisible();
		ClearCursorElementOnly();
		Raise(nameof(ShowDescriptionRawToggle));
		Raise(nameof(ActiveDockReloadToolTip));
		Raise(nameof(CanReloadActiveDockTab));
		focusedCommentIndex = -1;
		isLoadMoreFocused = false;
		if (isKeyboardModeActive) {
			Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive) {
					EnsureRegionKeyboardFocus();
					EnsureCursorForActiveTab();
				}
			}, DispatcherPriority.Loaded);
		}
	}

	private int commentsLoadedForPostId;

	private void LoadCommentsIfVisible() {
		if (CommentsTab is { IsSelected: true }) {
			LoadComments();
		}
	}

	private void ClearComments() {
		CancelAndDisposeCts(ref comment_cts);
		foreach (E621CommentViewModel item in Comments) {
			item.Dispose();
		}
		Comments.Clear();
		commentsStartPage = 1;
		commentsEndPage = 0;
		commentsCurrentPage = 1;
		commentsJumpInputPage = 1;
		knownExactMaxCommentsPage = null;
		lastCommentsBatchWasFull = false;
		lastCommentLoadMoreFailed = false;
		SetHasMoreComments(false);
		CommentPostError = null;
		DraftComment = string.Empty;
		LoadingStatus.Done();
		RaiseCommentUi();
	}

	private void SetHasMoreComments(bool value) {
		bool showFooter = value && IsCommentsInfiniteScrollMode;
		HasMoreComments = showFooter;
		if (showFooter) {
			if (!CommentListItems.Contains(loadMoreFooterItem)) {
				CommentListItems.Add(loadMoreFooterItem);
			}
		} else {
			isLoadMoreFocused = false;
			if (CommentListItems.Contains(loadMoreFooterItem)) {
				CommentListItems.Remove(loadMoreFooterItem);
			}
		}
	}

	private void RaiseCommentUi() {
		Raise(nameof(HasComments));
		Raise(nameof(IsCommentsEmpty));
		Raise(nameof(DisplayCommentCount));
		Raise(nameof(HasDisplayCommentCount));
		Raise(nameof(IsLoggedIn));
		Raise(nameof(HasMoreComments));
		Raise(nameof(IsLoadingComments));
		Raise(nameof(IsNotLoadingComments));
		Raise(nameof(IsLoadingMoreComments));
		Raise(nameof(IsNotLoadingMoreComments));
		Raise(nameof(LoadMoreCommentsText));
		Raise(nameof(IsCommentsPaginatorMode));
		Raise(nameof(IsCommentsInfiniteScrollMode));
		Raise(nameof(CommentsCurrentPage));
		Raise(nameof(CommentsMaxPage));
		Raise(nameof(CommentsMaxPageDouble));
		Raise(nameof(CommentsPaginatorIndex));
		Raise(nameof(CommentsJumpInputPage));
		Raise(nameof(CanGoPreviousCommentsPage));
		Raise(nameof(CanGoNextCommentsPage));
		Raise(nameof(CanJumpCommentsPage));
		Raise(nameof(ShowCommentsPaginatorBar));
		Raise(nameof(CommentsPageButtonText));
		Raise(nameof(CanPostComment));
		Raise(nameof(CanReloadActiveDockTab));
	}

	private async void LoadComments() {
		if (ModuleType is null || Post is null) {
			return;
		}

		if (commentsLoadedForPostId == Post.ID) {
			RaiseCommentUi();
			return;
		}

		await LoadCommentsPageAsync(targetPage: 1, replace: true);
	}

	private async void LoadMoreComments_Click(object sender, RoutedEventArgs e) {
		if (IsCommentsInfiniteScrollMode && HasMoreComments && !isLoadingComments) {
			await LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
		}
	}

	private void CommentsListBox_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		if (!IsCommentsInfiniteScrollMode || !HasMoreComments || isLoadingComments || lastCommentLoadMoreFailed) {
			return;
		}
		if (e.VerticalChange <= 0 || e.ExtentHeight <= 0) {
			return;
		}
		const double threshold = 160.0;
		if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - threshold) {
			_ = LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
		}
	}

	private async void CommentsPrevPage_Click(object sender, RoutedEventArgs e) {
		if (CanGoPreviousCommentsPage) {
			await NavigateCommentsPageAsync(CommentsCurrentPage - 1);
		}
	}

	private async void CommentsNextPage_Click(object sender, RoutedEventArgs e) {
		if (CanGoNextCommentsPage) {
			await NavigateCommentsPageAsync(CommentsCurrentPage + 1);
		}
	}

	private async void CommentsPaginationControl_PageUpdated(object sender, HandyControl.Data.FunctionEventArgs<int> e) {
		if (IsCommentsPaginatorMode && !isLoadingComments && e.Info >= 1) {
			CommentsPaginationPopup?.Hide();
			await NavigateCommentsPageAsync(e.Info);
		}
	}

	private async void CommentsJumpPage_Click(object sender, RoutedEventArgs e) {
		if (CanJumpCommentsPage) {
			int target = CommentsJumpInputPage;
			CommentsPaginationPopup?.Hide();
			await NavigateCommentsPageAsync(target);
		}
	}

	private async Task NavigateCommentsPageAsync(int page) {
		int clamped = Math.Clamp(page, 1, Math.Max(1, CommentsMaxPage));
		await LoadCommentsPageAsync(targetPage: clamped, replace: true, resetScroll: true);
	}

	private void ResetCommentsScrollToTop() {
		if (CommentsListBox == null) {
			return;
		}
		ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
		if (sv != null) {
			LeftHandNavigationHelper.ScrollToTop(sv);
		} else if (Comments.Count > 0) {
			CommentsListBox.ScrollIntoView(Comments[0]);
		}
	}

	private bool isLoadingComments;
	private bool isLoadingMoreComments;

	private async Task LoadCommentsPageAsync(int targetPage, bool replace, bool resetScroll = false) {
		E621Post? targetPost = Post;
		if (ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		CancelAndDisposeCts(ref comment_cts);
		CancellationTokenSource newCts = new();
		comment_cts = newCts;
		CancellationToken token = newCts.Token;

		int pageSize = EffectiveCommentPageSize;
		ListPaginationMode activeMode = EffectiveCommentsPaginationMode;
		int requestedPage = Math.Max(1, targetPage);
		int previousCount = Comments.Count;
		bool wasFocusedOnLoadMore = !replace && isKeyboardModeActive && isLoadMoreFocused;
		isLoadingComments = true;
		isLoadingMoreComments = !replace;
		lastCommentLoadMoreFailed = false;
		try {
			if (replace) {
				LoadingStatus.Initialize();
			}
			RaiseCommentUi();

			if (replace) {
				foreach (E621CommentViewModel item in Comments) {
					item.Dispose();
				}
				Comments.Clear();
				focusedCommentIndex = -1;
				commentsStartPage = requestedPage;
				commentsEndPage = 0;
				commentsCurrentPage = requestedPage;
				commentsJumpInputPage = requestedPage;
				SetHasMoreComments(false);
				if (resetScroll) {
					ResetCommentsScrollToTop();
				}
			}

			E621Comment[] comments = await E621API.GetAPI(moduleType)
				.GetCommentsAsync(targetPost.ID, requestedPage, pageSize, token);

			token.ThrowIfCancellationRequested();
			if (!ReferenceEquals(Post, targetPost) || ModuleType != moduleType) {
				return;
			}

			// If Paginator jumped past stale deleted comments, step back to the actual final page.
			if (replace && requestedPage > 1 && comments.Length == 0) {
				knownExactMaxCommentsPage = requestedPage - 1;
				isLoadingComments = false;
				isLoadingMoreComments = false;
				await LoadCommentsPageAsync(targetPage: requestedPage - 1, replace: true, resetScroll: resetScroll);
				return;
			}

			// Comments posted meanwhile shift page offsets, so the next page can repeat entries.
			HashSet<int> known = [.. Comments.Select(c => c.Comment.Id)];
			foreach (E621Comment item in comments) {
				if (known.Add(item.Id)) {
					Comments.Add(CreateCommentViewModel(item, moduleType, targetPost.UploaderId));
				}
			}

			loadedCommentsMode = activeMode;
			loadedCommentPageSize = pageSize;
			commentsEndPage = requestedPage;
			commentsCurrentPage = requestedPage;
			commentsJumpInputPage = requestedPage;
			lastCommentsBatchWasFull = comments.Length >= pageSize;
			if (comments.Length < pageSize) {
				knownExactMaxCommentsPage = comments.Length == 0 && requestedPage > 1
					? requestedPage - 1
					: requestedPage;
			}

			bool moreAvailable = comments.Length >= pageSize
				&& (!knownExactMaxCommentsPage.HasValue || requestedPage < knownExactMaxCommentsPage.Value);
			SetHasMoreComments(moreAvailable);

			int minimumObservedTotal = replace
				? ((requestedPage - 1) * pageSize) + comments.Length
				: Comments.Count;
			if (targetPost.CommentCount < minimumObservedTotal) {
				targetPost.CommentCount = minimumObservedTotal;
			}

			if (!token.IsCancellationRequested) {
				commentsLoadedForPostId = targetPost.ID;
				if (replace) {
					LoadingStatus.Done();
					if (resetScroll) {
						_ = Dispatcher.BeginInvoke(ResetCommentsScrollToTop, DispatcherPriority.Loaded);
					}
				}
				RaiseCommentUi();
				if (wasFocusedOnLoadMore && Comments.Count > previousCount) {
					isLoadMoreFocused = false;
					_ = Dispatcher.BeginInvoke(() => {
						if (isKeyboardModeActive && SelectedTabIndex == 1 && Comments.Count > previousCount) {
							FocusCommentAtIndex(previousCount);
						}
					}, DispatcherPriority.Loaded);
				} else if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex < 0 && !isLoadMoreFocused && Comments.Count > 0) {
					_ = Dispatcher.BeginInvoke(() => {
						if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex < 0 && !isLoadMoreFocused && Comments.Count > 0) {
							EnsureCommentsCursor();
						}
					}, DispatcherPriority.Loaded);
				}
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				if (replace) {
					LoadingStatus.ErrorClose(ex);
				} else {
					lastCommentLoadMoreFailed = true;
					GetMainViewModel()?.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreFailedToast));
				}
				Log.Error(ex, "Failed to load comments");
				RaiseCommentUi();
			}
		} finally {
			if (ReferenceEquals(comment_cts, newCts)) {
				isLoadingComments = false;
				isLoadingMoreComments = false;
				RaiseCommentUi();
			}
		}
	}

	private async void PostComment_Click(object sender, RoutedEventArgs e) {
		E621Post? targetPost = Post;
		if (!CanPostComment || ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		string body = DraftComment.Trim();
		isPostingComment = true;
		CommentPostError = null;
		Raise(nameof(CanPostComment));
		try {
			E621Comment? created = await E621API.GetAPI(moduleType)
				.PostCommentAsync(targetPost.ID, body);
			if (created == null) {
				if (ReferenceEquals(Post, targetPost)) {
					CommentPostError = LocalizationService.Instance.GetString(LocKeys.E621_DockView_PostCommentFailed);
				}
				return;
			}

			targetPost.CommentCount = Math.Max(targetPost.CommentCount + 1, ReferenceEquals(Post, targetPost) ? Comments.Count + 1 : targetPost.CommentCount + 1);
			if (ReferenceEquals(Post, targetPost)) {
				Comments.Insert(0, CreateCommentViewModel(created, moduleType, targetPost.UploaderId));
				DraftComment = string.Empty;
				RaiseCommentUi();
			}
		} catch (Exception ex) {
			if (ReferenceEquals(Post, targetPost)) {
				CommentPostError = ex.Message;
			}
			Log.Error(ex, "Failed to post comment");
		} finally {
			isPostingComment = false;
			Raise(nameof(CanPostComment));
		}
	}

	private async void UpdateRelations() {
		ParentItems.Clear();
		ChildItems.Clear();
		PoolItems.Clear();
		RaiseRelationsUi();

		// Snapshot before any await: Post is a DP and can become null while we load
		// (switch post / close detail), which used to NRE on the continuation.
		E621Post? post = Post;
		if (ModuleType is null || post is null) {
			return;
		}

		foreach (int poolId in post.Pools ?? []) {
			PoolItems.Add(new PoolChipItem(poolId));
		}
		RaiseRelationsUi();

		CancelAndDisposeCts(ref relations_cts);
		CancellationTokenSource cts = new();
		relations_cts = cts;
		CancellationToken token = cts.Token;

		try {
			RelationsLoadingStatus.Initialize();
			RaiseRelationsUi();
			E621API api = E621API.GetAPI(ModuleType.Value);

			int? parentId = post.Relationships?.ParentId is int pid and > 0 ? pid : null;
			List<int> childIds = (post.Relationships?.Children ?? [])
				.Where(id => id is int and > 0)
				.Select(id => id!.Value)
				.ToList();

			List<int> ids = [];
			if (parentId is int p) {
				ids.Add(p);
			}
			ids.AddRange(childIds);

			if (ids.Count == 0) {
				RelationsLoadingStatus.Done();
				RaiseRelationsUi();
				return;
			}

			E621Post[] posts = await api.GetPostsByIdsAsync(ids, token);
			token.ThrowIfCancellationRequested();

			// User already moved on to another post — drop this result.
			if (!ReferenceEquals(Post, post)) {
				return;
			}

			Dictionary<int, E621Post> map = posts
				.GroupBy(p => p.ID)
				.ToDictionary(g => g.Key, g => g.First());

			if (parentId is int resolvedParent && map.TryGetValue(resolvedParent, out E621Post? parentPost)) {
				ParentItems.Add(new RelationNeighborItem(parentPost, RelationNodeRole.Parent));
			}
			foreach (int cid in childIds) {
				if (map.TryGetValue(cid, out E621Post? childPost)) {
					ChildItems.Add(new RelationNeighborItem(childPost, RelationNodeRole.Child));
				}
			}

			RelationsLoadingStatus.Done();
			RaiseRelationsUi();
			if (isKeyboardModeActive && SelectedTabIndex == 2 && keyboardFocusedTarget == null) {
				_ = Dispatcher.BeginInvoke(() => {
					if (isKeyboardModeActive && SelectedTabIndex == 2 && keyboardFocusedTarget == null) {
						EnsureCursorForActiveTab();
					}
				}, DispatcherPriority.Loaded);
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested) {
				RelationsLoadingStatus.Error(ex.Message);
				RaiseRelationsUi();
				Debug.WriteLine(ex);
			}
		}
	}

	private async void ReloadActiveDockTab_Click(object sender, RoutedEventArgs e) => await ReloadActiveDockTabAsync();

	internal async Task ReloadActiveDockTabAsync() {
		E621Post? targetPost = Post;
		if (targetPost is not { ID: > 0 } || ModuleType is not ModuleType moduleType || !CanReloadActiveDockTab) {
			return;
		}

		if (SelectedTabIndex == 1) {
			commentsLoadedForPostId = 0;
			knownExactMaxCommentsPage = null;
			int pageToLoad = IsCommentsPaginatorMode ? CommentsCurrentPage : 1;
			await LoadCommentsPageAsync(targetPage: pageToLoad, replace: true, resetScroll: false);
			return;
		}

		int activeTabAtStart = SelectedTabIndex;
		CancelAndDisposeCts(ref dock_reload_cts);
		CancellationTokenSource cts = new();
		dock_reload_cts = cts;
		isReloadingDockMetadata = true;
		Raise(nameof(CanReloadActiveDockTab));

		try {
			E621Post? fresh = await E621API.GetAPI(moduleType).GetPostAsync(targetPost.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, targetPost)) {
				return;
			}

			if (fresh != null) {
				if (ResolveDetailViewModel() is { } detailVm) {
					detailVm.ApplyFreshPostMetadata(targetPost, fresh, reloadDockTabs: false, reloadMedia: false);
				} else {
					targetPost.ApplyRefreshedFrom(fresh);
					RefreshFromCurrentPostMetadata(reloadRelationsAndComments: false);
				}
			}

			if (activeTabAtStart == 2 || SelectedTabIndex == 2) {
				UpdateRelations();
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!cts.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				if (activeTabAtStart == 2 || SelectedTabIndex == 2) {
					UpdateRelations();
				} else {
					GetMainViewModel()?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadPostFailedToast, targetPost.ID));
				}
			}
			Log.Warn(ex, "Failed to reload post detail dock metadata");
		} finally {
			if (ReferenceEquals(dock_reload_cts, cts)) {
				dock_reload_cts = null;
				isReloadingDockMetadata = false;
				Raise(nameof(CanReloadActiveDockTab));
			}
			cts.Dispose();
		}
	}

	private PostDetailViewModel? ResolveDetailViewModel() {
		if (DataContext is PostDetailViewModel direct) {
			return direct;
		}

		for (DependencyObject? current = this; current != null; current = ViewHelper.GetParent(current)) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm;
			}
		}
		return null;
	}

	private E621MainViewModel? GetMainViewModel() {
		if (DataContext is PostDetailViewModel detail) {
			return detail.ParentViewModel?.TabItem.ParentViewModel;
		}

		for (DependencyObject? current = this; current != null; current = ViewHelper.GetParent(current)) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm.ParentViewModel?.TabItem.ParentViewModel;
			}
		}
		return null;
	}

	private void OpenRelationsGraph_Click(object sender, RoutedEventArgs e) {
		if (Post == null) {
			return;
		}
		GetMainViewModel()?.OpenRelationsTab(Post.ID);
	}

	private void RelationNeighbor_Click(object sender, MouseButtonEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationNeighborItem item } && item.Post.ID > 0) {
			GetMainViewModel()?.OpenRelationsTab(item.Post.ID);
		}
	}

	private void RelationNeighbor_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationNeighborItem item } anchor && item.Post.ID > 0) {
			OpenRelationNeighborContextMenu(item, anchor);
			e.Handled = true;
		}
	}

	private void OpenRelationNeighborContextMenu(RelationNeighborItem item, FrameworkElement? anchor) {
		LocalizationService loc = LocalizationService.Instance;
		E621Post post = item.Post;
		ModuleType moduleType = EffectiveModuleType;
		E621MainViewModel? mainVm = GetMainViewModel();
		PostsViewModel? postsVm = ResolveDetailViewModel()?.ParentViewModel;
		ContextMenu menu = new();

		MenuItem openGraphItem = new() { Header = loc.GetString(LocKeys.E621_DockView_OpenRelationsGraph) };
		IconExtension.SetIcon(openGraphItem, IconNameEnum.Organization_Regular);
		openGraphItem.Click += (_, _) => mainVm?.OpenRelationsTab(post.ID);
		menu.Items.Add(openGraphItem);

		MenuItem openTabItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInNewTab) };
		IconExtension.SetIcon(openTabItem, IconNameEnum.TabAdd_Regular);
		openTabItem.Click += (_, _) => {
			if (postsVm != null) {
				postsVm.OpenPostInNewTab(post, activate: true);
			} else {
				mainVm?.OpenPostByIdTab(post.ID);
			}
		};
		menu.Items.Add(openTabItem);

		if (postsVm != null) {
			MenuItem openBgTabItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInBackgroundTab) };
			IconExtension.SetIcon(openBgTabItem, IconNameEnum.TabAdd_Regular);
			openBgTabItem.Click += (_, _) => postsVm.OpenPostInNewTab(post, activate: false);
			menu.Items.Add(openBgTabItem);
		}

		menu.Items.Add(new Separator());

		MenuItem copyImageItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyImage) };
		IconExtension.SetIcon(copyImageItem, IconNameEnum.Image_Regular);
		copyImageItem.Click += (_, _) => _ = PostImageClipboardHelper.CopyPostImageAsync(post, msg => mainVm?.ShowToast(msg));
		menu.Items.Add(copyImageItem);

		MenuItem copyLinkItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyPostLink) };
		IconExtension.SetIcon(copyLinkItem, IconNameEnum.Link_Regular);
		copyLinkItem.Click += (_, _) => {
			post.GetPostLink(moduleType).CopyToClipboard();
			mainVm?.ShowToast(loc.GetString(LocKeys.E621_Header_CopiedPostUrlToast));
		};
		menu.Items.Add(copyLinkItem);

		MenuItem copyIdItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyPostId) };
		IconExtension.SetIcon(copyIdItem, IconNameEnum.Copy_Regular);
		copyIdItem.Click += (_, _) => {
			post.ID.ToString().CopyToClipboard();
			mainVm?.ShowToast(loc.Format(LocKeys.E621_Header_CopiedPostIdToast, post.ID));
		};
		menu.Items.Add(copyIdItem);

		if (postsVm != null && postsVm.DownloadPostCommand.CanExecute(post)) {
			menu.Items.Add(new Separator());
			MenuItem downloadItem = new() { Header = loc.GetString(LocKeys.E621_Posts_QuickDownload) };
			IconExtension.SetIcon(downloadItem, IconNameEnum.ArrowDownload_Regular);
			downloadItem.Click += (_, _) => postsVm.DownloadPostCommand.Execute(post);
			menu.Items.Add(downloadItem);
		}

		AttachRefocusOnMenuClosed(menu);
		menu.PlacementTarget = anchor ?? (FrameworkElement)RelationsScrollViewer;
		menu.Placement = PlacementMode.Left;
		menu.IsOpen = true;
		_ = menu.Dispatcher.BeginInvoke(() => {
			LeftHandNavigationHelper.TryHandleOpenContextMenu(menu, ShortcutActions.NavDown);
		}, DispatcherPriority.Input);
	}

	private void PoolChip_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: PoolChipItem chip }) {
			GetMainViewModel()?.OpenPoolTab(chip.PoolId);
		}
	}

	private async void UpdatePalette() {
		PaletteSwatches.Clear();
		PaletteCopiedHint = null;
		Raise(nameof(HasPalette));

		E621Post? post = Post;
		string? url = post?.Preview?.URL.NotBlankCheck() ?? post?.Sample?.URL.NotBlankCheck();
		CancelAndDisposeCts(ref palette_cts);
		if (post is null || url.IsBlank()) {
			return;
		}

		CancellationTokenSource cts = new();
		palette_cts = cts;
		CancellationToken token = cts.Token;

		try {
			List<PaletteSwatch> swatches = await ColorPaletteHelper.ExtractFromUrlAsync(url!, maxColors: 5, token);
			if (token.IsCancellationRequested || !ReferenceEquals(Post, post)) {
				return;
			}

			foreach (PaletteSwatch swatch in swatches) {
				PaletteSwatches.Add(swatch);
			}
			Raise(nameof(HasPalette));
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private void PaletteSwatch_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: PaletteSwatch swatch }) {
			swatch.Hex.CopyToClipboard();
			ShowPaletteCopiedHint(LocalizationService.Instance.Format(LocKeys.E621_DockView_CopiedColorHint, swatch.Hex));
			GetMainViewModel()?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_DockView_CopiedColorToast, swatch.Hex));
		}
	}

	private void CopyAllPalette_Click(object sender, RoutedEventArgs e) {
		if (PaletteSwatches.Count == 0) {
			return;
		}
		string all = string.Join(", ", PaletteSwatches.Select(s => s.Hex));
		all.CopyToClipboard();
		ShowPaletteCopiedHint(LocalizationService.Instance.GetString(LocKeys.E621_DockView_CopiedAllHint));
		GetMainViewModel()?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_DockView_CopiedColorsCountToast, PaletteSwatches.Count));
	}

	private void ShowPaletteCopiedHint(string text) {
		PaletteCopiedHint = text;
		paletteHintTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
		paletteHintTimer.Tick -= OnPaletteHintTimerTick;
		paletteHintTimer.Tick += OnPaletteHintTimerTick;
		paletteHintTimer.Stop();
		paletteHintTimer.Start();
	}

	private void OnPaletteHintTimerTick(object? sender, EventArgs e) {
		paletteHintTimer?.Stop();
		PaletteCopiedHint = null;
	}

	public PostDetailDockView() {
		CommentListItems = [
			new CollectionContainer { Collection = Comments },
		];
		InitializeComponent();
		Loaded += (_, _) => {
			SubscribeUserService();
			SubscribeAppSettings();
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
			RaiseCommentUi();
			TrySelectCommentsTab();
		};
		Unloaded += (_, _) => {
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
			UnsubscribeAppSettings();
			UnsubscribeUserService();
			ClearComments();
			CancelAndDisposeCts(ref relations_cts);
			CancelAndDisposeCts(ref palette_cts);
			CancelAndDisposeCts(ref dock_reload_cts);
			paletteHintTimer?.Stop();
		};
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				TrySelectCommentsTab();
			}
		};
		SizeChanged += (_, _) => {
			if (selectCommentsPending && ActualHeight >= 1) {
				TrySelectCommentsTab();
			}
		};
	}

	private void SubscribeAppSettings() {
		if (subscribedEventAggregator != null) {
			return;
		}
		subscribedEventAggregator = IoC.Resolve<IEventAggregator>();
		subscribedEventAggregator?.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
	}

	private void UnsubscribeAppSettings() {
		if (subscribedEventAggregator != null) {
			subscribedEventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
			subscribedEventAggregator = null;
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		void Apply() {
			ListPaginationMode newMode = args.Model.CommentsPaginationMode;
			int newSize = AppSettingsModel.NormalizeCommentsPerPage(args.Model.CommentsPerPage);
			bool sizeChanged = loadedCommentPageSize != newSize;
			bool modeChanged = loadedCommentsMode != newMode;

			if (!sizeChanged && !modeChanged) {
				RaiseCommentUi();
				return;
			}

			if (Post == null || commentsLoadedForPostId != Post.ID) {
				loadedCommentsMode = newMode;
				loadedCommentPageSize = newSize;
				RaiseCommentUi();
				return;
			}

			if (sizeChanged) {
				commentsLoadedForPostId = 0;
				knownExactMaxCommentsPage = null;
				if (CommentsTab is { IsSelected: true }) {
					_ = LoadCommentsPageAsync(targetPage: 1, replace: true, resetScroll: true);
				} else {
					ClearComments();
				}
				return;
			}

			loadedCommentsMode = newMode;
			if (newMode == ListPaginationMode.InfiniteScroll) {
				bool moreAvailable = lastCommentsBatchWasFull
					&& (!knownExactMaxCommentsPage.HasValue || commentsEndPage < knownExactMaxCommentsPage.Value);
				SetHasMoreComments(moreAvailable);
				RaiseCommentUi();
			} else {
				SetHasMoreComments(false);
				if (commentsEndPage > commentsStartPage) {
					int targetPage = Math.Max(1, commentsStartPage);
					if (CommentsTab is { IsSelected: true }) {
						_ = LoadCommentsPageAsync(targetPage: targetPage, replace: true, resetScroll: true);
					} else {
						commentsLoadedForPostId = 0;
						ClearComments();
					}
				} else {
					RaiseCommentUi();
				}
			}
		}

		if (Dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = Dispatcher.BeginInvoke(Apply);
		}
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		Raise(nameof(Description));
		Raise(nameof(SourceTitle));
		Raise(nameof(LoadMoreCommentsText));
		Raise(nameof(CommentsPageButtonText));
		Raise(nameof(ActiveDockReloadToolTip));
		foreach (E621CommentViewModel comment in Comments) {
			comment.RefreshLocalization();
		}
		foreach (RelationNeighborItem item in ParentItems) {
			item.RefreshLocalization();
		}
		foreach (RelationNeighborItem item in ChildItems) {
			item.RefreshLocalization();
		}
		foreach (PoolChipItem chip in PoolItems) {
			chip.RefreshLocalization();
		}
	}

	#region Single-Handed Keyboard Navigation (Description / Comments / Relations)

	internal void FocusKeyboardCursor(FrameworkElement host) {
		regionHostElement = host;
		isKeyboardModeActive = true;
		if (host is not TextBoxBase) {
			InputMethod.SetIsInputMethodEnabled(host, false);
		}
		host.Focusable = true;
		host.Focus();
		Keyboard.Focus(host);
		EnsureCursorForActiveTab();
	}

	internal void ClearKeyboardCursor() {
		isKeyboardModeActive = false;
		focusedCommentIndex = -1;
		isLoadMoreFocused = false;
		ClearCursorElementOnly();
	}

	internal void ReturnFromTextInput() {
		FrameworkElement focusTarget = regionHostElement ?? this;
		isKeyboardModeActive = true;
		if (focusTarget is not TextBoxBase) {
			InputMethod.SetIsInputMethodEnabled(focusTarget, false);
		}
		focusTarget.Focusable = true;
		focusTarget.Focus();
		Keyboard.Focus(focusTarget);
		if (keyboardFocusedTarget == null) {
			EnsureCursorForActiveTab();
		}
	}

	private void ClearCursorElementOnly() {
		if (keyboardFocusedTarget != null) {
			SetIsKeyboardFocusedItem(keyboardFocusedTarget, false);
			keyboardFocusedTarget = null;
		}
	}

	private void SetCursorTarget(FrameworkElement? element, ScrollViewer? scrollViewer = null) {
		if (ReferenceEquals(keyboardFocusedTarget, element)) {
			if (element != null && scrollViewer != null) {
				LeftHandNavigationHelper.BringElementIntoView(element, scrollViewer, padding: 24.0);
			}
			return;
		}

		ClearCursorElementOnly();
		keyboardFocusedTarget = element;
		if (element != null) {
			SetIsKeyboardFocusedItem(element, true);
			if (scrollViewer != null) {
				LeftHandNavigationHelper.BringElementIntoView(element, scrollViewer, padding: 24.0);
			}
		}
	}

	private void EnsureCursorForActiveTab() {
		switch (SelectedTabIndex) {
			case 0: {
				List<FrameworkElement> targets = CollectDescriptionTargets();
				if (targets.Count > 0) {
					SetCursorTarget(targets[0]);
				}
				break;
			}
			case 1:
				EnsureCommentsCursor();
				break;
			case 2: {
				List<FrameworkElement> targets = CollectRelationTargets();
				if (targets.Count > 0) {
					SetCursorTarget(targets[0], RelationsScrollViewer);
				}
				break;
			}
		}
	}

	private E621CommentViewModel CreateCommentViewModel(E621Comment comment, ModuleType moduleType, int postUploaderId) =>
		new(
			comment,
			moduleType,
			postUploaderId,
			onToast: msg => GetMainViewModel()?.ShowToast(msg),
			onQuoteReply: QuoteCommentIntoDraft,
			onSearchTags: tags => GetMainViewModel()?.OpenSearchTab(tags),
			onOpenPostById: postId => GetMainViewModel()?.OpenPostByIdTab(postId));

	private void QuoteCommentIntoDraft(E621CommentViewModel commentVm) {
		if (!IsLoggedIn || DraftCommentTextBox == null) {
			return;
		}
		string quote = E621CommentViewModel.FormatDTextQuote(
			commentVm.CreatorDisplayName,
			commentVm.Comment.CreatorId,
			commentVm.Comment.Body);
		DraftComment = string.IsNullOrEmpty(DraftComment)
			? quote
			: $"{DraftComment.TrimEnd()}\n\n{quote}";
		DraftCommentTextBox.Focus();
		Keyboard.Focus(DraftCommentTextBox);
		DraftCommentTextBox.CaretIndex = DraftCommentTextBox.Text.Length;
	}

	private void DraftCommentTextBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) {
			if (CanPostComment) {
				PostComment_Click(PostCommentButton, new RoutedEventArgs());
			}
			e.Handled = true;
		}
	}

	private void CommentListBoxItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (sender is ListBoxItem { DataContext: E621CommentViewModel commentVm } lbi) {
			int idx = Comments.IndexOf(commentVm);
			if (idx >= 0) {
				focusedCommentIndex = idx;
				isLoadMoreFocused = false;
				if (isKeyboardModeActive) {
					SetCursorTarget(lbi);
				}
			}
		} else if (sender is ListBoxItem { DataContext: CommentLoadMoreFooterItem } loadMoreLbi) {
			focusedCommentIndex = -1;
			isLoadMoreFocused = true;
			if (isKeyboardModeActive) {
				SetCursorTarget(loadMoreLbi);
			}
		}
	}

	private void CommentListBoxItem_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (sender is ListBoxItem { DataContext: E621CommentViewModel commentVm } lbi) {
			if (e.OriginalSource is DependencyObject src && IsInteractiveChildForClick(src, lbi)) {
				return;
			}
			int idx = Comments.IndexOf(commentVm);
			if (idx >= 0) {
				focusedCommentIndex = idx;
			}
			OpenCommentContextMenu(commentVm, lbi);
			e.Handled = true;
		}
	}

	internal static int WrapTabIndex(int currentIndex, int delta, int tabCount = 3) =>
		((currentIndex + delta) % tabCount + tabCount) % tabCount;

	internal void CycleActiveTab(int delta) {
		SelectedTabIndex = WrapTabIndex(SelectedTabIndex, delta);
		EnsureRegionKeyboardFocus();
	}

	private void EnsureRegionKeyboardFocus() {
		if (!isKeyboardModeActive) {
			return;
		}
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		if (ShortcutInputGuard.IsTextInputElement(focused)) {
			return;
		}
		FrameworkElement focusTarget = regionHostElement ?? this;
		if (!IsDescendantOrSelfViaViewHelper(focused, focusTarget)) {
			if (focusTarget is not TextBoxBase) {
				InputMethod.SetIsInputMethodEnabled(focusTarget, false);
			}
			focusTarget.Focusable = true;
			focusTarget.Focus();
			Keyboard.Focus(focusTarget);
		}
	}

	internal void ActivateFromMouseClick(FrameworkElement host, DependencyObject? clickedSource) {
		regionHostElement = host;
		isKeyboardModeActive = true;
		if (clickedSource != null && ShouldKeepNativeClickFocus(clickedSource)) {
			return;
		}

		if (host is not TextBoxBase) {
			InputMethod.SetIsInputMethodEnabled(host, false);
		}
		host.Focusable = true;
		host.Focus();
		Keyboard.Focus(host);

		if (clickedSource != null && FindAncestorViaViewHelper<ListBoxItem>(clickedSource) is { } clickedLbi
			&& CommentsListBox != null && IsDescendantOrSelfViaViewHelper(clickedLbi, CommentsListBox)) {
			if (clickedLbi.DataContext is E621CommentViewModel commentVm) {
				int idx = Comments.IndexOf(commentVm);
				if (idx >= 0) {
					focusedCommentIndex = idx;
				}
			}
			SetCursorTarget(clickedLbi);
			return;
		}

		if (keyboardFocusedTarget == null) {
			EnsureCursorForActiveTab();
		}
	}

	private static bool ShouldKeepNativeClickFocus(DependencyObject source) {
		DependencyObject? current = source;
		while (current != null) {
			if (current is TextBoxBase or ButtonBase or System.Windows.Documents.Hyperlink or ScrollBar or FlowDocumentScrollViewer) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	private static bool IsInteractiveChildForClick(DependencyObject source, DependencyObject stopAt) {
		DependencyObject? current = source;
		while (current != null && !ReferenceEquals(current, stopAt)) {
			if (current is TextBoxBase or ButtonBase or System.Windows.Documents.Hyperlink or ScrollBar) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	private static T? FindAncestorViaViewHelper<T>(DependencyObject? source) where T : DependencyObject {
		DependencyObject? current = source;
		while (current != null) {
			if (current is T match) {
				return match;
			}
			current = ViewHelper.GetParent(current);
		}
		return null;
	}

	private static bool IsDescendantOrSelfViaViewHelper(DependencyObject? node, DependencyObject ancestor) {
		DependencyObject? current = node;
		while (current != null) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	internal bool TryDismissPopup() {
		if (CommentsPaginationPopup is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}

	internal bool HandleKeyboardNavigation(Func<string, bool> matchesAction) {
		isKeyboardModeActive = true;
		if ((matchesAction(ShortcutActions.NavCancel) || matchesAction(ShortcutActions.NavBack)) && TryDismissPopup()) {
			return true;
		}
		if (SelectedTabIndex == 1 && ShowCommentsPaginatorBar
			&& (matchesAction(ShortcutActions.NavLeft) || matchesAction(ShortcutActions.NavRight))) {
			return HandleCommentsNavigation(matchesAction);
		}
		if (matchesAction(ShortcutActions.NavLeft)) {
			CycleActiveTab(-1);
			return true;
		}
		if (matchesAction(ShortcutActions.NavRight)) {
			CycleActiveTab(+1);
			return true;
		}
		return SelectedTabIndex switch {
			0 => HandleDescriptionNavigation(matchesAction),
			1 => HandleCommentsNavigation(matchesAction),
			2 => HandleRelationsNavigation(matchesAction),
			_ => false,
		};
	}

	// ---- Tab 0: Description (Scroll text, Color Palette swatches, Source URLs) ----

	private List<FrameworkElement> CollectDescriptionTargets() {
		List<FrameworkElement> list = [];
		if (DescriptionBorder is { IsVisible: true }) {
			list.Add(DescriptionBorder);
		}
		if (HasPalette) {
			if (CopyAllPaletteButton is { IsVisible: true }) {
				list.Add(CopyAllPaletteButton);
			}
			if (PaletteSwatchesControl != null) {
				CollectVisualChildren<Button>(PaletteSwatchesControl, list);
			}
		}
		if (SourceUrlsListBox != null) {
			for (int i = 0; i < SourceUrlsListBox.Items.Count; i++) {
				if (SourceUrlsListBox.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem { IsVisible: true } lbi) {
					list.Add(lbi);
				}
			}
		}
		return list;
	}

	private bool HandleDescriptionNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> targets = CollectDescriptionTargets();
		if (targets.Count == 0) {
			return false;
		}

		int currentIdx = keyboardFocusedTarget != null ? targets.IndexOf(keyboardFocusedTarget) : -1;
		if (currentIdx < 0) {
			SetCursorTarget(targets[0]);
			currentIdx = 0;
		}

		FrameworkElement current = targets[currentIdx];

		if (ReferenceEquals(current, DescriptionBorder)) {
			if (matchesAction(ShortcutActions.NavUp)) {
				LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				if (DescriptionScrollViewer != null
					&& DescriptionScrollViewer.ScrollableHeight > 0.5
					&& LeftHandNavigationHelper.GetEffectiveVerticalOffset(DescriptionScrollViewer) < DescriptionScrollViewer.ScrollableHeight - 2.0) {
					LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
					return true;
				}
				if (targets.Count > 1) {
					// Step down into Palette Swatches (prefer first swatch over CopyAll button) or first Source URL.
					FrameworkElement next = targets.FirstOrDefault(t => t is Button b && b.DataContext is PaletteSwatch) ?? targets[1];
					SetCursorTarget(next);
					ScrollSourceIfNeeded(next);
				}
				return true;
			}
			if (matchesAction(ShortcutActions.NavLeft) || matchesAction(ShortcutActions.NavRight)) {
				return true;
			}
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (currentIdx > 0) {
				FrameworkElement prev = targets[currentIdx - 1];
				SetCursorTarget(prev);
				ScrollSourceIfNeeded(prev);
			} else {
				LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (currentIdx < targets.Count - 1) {
				FrameworkElement next = targets[currentIdx + 1];
				SetCursorTarget(next);
				ScrollSourceIfNeeded(next);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			if (ReferenceEquals(current, CopyAllPaletteButton)) {
				CopyAllPalette_Click(CopyAllPaletteButton, new RoutedEventArgs());
				return true;
			}
			if (current is Button { DataContext: PaletteSwatch } swatchBtn) {
				PaletteSwatch_Click(swatchBtn, new RoutedEventArgs());
				return true;
			}
			if (current is ListBoxItem sourceLbi && LeftHandNavigationHelper.FindFirstVisibleDescendant<SourceHyperLinkButton>(sourceLbi) is { } linkBtn) {
				linkBtn.URL.OpenInBrowser();
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			if (ReferenceEquals(current, DescriptionBorder) && DescriptionDTextView != null) {
				DescriptionDTextView.OpenContextMenuAt(DescriptionBorder);
				return true;
			}
			if (current is ListBoxItem sourceLbi
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<SourceHyperLinkButton>(sourceLbi) is { } linkBtn
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<Button>(linkBtn) is { } innerBtn) {
				if (innerBtn.ContextMenu is { } menu) {
					AttachRefocusOnMenuClosed(menu);
				}
				return LeftHandNavigationHelper.TryOpenContextMenu(innerBtn, PlacementMode.Left);
			}
			if (current is Button { DataContext: PaletteSwatch } swatchBtn) {
				PaletteSwatch_Click(swatchBtn, new RoutedEventArgs());
				return true;
			}
			return true;
		}

		return false;
	}

	private void ScrollSourceIfNeeded(FrameworkElement target) {
		if (target is ListBoxItem lbi && SourceUrlsListBox != null) {
			SourceUrlsListBox.ScrollIntoView(lbi.DataContext);
		}
	}

	// ---- Tab 1: Comments (Navigate comments, upvote/downvote/copy via F, Load More, Draft & Post) ----

	private bool IsCommentsPaginatorButton(FrameworkElement? element) =>
		element != null
		&& (ReferenceEquals(element, CommentsPrevPageButton)
			|| ReferenceEquals(element, CommentsPageIndicatorButton)
			|| ReferenceEquals(element, CommentsNextPageButton));

	private List<FrameworkElement> CollectCommentFooterControls() {
		List<FrameworkElement> footer = [];
		if (ShowCommentsPaginatorBar) {
			if (CommentsPrevPageButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsPrevPageButton);
			}
			if (CommentsPageIndicatorButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsPageIndicatorButton);
			}
			if (CommentsNextPageButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsNextPageButton);
			}
		}
		if (DraftCommentTextBox is { IsVisible: true, IsEnabled: true }) {
			footer.Add(DraftCommentTextBox);
		}
		if (PostCommentButton is { IsVisible: true, IsEnabled: true }) {
			footer.Add(PostCommentButton);
		}
		return footer;
	}

	private void EnsureCommentsCursor() {
		if (Comments.Count > 0) {
			FocusCommentAtIndex(focusedCommentIndex >= 0 && focusedCommentIndex < Comments.Count ? focusedCommentIndex : 0);
			return;
		}

		if (HasMoreComments) {
			FocusLoadMoreItem();
			return;
		}

		List<FrameworkElement> footer = CollectCommentFooterControls();
		if (footer.Count > 0) {
			focusedCommentIndex = -1;
			isLoadMoreFocused = false;
			SetCursorTarget(footer[0]);
		}
	}

	private void FocusCommentAtIndex(int index) {
		if (Comments.Count == 0 || CommentsListBox == null) {
			focusedCommentIndex = -1;
			ClearCursorElementOnly();
			return;
		}

		int clamped = Math.Clamp(index, 0, Comments.Count - 1);
		focusedCommentIndex = clamped;
		isLoadMoreFocused = false;
		E621CommentViewModel commentVm = Comments[clamped];
		CommentsListBox.ScrollIntoView(commentVm);
		CommentsListBox.UpdateLayout();

		if (CommentsListBox.ItemContainerGenerator.ContainerFromIndex(clamped) is ListBoxItem container) {
			ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
			SetCursorTarget(container, sv);
		} else {
			_ = Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex == clamped
					&& CommentsListBox.ItemContainerGenerator.ContainerFromIndex(clamped) is ListBoxItem delayedContainer) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					SetCursorTarget(delayedContainer, sv);
				}
			}, DispatcherPriority.Loaded);
		}
	}

	private void FocusLoadMoreItem() {
		if (!HasMoreComments || CommentsListBox == null) {
			return;
		}

		focusedCommentIndex = -1;
		isLoadMoreFocused = true;
		CommentsListBox.ScrollIntoView(loadMoreFooterItem);
		CommentsListBox.UpdateLayout();

		if (CommentsListBox.ItemContainerGenerator.ContainerFromItem(loadMoreFooterItem) is ListBoxItem container) {
			ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
			SetCursorTarget(container, sv);
		} else {
			_ = Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && SelectedTabIndex == 1 && isLoadMoreFocused
					&& CommentsListBox.ItemContainerGenerator.ContainerFromItem(loadMoreFooterItem) is ListBoxItem delayedContainer) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					SetCursorTarget(delayedContainer, sv);
				}
			}, DispatcherPriority.Loaded);
		}
	}

	private bool HandleCommentsNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> footer = CollectCommentFooterControls();
		int totalComments = Comments.Count;
		int footerIdx = keyboardFocusedTarget != null ? footer.IndexOf(keyboardFocusedTarget) : -1;
		bool onLoadMore = footerIdx < 0 && isLoadMoreFocused && HasMoreComments;
		bool onComment = footerIdx < 0 && !onLoadMore && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments;

		if (!onComment && !onLoadMore && footerIdx < 0) {
			EnsureCommentsCursor();
			footerIdx = keyboardFocusedTarget != null ? footer.IndexOf(keyboardFocusedTarget) : -1;
			onLoadMore = footerIdx < 0 && isLoadMoreFocused && HasMoreComments;
			onComment = footerIdx < 0 && !onLoadMore && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments;
		}

		if (matchesAction(ShortcutActions.NavLeft)) {
			if (IsCommentsPaginatorMode && ShowCommentsPaginatorBar) {
				if (footerIdx > 0 && IsCommentsPaginatorButton(footer[footerIdx]) && IsCommentsPaginatorButton(footer[footerIdx - 1])) {
					SetCursorTarget(footer[footerIdx - 1]);
					return true;
				}
				if (CanGoPreviousCommentsPage) {
					_ = NavigateCommentsPageAsync(CommentsCurrentPage - 1);
				}
				return true;
			}
			return false;
		}

		if (matchesAction(ShortcutActions.NavRight)) {
			if (IsCommentsPaginatorMode && ShowCommentsPaginatorBar) {
				if (footerIdx >= 0 && footerIdx < footer.Count - 1 && IsCommentsPaginatorButton(footer[footerIdx]) && IsCommentsPaginatorButton(footer[footerIdx + 1])) {
					SetCursorTarget(footer[footerIdx + 1]);
					return true;
				}
				if (CanGoNextCommentsPage) {
					_ = NavigateCommentsPageAsync(CommentsCurrentPage + 1);
				}
				return true;
			}
			return false;
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (onComment) {
				if (TryScrollTallFocusedComment(down: false)) {
					return true;
				}
				if (focusedCommentIndex > 0) {
					FocusCommentAtIndex(focusedCommentIndex - 1);
				} else if (CommentsListBox != null) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				}
				return true;
			}
			if (onLoadMore) {
				if (totalComments > 0) {
					FocusCommentAtIndex(totalComments - 1);
				}
				return true;
			}
			if (footerIdx > 0) {
				SetCursorTarget(footer[footerIdx - 1]);
				return true;
			}
			if (footerIdx == 0) {
				if (HasMoreComments) {
					FocusLoadMoreItem();
				} else if (totalComments > 0) {
					FocusCommentAtIndex(totalComments - 1);
				}
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (onComment) {
				if (TryScrollTallFocusedComment(down: true)) {
					return true;
				}
				if (focusedCommentIndex < totalComments - 1) {
					FocusCommentAtIndex(focusedCommentIndex + 1);
				} else if (HasMoreComments) {
					FocusLoadMoreItem();
					if (IsCommentsInfiniteScrollMode && !isLoadingComments && !lastCommentLoadMoreFailed) {
						_ = LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
					}
				} else if (footer.Count > 0) {
					focusedCommentIndex = -1;
					isLoadMoreFocused = false;
					SetCursorTarget(footer[0]);
				} else if (CommentsListBox != null) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
				}
				return true;
			}
			if (onLoadMore) {
				if (footer.Count > 0) {
					isLoadMoreFocused = false;
					SetCursorTarget(footer[0]);
				}
				return true;
			}
			if (footerIdx >= 0 && footerIdx < footer.Count - 1) {
				SetCursorTarget(footer[footerIdx + 1]);
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			if (onLoadMore) {
				LoadMoreComments_Click(this, new RoutedEventArgs());
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsPrevPageButton) && CanGoPreviousCommentsPage) {
				_ = NavigateCommentsPageAsync(CommentsCurrentPage - 1);
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsPageIndicatorButton)) {
				CommentsPaginationPopup?.Show();
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsNextPageButton) && CanGoNextCommentsPage) {
				_ = NavigateCommentsPageAsync(CommentsCurrentPage + 1);
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, DraftCommentTextBox)) {
				DraftCommentTextBox.Focus();
				Keyboard.Focus(DraftCommentTextBox);
				DraftCommentTextBox.CaretIndex = DraftCommentTextBox.Text.Length;
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, PostCommentButton) && CanPostComment) {
				PostComment_Click(PostCommentButton, new RoutedEventArgs());
				return true;
			}
			if (onComment && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments) {
				OpenCommentContextMenu(Comments[focusedCommentIndex], keyboardFocusedTarget);
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			if (onComment && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments) {
				OpenCommentContextMenu(Comments[focusedCommentIndex], keyboardFocusedTarget);
				return true;
			}
			return true;
		}

		return false;
	}

	private bool TryScrollTallFocusedComment(bool down) {
		if (CommentsListBox == null || keyboardFocusedTarget is not ListBoxItem container || !container.IsVisible) {
			return false;
		}
		ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
		if (sv == null || sv.ScrollableHeight <= 0.5) {
			return false;
		}
		try {
			GeneralTransform transform = container.TransformToAncestor(sv);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
			double effectiveOffset = LeftHandNavigationHelper.GetEffectiveVerticalOffset(sv);
			double pendingDelta = effectiveOffset - sv.VerticalOffset;
			if (down && (bounds.Bottom - pendingDelta) > sv.ViewportHeight + 4.0 && effectiveOffset < sv.ScrollableHeight - 1.0) {
				LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
			if (!down && (bounds.Top - pendingDelta) < -4.0 && effectiveOffset > 1.0) {
				LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
		} catch (InvalidOperationException) {
		}
		return false;
	}

	private void OpenCommentContextMenu(E621CommentViewModel commentVm, FrameworkElement? anchor) {
		LocalizationService loc = LocalizationService.Instance;
		ContextMenu menu = new();

		if (commentVm.QuoteReplyCommand.CanExecute(null)) {
			MenuItem quoteItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_QuoteInReply),
				Command = commentVm.QuoteReplyCommand,
			};
			IconExtension.SetIcon(quoteItem, IconNameEnum.ArrowReply_Regular);
			menu.Items.Add(quoteItem);
		}

		MenuItem copyItem = new() {
			Header = loc.GetString(LocKeys.E621_Comment_CopyComment),
			Command = commentVm.CopyCommentCommand,
		};
		IconExtension.SetIcon(copyItem, IconNameEnum.Copy_Regular);
		menu.Items.Add(copyItem);

		MenuItem toggleRawItem = new() {
			Header = loc.GetString(commentVm.IsRawMode ? LocKeys.E621_DText_ShowFormatted : LocKeys.E621_DText_ShowRawText),
		};
		IconExtension.SetIcon(toggleRawItem, IconNameEnum.TextFont_Regular);
		toggleRawItem.Click += (_, _) => commentVm.IsRawMode = !commentVm.IsRawMode;
		menu.Items.Add(toggleRawItem);

		if (commentVm.HasValidCreatorId || commentVm.UserUploadsSearchTag != null) {
			menu.Items.Add(new Separator());

			MenuItem userMenu = new() { Header = loc.Format(LocKeys.E621_Comment_UserMenuHeader, commentVm.CreatorDisplayName) };
			IconExtension.SetIcon(userMenu, IconNameEnum.Person_Regular);

			MenuItem uploadsItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_SearchUploads),
				Command = commentVm.SearchUserUploadsCommand,
			};
			IconExtension.SetIcon(uploadsItem, IconNameEnum.ArrowUpload_Regular);
			userMenu.Items.Add(uploadsItem);

			MenuItem favsItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_SearchFavorites),
				Command = commentVm.SearchUserFavoritesCommand,
			};
			IconExtension.SetIcon(favsItem, IconNameEnum.Heart_Regular);
			userMenu.Items.Add(favsItem);

			if (commentVm.HasAvatarPost) {
				MenuItem avatarPostItem = new() {
					Header = loc.Format(LocKeys.E621_Comment_OpenAvatarPost, commentVm.AvatarPostIdLabel),
					Command = commentVm.OpenAvatarPostCommand,
				};
				IconExtension.SetIcon(avatarPostItem, IconNameEnum.Image_Regular);
				userMenu.Items.Add(avatarPostItem);
			}

			userMenu.Items.Add(new Separator());

			MenuItem copyNameItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_CopyUsernameMenu),
				Command = commentVm.CopyUsernameCommand,
			};
			IconExtension.SetIcon(copyNameItem, IconNameEnum.Copy_Regular);
			userMenu.Items.Add(copyNameItem);

			if (commentVm.HasValidCreatorId) {
				MenuItem copyIdItem = new() {
					Header = loc.GetString(LocKeys.E621_Comment_CopyUserIdMenu),
					Command = commentVm.CopyUserIdCommand,
				};
				IconExtension.SetIcon(copyIdItem, IconNameEnum.Copy_Regular);
				userMenu.Items.Add(copyIdItem);

				MenuItem openProfileItem = new() {
					Header = loc.GetString(LocKeys.E621_Comment_OpenProfileBrowser),
					Command = commentVm.OpenUserProfileInBrowserCommand,
				};
				IconExtension.SetIcon(openProfileItem, IconNameEnum.Globe_Regular);
				userMenu.Items.Add(openProfileItem);
			}

			menu.Items.Add(userMenu);
		}

		if (commentVm.VoteUpCommand.CanExecute(null) || commentVm.VoteDownCommand.CanExecute(null)) {
			menu.Items.Add(new Separator());

			MenuItem upvoteItem = new() {
				Header = loc.GetString(commentVm.HasVotedUp ? LocKeys.E621_Comment_RemoveUpvote : LocKeys.E621_Comment_UpvoteComment),
				Command = commentVm.VoteUpCommand,
			};
			IconExtension.SetIcon(upvoteItem, IconNameEnum.ChevronUp_Regular);
			menu.Items.Add(upvoteItem);

			MenuItem downvoteItem = new() {
				Header = loc.GetString(commentVm.HasVotedDown ? LocKeys.E621_Comment_RemoveDownvote : LocKeys.E621_Comment_DownvoteComment),
				Command = commentVm.VoteDownCommand,
			};
			IconExtension.SetIcon(downvoteItem, IconNameEnum.ChevronDown_Regular);
			menu.Items.Add(downvoteItem);
		}

		AttachRefocusOnMenuClosed(menu);
		menu.PlacementTarget = anchor ?? (FrameworkElement)CommentsListBox;
		menu.Placement = PlacementMode.Left;
		menu.IsOpen = true;
		menu.Dispatcher.BeginInvoke(() => {
			LeftHandNavigationHelper.TryHandleOpenContextMenu(menu, ShortcutActions.NavDown);
		}, DispatcherPriority.Input);
	}

	// ---- Tab 2: Relations (2D Spatial WASD across Graph button, Parent/Children cards, Pool chips) ----

	private List<FrameworkElement> CollectRelationTargets() {
		List<FrameworkElement> list = [];
		if (OpenRelationsGraphButton is { IsVisible: true, IsEnabled: true }) {
			list.Add(OpenRelationsGraphButton);
		}
		if (ParentItemsControl != null) {
			CollectRelationCards(ParentItemsControl, list);
		}
		if (ChildItemsControl != null) {
			CollectRelationCards(ChildItemsControl, list);
		}
		if (PoolItemsControl != null) {
			CollectVisualChildren<Button>(PoolItemsControl, list);
		}
		return list;
	}

	private static void CollectRelationCards(ItemsControl itemsControl, List<FrameworkElement> result) {
		for (int i = 0; i < itemsControl.Items.Count; i++) {
			if (itemsControl.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter) {
				if (LeftHandNavigationHelper.FindFirstVisibleDescendant<Border>(presenter) is { } card) {
					result.Add(card);
				}
			}
		}
	}

	private bool HandleRelationsNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> targets = CollectRelationTargets();
		if (targets.Count == 0) {
			if (matchesAction(ShortcutActions.NavUp)) {
				return LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				return LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return false;
		}

		int currentIdx = keyboardFocusedTarget != null ? targets.IndexOf(keyboardFocusedTarget) : -1;
		if (currentIdx < 0) {
			SetCursorTarget(targets[0], RelationsScrollViewer);
			currentIdx = 0;
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (currentIdx > 0) {
				SetCursorTarget(targets[currentIdx - 1], RelationsScrollViewer);
			} else {
				LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (currentIdx < targets.Count - 1) {
				SetCursorTarget(targets[currentIdx + 1], RelationsScrollViewer);
			} else {
				LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			FrameworkElement current = targets[currentIdx];
			if (current.DataContext is RelationNeighborItem neighbor && neighbor.Post.ID > 0) {
				OpenRelationNeighborContextMenu(neighbor, current);
				return true;
			}
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			FrameworkElement current = targets[currentIdx];
			if (ReferenceEquals(current, OpenRelationsGraphButton)) {
				OpenRelationsGraph_Click(OpenRelationsGraphButton, new RoutedEventArgs());
				return true;
			}
			if (current.DataContext is RelationNeighborItem neighbor && neighbor.Post.ID > 0) {
				GetMainViewModel()?.OpenRelationsTab(neighbor.Post.ID);
				return true;
			}
			if (current.DataContext is PoolChipItem chip) {
				GetMainViewModel()?.OpenPoolTab(chip.PoolId);
				return true;
			}
			return true;
		}

		return false;
	}

	// ---- Shared Focus Helpers ----

	private void AttachRefocusOnMenuClosed(ContextMenu menu) {
		RoutedEventHandler? handler = null;
		handler = (_, _) => {
			menu.Closed -= handler;
			Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && IsVisible) {
					FrameworkElement focusTarget = regionHostElement ?? this;
					focusTarget.Focusable = true;
					focusTarget.Focus();
					Keyboard.Focus(focusTarget);
				}
			}, DispatcherPriority.Input);
		};
		menu.Closed += handler;
	}

	private static void CollectVisualChildren<T>(DependencyObject root, List<FrameworkElement> result) where T : FrameworkElement {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is T typed && typed.IsVisible && typed.IsEnabled) {
				result.Add(typed);
				continue;
			}
			CollectVisualChildren<T>(child, result);
		}
	}

	#endregion
}

public sealed class RelationNeighborItem(E621Post post, RelationNodeRole roleKind) : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public E621Post Post { get; } = post;
	public RelationNodeRole RoleKind { get; } = roleKind;
	public string Role => LocalizationService.Instance.GetEnumDisplay(RoleKind);
	public string Title => $"#{Post.ID}";
	public string? PreviewUrl => Post.Preview?.URL;

	public void RefreshLocalization() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Role)));
}

public sealed class CommentLoadMoreFooterItem;

public sealed class PoolChipItem : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public int PoolId { get; }
	public string Label => LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePoolId, PoolId);

	public PoolChipItem(int poolId) => PoolId = poolId;

	public void RefreshLocalization() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
}
