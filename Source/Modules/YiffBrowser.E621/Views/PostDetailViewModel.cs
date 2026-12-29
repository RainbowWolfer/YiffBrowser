using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.ViewModelServices;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostDetailViewModel(
	IVideoControlsService videoControlsService,
	IAppProfileService appProfileService,
	IEventAggregator? eventAggregator = null
) : ViewModelBase, IDisposable {
	private readonly PostDetailPrefetchCoordinator prefetchCoordinator = new();
	private E621UserService? userService;
	private TagListsService? tagListsService;
	private HiddenPostsService? hiddenPostsService;
	private ExemptPostsService? exemptPostsService;
	private ObservableCollection<E621Post>? subscribedVisiblePosts;
	private bool showNotesSubscribed;
	private bool appSettingsSubscribed;
	private bool isDetailViewActive;
	private bool isRestoringLayout;
	private bool layoutSubscribed;

	public PostDetailSessionState? PendingRestoreSession {
		get => GetProperty(() => PendingRestoreSession);
		private set => SetProperty(() => PendingRestoreSession, value);
	}

	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();
	public IUIObjectService<UserControl> UserControlService => GetService<ITypedUIObjectService>(nameof(UserControlService)).As<UserControl>();

	public E621Post? Post {
		get => GetProperty(() => Post);
		private set {
			if (PendingRestoreSession != null && (value == null || value.ID != PendingRestoreSession.PostId)) {
				PendingRestoreSession = null;
			}
			CancelReloadDetailCts();
			IsReloadingDetail = false;
			SetProperty(() => Post, value);
			if (value == null) {
				StopSlideshow();
			} else if (IsSlideshowRunning) {
				slideshowStopwatch.Restart();
				SlideshowProgress = 0;
			}
			ClearInteractionPulses();
			IsActiveImageFlippedHorizontal = false;
			IsActiveImageFlippedVertical = false;
			RaisePropertyChanged(() => FileType);
			RaisePropertyChanged(() => DisplayType);
			RaisePropertyChanged(() => IsImageDisplay);
			RaisePropertyChanged(() => HasNotes);
			IsLoadingNotes = false;
			RaisePropertyChanged(() => IsCurrentPostSelected);
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
			RefreshHighlights();
			copyPostUrlCommand?.RaiseCanExecuteChanged();
			openPostInBrowserCommand?.RaiseCanExecuteChanged();
			reverseSearchSauceNaoCommand?.RaiseCanExecuteChanged();
			reverseSearchE621IqdbCommand?.RaiseCanExecuteChanged();
			reverseSearchGoogleLensCommand?.RaiseCanExecuteChanged();
			reverseSearchYandexCommand?.RaiseCanExecuteChanged();
			downloadPostCommand?.RaiseCanExecuteChanged();
			openDownloadedFileCommand?.RaiseCanExecuteChanged();
			revealDownloadedFileCommand?.RaiseCanExecuteChanged();
			reloadPostDetailCommand?.RaiseCanExecuteChanged();
			toggleExemptPostCommand?.RaiseCanExecuteChanged();
			toggleHidePostCommand?.RaiseCanExecuteChanged();
			RaisePropertyChanged(() => IsCurrentPostExempt);
			RaisePropertyChanged(() => ExemptPostMenuHeader);
			RaisePropertyChanged(() => IsCurrentPostHidden);
			RaisePropertyChanged(() => HidePostMenuHeader);
			RaiseInteractionCommands();
			RefreshPrefetch();
		}
	}

	public bool IsCurrentPostSelected {
		get => ParentViewModel?.IsPostSelected(Post) == true;
		set {
			ParentViewModel?.SetPostSelected(Post, value);
			RaisePropertyChanged(() => IsCurrentPostSelected);
		}
	}

	public bool IsCurrentPostDownloaded => ParentViewModel?.IsPostDownloaded(Post) == true;

	public IVideoControlsService VideoControlsService { get; } = videoControlsService;


	public E621FileType FileType => Post?.GetFileType() ?? E621FileType.Unknown;

	public PostDisplayType DisplayType => FileType.GetPostDisplayType();

	public bool IsImageDisplay => DisplayType == PostDisplayType.Image;

	public ImageFitMode ImageFitMode {
		get => GetProperty(() => ImageFitMode);
		set {
			ImageFitMode normalized = Enum.IsDefined(value) ? value : ImageFitMode.FitWindow;
			if (SetProperty(() => ImageFitMode, normalized)) {
				RaiseImageViewModeProperties();
				SaveLayoutPreference();
			}
		}
	}

	public bool IsFitWindowMode => ImageFitMode == ImageFitMode.FitWindow;
	public bool IsFitWidthMode => ImageFitMode == ImageFitMode.FitWidth;
	public bool IsActualSizeMode => ImageFitMode == ImageFitMode.ActualSize;

	public bool IsActiveImageFlippedHorizontal {
		get => GetProperty(() => IsActiveImageFlippedHorizontal);
		private set {
			if (SetProperty(() => IsActiveImageFlippedHorizontal, value)) {
				RaisePropertyChanged(() => IsImageViewModeActive);
			}
		}
	}

	public bool IsActiveImageFlippedVertical {
		get => GetProperty(() => IsActiveImageFlippedVertical);
		private set {
			if (SetProperty(() => IsActiveImageFlippedVertical, value)) {
				RaisePropertyChanged(() => IsImageViewModeActive);
			}
		}
	}

	public bool IsImageViewModeActive =>
		ImageFitMode != ImageFitMode.FitWindow || IsActiveImageFlippedHorizontal || IsActiveImageFlippedVertical;

	public IconNameEnum ImageViewModeIcon =>
		ImageFitMode == ImageFitMode.FitWidth ? IconNameEnum.AutoFitWidth_Regular : IconNameEnum.ZoomFit_Regular;

	public string FitWindowShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageFitToWindow);
	public string FitWidthShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageFitWidth);
	public string ActualSizeShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageActualSize);

	public string ImageViewModeToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			string modeName = loc.GetEnumDisplay(ImageFitMode);
			return $"{loc.GetString(LocKeys.E621_Detail_ImageViewMode)} · {modeName}";
		}
	}

	internal void NotifyActiveImageFlipChanged(bool flippedHorizontal, bool flippedVertical) {
		IsActiveImageFlippedHorizontal = flippedHorizontal;
		IsActiveImageFlippedVertical = flippedVertical;
	}

	private void RaiseImageViewModeProperties() {
		RaisePropertyChanged(() => IsFitWindowMode);
		RaisePropertyChanged(() => IsFitWidthMode);
		RaisePropertyChanged(() => IsActualSizeMode);
		RaisePropertyChanged(() => IsImageViewModeActive);
		RaisePropertyChanged(() => ImageViewModeIcon);
		RaisePropertyChanged(() => ImageViewModeToolTip);
		RaisePropertyChanged(() => FitWindowShortcutText);
		RaisePropertyChanged(() => FitWidthShortcutText);
		RaisePropertyChanged(() => ActualSizeShortcutText);
		RaisePropertyChanged(() => UpvoteToolTip);
		RaisePropertyChanged(() => DownvoteToolTip);
	}

	private DelegateCommand<string?>? setImageFitModeCommand;
	public IDelegateCommand SetImageFitModeCommand => setImageFitModeCommand ??= new(param => {
		if (Enum.TryParse(param, ignoreCase: true, out ImageFitMode mode)) {
			ImageFitMode = mode;
			if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
				switch (mode) {
					case ImageFitMode.FitWidth:
						displayer.ImageViewer.FitWidth(alignTop: true);
						break;
					case ImageFitMode.ActualSize:
						displayer.ActualSize();
						break;
					default:
						displayer.ImageViewer.FitToWindow();
						break;
				}
			}
		}
	});

	private DelegateCommand? toggleImageFlipHorizontalCommand;
	public IDelegateCommand ToggleImageFlipHorizontalCommand => toggleImageFlipHorizontalCommand ??= new(() => {
		if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
			displayer.ToggleFlipHorizontal();
		}
	});

	private DelegateCommand? toggleImageFlipVerticalCommand;
	public IDelegateCommand ToggleImageFlipVerticalCommand => toggleImageFlipVerticalCommand ??= new(() => {
		if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
			displayer.ToggleFlipVertical();
		}
	});

	public GridDefinitionModel LeftSideGrid { get; } = new(true, 150, new GridLength(220, GridUnitType.Pixel));
	public GridDefinitionModel RightSideGrid { get; } = new(false, 150, new GridLength(300, GridUnitType.Pixel));

	private E621MainViewModel? subscribedMainViewModel;

	internal E621MainViewModel? MainViewModel => subscribedMainViewModel ?? ParentViewModel?.TabItem?.ParentViewModel;

	public bool IsImmersiveFullScreen => MainViewModel?.IsImmersiveFullScreen == true;

	public bool? LeftPanelExpandedOverride => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowLeftPanel : null;

	public bool? RightPanelExpandedOverride => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowRightPanel : null;

	public bool EffectiveLeftPanelExpanded => LeftPanelExpandedOverride ?? LeftSideGrid.IsExpanded;

	public bool EffectiveRightPanelExpanded => RightPanelExpandedOverride ?? RightSideGrid.IsExpanded;

	public bool ShowSlidePanel {
		get => GetProperty(() => ShowSlidePanel);
		set {
			if (SetProperty(() => ShowSlidePanel, value)) {
				RaisePropertyChanged(() => EffectiveShowSlidePanel);
				SaveLayoutPreference();
			}
		}
	}

	public bool EffectiveShowSlidePanel {
		get => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowSlidePanel : ShowSlidePanel;
		set {
			if (MainViewModel is { IsImmersiveFullScreen: true } main) {
				main.ImmersiveShowSlidePanel = value;
			} else {
				ShowSlidePanel = value;
			}
		}
	}

	public int RightDockTabIndex {
		get => GetProperty(() => RightDockTabIndex);
		set {
			int clamped = Math.Clamp(value, 0, 2);
			if (SetProperty(() => RightDockTabIndex, clamped)) {
				SaveLayoutPreference();
			}
		}
	}

	public bool HasNotes => Post?.HasNotes == true;

	public bool IsLoadingNotes {
		get => GetProperty(() => IsLoadingNotes);
		set {
			if (SetProperty(() => IsLoadingNotes, value)) {
				RaisePropertyChanged(() => NotesToggleToolTip);
			}
		}
	}

	public string NotesToggleToolTip => LocalizationService.Instance.GetString(
		IsLoadingNotes ? LocKeys.E621_Detail_NotesLoading : LocKeys.E621_Detail_NotesToggleShowHide);

	public bool ShowNotes {
		get => AppSettingsService.Instance.Model.ShowImageNotes;
		set {
			if (AppSettingsService.Instance.Model.ShowImageNotes == value) {
				return;
			}

			AppSettingsService.Instance.Model.ShowImageNotes = value;
			AppSettingsService.Instance.SaveSettings();
			RaisePropertyChanged(() => ShowNotes);
			ImageDisplayer.NotifyShowNotesPreferenceChanged();
		}
	}

	public PostsViewModel? ParentViewModel {
		get => GetProperty(() => ParentViewModel);
		private set => SetProperty(() => ParentViewModel, value);
	}

	protected override void OnInitializeInRuntime() {
		base.OnInitializeInRuntime();
		if (appProfileService?.Model != null) {
			ApplyLayoutState(appProfileService.Model.PostDetailLayout);
		}
		AttachLayoutListeners();
		AttachAppSettingsListener();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	internal void SetDetailViewActive(bool isActive) {
		if (isDetailViewActive == isActive) {
			return;
		}
		isDetailViewActive = isActive;
		RefreshPrefetch();
	}

	private void AttachAppSettingsListener() {
		if (!appSettingsSubscribed && eventAggregator != null) {
			appSettingsSubscribed = true;
			eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		}
	}

	private void DetachAppSettingsListener() {
		if (appSettingsSubscribed && eventAggregator != null) {
			appSettingsSubscribed = false;
			eventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(RefreshPrefetchForSettingsChange, DispatcherPriority.Background);
			return;
		}
		RefreshPrefetchForSettingsChange();
	}

	private void RefreshPrefetchForSettingsChange() {
		if (isDetailViewActive && Post != null) {
			RefreshPrefetch();
		} else {
			prefetchCoordinator.RefreshForSettingsChange();
		}
	}

	private void AttachVisiblePostsListener(ObservableCollection<E621Post>? collection) {
		DetachVisiblePostsListener();
		subscribedVisiblePosts = collection;
		if (subscribedVisiblePosts != null) {
			subscribedVisiblePosts.CollectionChanged += OnVisiblePostsCollectionChanged;
		}
	}

	private void DetachVisiblePostsListener() {
		if (subscribedVisiblePosts != null) {
			subscribedVisiblePosts.CollectionChanged -= OnVisiblePostsCollectionChanged;
			subscribedVisiblePosts = null;
		}
	}

	private void OnVisiblePostsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshPrefetch();

	private bool ShouldSkipPrefetch(E621Post candidate) {
		if (tagListsService != null && tagListsService.Evaluate(candidate).IsBlacklisted && !tagListsService.IsRevealed(candidate.ID)) {
			return true;
		}
		return false;
	}

	private void RefreshPrefetch() {
		if (!isDetailViewActive || Post is not { } currentPost || ParentViewModel is not { } postsVm) {
			prefetchCoordinator.Update(Post, null, wrapAround: false, isViewActive: false, shouldSkip: null);
			return;
		}

		IList<E621Post> nav = postsVm.NavigationPosts;
		IReadOnlyList<E621Post> list = nav as IReadOnlyList<E621Post> ?? [.. nav];
		bool wrapAround = !postsVm.IsInfiniteScrollMode;
		prefetchCoordinator.Update(currentPost, list, wrapAround, isViewActive: true, ShouldSkipPrefetch);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RaisePropertyChanged(() => SlideshowToolTip);
		RaisePropertyChanged(() => HighlightButtonToolTip);
		RaisePropertyChanged(() => NotesToggleToolTip);
		RaisePropertyChanged(() => ReloadPostToolTip);
		RaisePropertyChanged(() => ExemptPostMenuHeader);
		RaisePropertyChanged(() => HidePostMenuHeader);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
		RaisePropertyChanged(() => ImageViewModeToolTip);
		RaisePropertyChanged(() => FitWindowShortcutText);
		RaisePropertyChanged(() => FitWidthShortcutText);
		RaisePropertyChanged(() => ActualSizeShortcutText);
		RaisePropertyChanged(() => UpvoteToolTip);
		RaisePropertyChanged(() => DownvoteToolTip);
	}

	private void AttachLayoutListeners() {
		if (layoutSubscribed) {
			return;
		}
		layoutSubscribed = true;
		LeftSideGrid.PropertyChanged += OnSideGridPropertyChanged;
		RightSideGrid.PropertyChanged += OnSideGridPropertyChanged;
	}

	private void DetachLayoutListeners() {
		if (!layoutSubscribed) {
			return;
		}
		layoutSubscribed = false;
		LeftSideGrid.PropertyChanged -= OnSideGridPropertyChanged;
		RightSideGrid.PropertyChanged -= OnSideGridPropertyChanged;
	}

	private void OnSideGridPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(GridDefinitionModel.IsExpanded)) {
			RaisePropertyChanged(() => EffectiveLeftPanelExpanded);
			RaisePropertyChanged(() => EffectiveRightPanelExpanded);
			SaveLayoutPreference();
		} else if (e.PropertyName == nameof(GridDefinitionModel.LastSize)) {
			SaveLayoutPreference();
		}
	}

	internal void ApplyLayoutState(PostDetailLayoutState? layout) {
		if (layout == null) {
			return;
		}

		isRestoringLayout = true;
		try {
			double leftWidth = Math.Clamp(double.IsFinite(layout.LeftSideWidth) ? layout.LeftSideWidth : 220, 150, 300);
			double rightWidth = Math.Clamp(double.IsFinite(layout.RightSideWidth) ? layout.RightSideWidth : 300, 150, 500);
			LeftSideGrid.LastSize = new GridLength(leftWidth, GridUnitType.Pixel);
			LeftSideGrid.IsExpanded = layout.LeftSideExpanded;
			RightSideGrid.LastSize = new GridLength(rightWidth, GridUnitType.Pixel);
			RightSideGrid.IsExpanded = layout.RightSideExpanded;
			ShowSlidePanel = layout.ShowSlidePanel;
			RightDockTabIndex = Math.Clamp(layout.RightDockTabIndex, 0, 2);
			SlideshowIntervalSeconds = Math.Clamp(double.IsFinite(layout.SlideshowIntervalSeconds) ? layout.SlideshowIntervalSeconds : 5, 1, 60);
			SlideshowShuffle = layout.SlideshowShuffle;
			ImageFitMode = Enum.IsDefined(layout.ImageFitMode) ? layout.ImageFitMode : ImageFitMode.FitWindow;
		} finally {
			isRestoringLayout = false;
		}
	}

	internal PostDetailLayoutState CaptureLayoutState() => new() {
		LeftSideExpanded = LeftSideGrid.IsExpanded,
		LeftSideWidth = LeftSideGrid.LastSize.IsAbsolute ? Math.Clamp(LeftSideGrid.LastSize.Value, 150, 300) : 220,
		RightSideExpanded = RightSideGrid.IsExpanded,
		RightSideWidth = RightSideGrid.LastSize.IsAbsolute ? Math.Clamp(RightSideGrid.LastSize.Value, 150, 500) : 300,
		ShowSlidePanel = ShowSlidePanel,
		RightDockTabIndex = Math.Clamp(RightDockTabIndex, 0, 2),
		SlideshowIntervalSeconds = SlideshowIntervalSeconds,
		SlideshowShuffle = SlideshowShuffle,
		ImageFitMode = ImageFitMode,
	};

	private void SaveLayoutPreference() {
		if (isRestoringLayout) {
			return;
		}

		appProfileService.Model.PostDetailLayout = CaptureLayoutState();
		appProfileService.ScheduleSave();
	}

	internal void SetPendingRestoreSession(PostDetailSessionState? session) {
		PendingRestoreSession = session;
		if (session?.Layout != null) {
			ApplyLayoutState(session.Layout);
		}
	}

	internal PostDetailSessionState? CaptureDetailSessionState() {
		if (Post is not { } post) {
			return null;
		}

		long? videoPosMs = null;
		ImageViewportState? imageViewport = null;

		UserControl? root = UserControlService?.Object;
		if (root != null) {
			if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer) {
				videoPosMs = videoDisplayer.CapturePositionMs(post.ID);
			}
			if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer) {
				imageViewport = imageDisplayer.CaptureViewport(post.ID);
			}
		}

		if (videoPosMs == null && PendingRestoreSession is { } pendingVideo && pendingVideo.PostId == post.ID) {
			videoPosMs = pendingVideo.VideoPositionMs;
		}
		if (imageViewport == null && PendingRestoreSession is { } pendingImage && pendingImage.PostId == post.ID) {
			imageViewport = pendingImage.ImageViewport;
		}

		return new PostDetailSessionState {
			PostId = post.ID,
			VideoPositionMs = videoPosMs,
			ImageViewport = imageViewport,
			Layout = CaptureLayoutState(),
		};
	}

	private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is T match) {
				return match;
			}
			if (FindVisualChild<T>(child) is { } found) {
				return found;
			}
		}
		return null;
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);

		if (ParentViewModel is not null) {
			ParentViewModel.DetachDetailViewModel(this);
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
		}

		DetachUserService();
		DetachTagListsService();
		DetachMainViewModel();
		DetachVisiblePostsListener();

		Post = null;

		if (parentViewModel is not PostsViewModel postsViewModel) {
			ParentViewModel = null;
			return;
		}

		ParentViewModel = postsViewModel;
		AttachMainViewModel(postsViewModel.TabItem?.ParentViewModel);
		AttachUserService();
		AttachTagListsService();
		AttachShowNotesPreference();
		AttachVisiblePostsListener(postsViewModel.VisiblePosts);
		ParentViewModel.AttachDetailViewModel(this);
		ParentViewModel.CurrentPostChanged += PostsViewModel_CurrentPostChanged;
		ParentViewModel.SelectionChanged += PostsViewModel_SelectionChanged;
		ParentViewModel.PropertyChanged += ParentViewModel_PropertyChanged;
		Post = postsViewModel.CurrentPost;
		RefreshHighlights();
		RaiseInteractionCommands();
		RefreshPrefetch();
		if (Post != null) {
			Focus();
		}
	}

	private void AttachShowNotesPreference() {
		if (!showNotesSubscribed) {
			showNotesSubscribed = true;
			ImageDisplayer.ShowNotesPreferenceChanged += OnShowNotesPreferenceChanged;
		}
	}

	private void DetachShowNotesPreference() {
		if (showNotesSubscribed) {
			showNotesSubscribed = false;
			ImageDisplayer.ShowNotesPreferenceChanged -= OnShowNotesPreferenceChanged;
		}
	}

	private void OnShowNotesPreferenceChanged() => RaisePropertyChanged(() => ShowNotes);

	public void Dispose() {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		isDetailViewActive = false;
		prefetchCoordinator.Dispose();
		StopSlideshow();
		CancelReloadDetailCts();
		pulseResetTimer?.Stop();
		DetachVisiblePostsListener();
		if (ParentViewModel is not null) {
			ParentViewModel.DetachDetailViewModel(this);
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
			ParentViewModel = null;
		}
		DetachUserService();
		DetachTagListsService();
		DetachShowNotesPreference();
		DetachAppSettingsListener();
		DetachMainViewModel();
		DetachLayoutListeners();
		Post = null;
	}

	private void AttachMainViewModel(E621MainViewModel? mainViewModel) {
		DetachMainViewModel();
		subscribedMainViewModel = mainViewModel;
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
		}
		RaiseImmersivePanelProperties();
	}

	private void DetachMainViewModel() {
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged -= OnMainViewModelPropertyChanged;
			subscribedMainViewModel = null;
		}
	}

	private void OnMainViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(E621MainViewModel.IsImmersiveFullScreen)
			or nameof(E621MainViewModel.ImmersiveShowLeftPanel)
			or nameof(E621MainViewModel.ImmersiveShowRightPanel)
			or nameof(E621MainViewModel.ImmersiveShowSlidePanel)) {
			RaiseImmersivePanelProperties();
		}
	}

	private void RaiseImmersivePanelProperties() {
		RaisePropertyChanged(() => IsImmersiveFullScreen);
		RaisePropertyChanged(() => LeftPanelExpandedOverride);
		RaisePropertyChanged(() => RightPanelExpandedOverride);
		RaisePropertyChanged(() => EffectiveLeftPanelExpanded);
		RaisePropertyChanged(() => EffectiveRightPanelExpanded);
		RaisePropertyChanged(() => EffectiveShowSlidePanel);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuIcon);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
	}

	public IconNameEnum ImmersiveFullscreenMenuIcon =>
		IsImmersiveFullScreen ? IconNameEnum.FullScreenMinimize_Regular : IconNameEnum.FullScreenMaximize_Regular;

	public string ImmersiveFullscreenMenuHeader =>
		LocalizationService.Instance.GetString(IsImmersiveFullScreen ? LocKeys.E621_Main_ExitImmersiveFullscreen : LocKeys.E621_Main_ImmersiveFullscreenMenu);

	private DelegateCommand? toggleImmersiveFullscreenCommand;
	public IDelegateCommand ToggleImmersiveFullscreenCommand => toggleImmersiveFullscreenCommand ??= new(() => MainViewModel?.ToggleImmersiveFullscreen());

	private void AttachTagListsService() {
		if (ParentViewModel == null) {
			return;
		}

		tagListsService = TagListsService.TryGet(ParentViewModel.ModuleType);
		if (tagListsService != null) {
			tagListsService.Changed += OnTagListsChanged;
		}
		hiddenPostsService = HiddenPostsService.TryGet(ParentViewModel.ModuleType);
		if (hiddenPostsService != null) {
			hiddenPostsService.Changed += OnHiddenPostsChanged;
		}
		exemptPostsService = ExemptPostsService.TryGet(ParentViewModel.ModuleType);
		if (exemptPostsService != null) {
			exemptPostsService.Changed += OnExemptPostsChanged;
		}
	}

	private void DetachTagListsService() {
		if (tagListsService != null) {
			tagListsService.Changed -= OnTagListsChanged;
			tagListsService = null;
		}
		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
			hiddenPostsService = null;
		}
		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
			exemptPostsService = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) {
		RefreshHighlights();
		RefreshPrefetch();
	}

	private void OnHiddenPostsChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => IsCurrentPostHidden);
		RaisePropertyChanged(() => HidePostMenuHeader);
		RefreshPrefetch();
	}

	private void OnExemptPostsChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => IsCurrentPostExempt);
		RaisePropertyChanged(() => ExemptPostMenuHeader);
		RefreshPrefetch();
	}

	private void AttachUserService() {
		if (ParentViewModel == null || RW.Base.WPF.Extensions.IoC.Container == null) {
			return;
		}

		userService = E621UserService.GetUserService(ParentViewModel.ModuleType);
		userService.LoginChanged += OnLoginChanged;
	}

	private void DetachUserService() {
		userService?.LoginChanged -= OnLoginChanged;
		userService = null;
	}

	private void OnLoginChanged(E621User? user, E621Post? avatar) => RaiseInteractionCommands();

	private void PostsViewModel_CurrentPostChanged(PostsViewModel sender, E621Post? args) {
		Post = args;
		Focus();
	}

	private void PostsViewModel_SelectionChanged(PostsViewModel sender, EventArgs args) => RaisePropertyChanged(() => IsCurrentPostSelected);

	private void ParentViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(PostsViewModel.DownloadIndexVersion)) {
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
			openDownloadedFileCommand?.RaiseCanExecuteChanged();
			revealDownloadedFileCommand?.RaiseCanExecuteChanged();
		} else if (e.PropertyName == nameof(PostsViewModel.CommentsTabRequestVersion)) {
			RaisePropertyChanged(() => CommentsTabRequest);
			EnsureRightDockVisible();
		}
	}

	public int CommentsTabRequest => ParentViewModel?.CommentsTabRequestVersion ?? 0;

	public void EnsureRightDockVisible() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowRightPanel = true;
		} else {
			RightSideGrid.IsExpanded = true;
		}
	}

	public void Focus() {
		if (DispatcherService?.Dispatcher is not { } dispatcher) {
			return;
		}

		void ApplyCenterFocus(bool guardExistingInput) {
			if (UserControlService?.Object is not { IsVisible: true } root || Post == null) {
				return;
			}
			if (guardExistingInput
				&& (ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
					|| LeftHandNavigationHelper.FindOpenContextMenu() != null)) {
				return;
			}

			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(root),
				reclaimFromOwnedWindow: true);

			if (root is PostDetailView detailView) {
				detailView.CenterRegionHost.Focusable = true;
				detailView.CenterRegionHost.Focus();
				Keyboard.Focus(detailView.CenterRegionHost);
			} else {
				root.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}
		}

		_ = dispatcher.BeginInvoke(() => ApplyCenterFocus(guardExistingInput: false), DispatcherPriority.Loaded);
		_ = dispatcher.BeginInvoke(() => ApplyCenterFocus(guardExistingInput: true), DispatcherPriority.Input);
	}


	// Keyboard shortcuts are dispatched centrally by E621ShortcutDispatcher.

	private DelegateCommand? toggleLeftPanelCommand;
	public IDelegateCommand ToggleLeftPanelCommand => toggleLeftPanelCommand ??= new(ToggleLeftPanel);
	private void ToggleLeftPanel() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowLeftPanel = !main.ImmersiveShowLeftPanel;
		} else {
			LeftSideGrid.IsExpanded = !LeftSideGrid.IsExpanded;
		}
	}

	private DelegateCommand? toggleRightPanelCommand;
	public IDelegateCommand ToggleRightPanelCommand => toggleRightPanelCommand ??= new(ToggleRightPanel);
	private void ToggleRightPanel() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowRightPanel = !main.ImmersiveShowRightPanel;
		} else {
			RightSideGrid.IsExpanded = !RightSideGrid.IsExpanded;
		}
	}

	public void ToggleSlidePanel() => EffectiveShowSlidePanel = !EffectiveShowSlidePanel;
}
