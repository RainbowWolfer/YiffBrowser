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
			view.Raise(nameof(IsReloadingDockMetadata));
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

	public string ActiveDockReloadToolTip => LocalizationService.Instance.GetString(SelectedTabIndex switch {
		1 => LocKeys.E621_DockView_ReloadCommentsToolTip,
		2 => LocKeys.E621_DockView_ReloadRelationsToolTip,
		_ => LocKeys.E621_DockView_ReloadDescriptionToolTip,
	});

	public bool IsReloadingDockMetadata => isReloadingDockMetadata;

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

	private async void UpdatePalette() {
		PaletteSwatches.Clear();
		PaletteCopiedHint = null;
		Raise(nameof(HasPalette));

		E621Post? post = Post;
		string? previewUrl = post?.Preview?.URL.NotBlankCheck();
		string? sampleUrl = post?.Sample?.URL.NotBlankCheck();
		string? url = previewUrl ?? sampleUrl;
		CancelAndDisposeCts(ref palette_cts);
		if (post is null || url.IsBlank()) {
			return;
		}

		CancellationTokenSource cts = new();
		palette_cts = cts;
		CancellationToken token = cts.Token;

		try {
			List<PaletteSwatch> swatches;

			// Prefer already-decoded pixels from BitmapCacheService (zero extra network/disk I/O).
			System.Windows.Media.Imaging.BitmapSource? cachedBitmap =
				BitmapCacheService.TryGetDecodedBitmap(previewUrl)
				?? BitmapCacheService.TryGetDecodedBitmap(sampleUrl);

			if (cachedBitmap is { IsFrozen: true }) {
				swatches = await Task.Run(() => ColorPaletteHelper.ExtractFromBitmap(cachedBitmap, maxColors: 5, token), token);
			} else if (TryResolveDiskCachedPalettePath(post, previewUrl, sampleUrl) is { } cachedPath) {
				swatches = await Task.Run(() => ColorPaletteHelper.ExtractFromFile(cachedPath, maxColors: 5, token), token);
			} else {
				swatches = await ColorPaletteHelper.ExtractFromUrlAsync(url!, maxColors: 5, token);
			}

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

	private static string? TryResolveDiskCachedPalettePath(E621Post post, string? previewUrl, string? sampleUrl) {
		if (!MediaDiskCache.IsEnabled) {
			return null;
		}

		if (previewUrl.IsNotBlank()
			&& E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, previewUrl!) is { } previewKey
			&& MediaDiskCache.TryGetExistingFile(previewKey, 0, out string previewPath)) {
			return previewPath;
		}

		if (sampleUrl.IsNotBlank()
			&& E621MediaCacheKeys.For(post, E621MediaCacheKeys.Sample, sampleUrl!) is { } sampleKey
			&& MediaDiskCache.TryGetExistingFile(sampleKey, 0, out string samplePath)) {
			return samplePath;
		}

		return null;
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
		if (subscribedEventAggregator != null || IoC.Container == null) {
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

}
