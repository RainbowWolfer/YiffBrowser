using DevExpress.Mvvm;
using RW.Common.Data;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

internal class PostCardControl : ContentControl, IVariableSizedGridItem, IDisposable {
	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public bool IsSelected {
		get => (bool)GetValue(IsSelectedProperty);
		set => SetValue(IsSelectedProperty, value);
	}

	public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
		nameof(IsSelected),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false, OnIsSelectedChanged)
	);

	private static void OnIsSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostCardControl self) {
			self.UpdateVisualState();
		}
	}

	public bool IsSelectionMode {
		get => (bool)GetValue(IsSelectionModeProperty);
		set => SetValue(IsSelectionModeProperty, value);
	}

	public static readonly DependencyProperty IsSelectionModeProperty = DependencyProperty.Register(
		nameof(IsSelectionMode),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false, OnIsSelectionModeChanged)
	);

	private static void OnIsSelectionModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostCardControl self) {
			self.UpdateVisualState();
		}
	}

	public bool IsHot {
		get => (bool)GetValue(IsHotProperty);
		private set => SetValue(IsHotPropertyKey, value);
	}

	public static readonly DependencyPropertyKey IsHotPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsHot),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsHotProperty = IsHotPropertyKey.DependencyProperty;

	public E621Post Post {
		get => (E621Post)GetValue(PostProperty.DependencyProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyPropertyKey PostProperty = DependencyProperty.RegisterReadOnly(
		nameof(Post),
		typeof(E621Post),
		typeof(PostCardControl),
		new PropertyMetadata(null)
	);

	public PostLoadingStatus LoadingStatus {
		get => (PostLoadingStatus)GetValue(LoadingStatusProperty);
		private set => SetValue(LoadingStatusPropertyKey, value);
	}

	public static readonly DependencyPropertyKey LoadingStatusPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingStatus),
		typeof(PostLoadingStatus),
		typeof(PostCardControl),
		new PropertyMetadata(PostLoadingStatus.NotStarted)
	);

	public static readonly DependencyProperty LoadingStatusProperty = LoadingStatusPropertyKey.DependencyProperty;

	public bool IsInViewport {
		get => (bool)GetValue(IsInViewportProperty);
		private set => SetValue(IsInViewportPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsInViewportPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsInViewport),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsInViewportProperty = IsInViewportPropertyKey.DependencyProperty;

	public bool IsVisualRealized {
		get => (bool)GetValue(IsVisualRealizedProperty);
		private set => SetValue(IsVisualRealizedPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsVisualRealizedPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsVisualRealized),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsVisualRealizedProperty = IsVisualRealizedPropertyKey.DependencyProperty;


	public double LoadingProgress {
		get => (double)GetValue(LoadingProgressProperty);
		private set => SetValue(LoadingProgressPropertyKey, value);
	}

	public static readonly DependencyPropertyKey LoadingProgressPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingProgress),
		typeof(double),
		typeof(PostCardControl),
		new PropertyMetadata(0d)
	);

	public static readonly DependencyProperty LoadingProgressProperty = LoadingProgressPropertyKey.DependencyProperty;

	public string LoadingStageText {
		get => (string)GetValue(LoadingStageTextProperty);
		private set => SetValue(LoadingStageTextPropertyKey, value);
	}

	private static readonly DependencyPropertyKey LoadingStageTextPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingStageText),
		typeof(string),
		typeof(PostCardControl),
		new PropertyMetadata("Waiting...")
	);

	public static readonly DependencyProperty LoadingStageTextProperty = LoadingStageTextPropertyKey.DependencyProperty;

	private BitmapCacheItem? lastLoadingSource;
	private CacheLoadingModel? lastLoadingArgs;

	public string LoadingErrorMessage {
		get => (string)GetValue(LoadingErrorMessageProperty);
		private set => SetValue(LoadingErrorMessagePropertyKey, value);
	}

	private static readonly DependencyPropertyKey LoadingErrorMessagePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingErrorMessage),
		typeof(string),
		typeof(PostCardControl),
		new PropertyMetadata(string.Empty)
	);

	public static readonly DependencyProperty LoadingErrorMessageProperty = LoadingErrorMessagePropertyKey.DependencyProperty;

	private DelegateCommand? retryLoadCommand;
	public IDelegateCommand RetryLoadCommand => retryLoadCommand ??= new(() => {
		lastLoadingArgs = null;
		LoadingErrorMessage = string.Empty;
		LoadingStageText = LocalizationService.Instance.GetString(LocKeys.CacheStage_Retrying);
		LoadingStatus = PostLoadingStatus.NotStarted;
		ImageLoader.Retry();
	});



	public GifImage? GifImage {
		get => (GifImage)GetValue(GifImageProperty);
		set => SetValue(GifImageProperty, value);
	}

	public static readonly DependencyProperty GifImageProperty = DependencyProperty.Register(
		nameof(GifImage),
		typeof(GifImage),
		typeof(PostCardControl),
		new PropertyMetadata(null)
	);

	public BitmapImage? BitmapImage {
		get => (BitmapImage)GetValue(BitmapImageProperty);
		set => SetValue(BitmapImageProperty, value);
	}

	public static readonly DependencyProperty BitmapImageProperty = DependencyProperty.Register(
		nameof(BitmapImage),
		typeof(BitmapImage),
		typeof(PostCardControl),
		new PropertyMetadata(null)
	);


	public GifAutoPlayType GifAutoPlayType {
		get => (GifAutoPlayType)GetValue(GifAutoPlayTypeProperty);
		set => SetValue(GifAutoPlayTypeProperty, value);
	}

	public static readonly DependencyProperty GifAutoPlayTypeProperty = DependencyProperty.Register(
		nameof(GifAutoPlayType),
		typeof(GifAutoPlayType),
		typeof(PostCardControl),
		new PropertyMetadata(GifAutoPlayType.WhenMouseOver)
	);


	public bool IsDownloaded {
		get => (bool)GetValue(IsDownloadedProperty);
		set => SetValue(IsDownloadedProperty, value);
	}

	public bool IsViewed {
		get => (bool)GetValue(IsViewedProperty);
		set => SetValue(IsViewedProperty, value);
	}

	public int ExtraHighlightCount {
		get => (int)GetValue(ExtraHighlightCountProperty);
		set => SetValue(ExtraHighlightCountProperty, value);
	}

	public static readonly DependencyProperty ExtraHighlightCountProperty = DependencyProperty.Register(
		nameof(ExtraHighlightCount),
		typeof(int),
		typeof(PostCardControl),
		new PropertyMetadata(0)
	);

	public string ExtraHighlightToolTip {
		get => (string)GetValue(ExtraHighlightToolTipProperty);
		set => SetValue(ExtraHighlightToolTipProperty, value);
	}

	public static readonly DependencyProperty ExtraHighlightToolTipProperty = DependencyProperty.Register(
		nameof(ExtraHighlightToolTip),
		typeof(string),
		typeof(PostCardControl),
		new PropertyMetadata(string.Empty)
	);

	public ObservableCollection<HighlightBadge> HighlightBadges { get; } = [];

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(PostCardControl),
		new PropertyMetadata(ModuleType.E621)
	);

	public static readonly DependencyProperty IsDownloadedProperty = DependencyProperty.Register(
		nameof(IsDownloaded),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsViewedProperty = DependencyProperty.Register(
		nameof(IsViewed),
		typeof(bool),
		typeof(PostCardControl),
		new PropertyMetadata(false)
	);


	public int ColSpan {
		get => (int)GetValue(ColSpanProperty);
		set => SetValue(ColSpanProperty, value);
	}

	public static readonly DependencyProperty ColSpanProperty = DependencyProperty.Register(
		nameof(ColSpan),
		typeof(int),
		typeof(PostCardControl),
		new PropertyMetadata(0, OnColSpanChanged)
	);

	private static void OnColSpanChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostCardControl self) {
			self.Raise(nameof(ColSpan));
		}
	}

	public int RowSpan {
		get => (int)GetValue(RowSpanProperty);
		set => SetValue(RowSpanProperty, value);
	}

	public static readonly DependencyProperty RowSpanProperty = DependencyProperty.Register(
		nameof(RowSpan),
		typeof(int),
		typeof(PostCardControl),
		new PropertyMetadata(0, OnRowSpanChanged)
	);

	private static void OnRowSpanChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostCardControl self) {
			self.Raise(nameof(RowSpan));
		}
	}

	public PostImageLoader ImageLoader { get; }

	private readonly PostsViewModel parentViewModel;
	private readonly IViewConfigService viewConfigService;
	private readonly E621UserService userService;

	private bool inViewport;
	private bool inRealizationBand;
	private bool inRetentionWindow;
	private bool forceVisualRealized;
	private bool listActive = true;
	private bool themeSubscribed;
	private ListBoxItem? parentItem;
	private DependencyPropertyDescriptor? parentPressedDescriptor;

	public PostCardControl(PostsViewModel parentViewModel, IViewConfigService viewConfigService, E621Post post) {
		this.parentViewModel = parentViewModel;
		this.viewConfigService = viewConfigService;
		userService = E621UserService.GetUserService(parentViewModel.ModuleType);
		userService.LoginChanged += OnLoginChanged;

		Post = post;
		ModuleType = parentViewModel.ModuleType;
		GifAutoPlayType = AppSettingsService.Instance.Model.GifAutoPlayType;

		ImageLoader = new PostImageLoader(post, subscribeImmediately: false);
		ImageLoader.Progress += ImageLoader_Progress;
		ImageLoader.ImageChanged += ImageLoader_ImageChanged;
		ImageLoader.ImageGifChanged += ImageLoader_ImageGifChanged;

		viewConfigService.PostItemSizeChanged += ViewConfigService_PostItemSizeChanged;
		parentViewModel.CurrentPostChanged += ParentViewModel_CurrentPostChanged;
		parentViewModel.PropertyChanged += ParentViewModel_PropertyChanged;

		IsVisibleChanged += (_, e) => {
			if (e.NewValue is false) {
				inViewport = false;
				IsInViewport = false;
				UpdateLoad();
			} else if (e.NewValue is true) {
				FindParent<PostCardListBox>(this)?.ScheduleRefreshDownloadVisibility();
			}
		};
		Loaded += (_, _) => {
			SubscribeThemeChanged();
			HookParentPressed();
			UpdateVisualState(useTransitions: false);
			FindParent<PostCardListBox>(this)?.ScheduleRefreshDownloadVisibility();
		};
		Unloaded += (_, _) => {
			UnsubscribeThemeChanged();
			UnhookParentPressed();
			inViewport = false;
			IsInViewport = false;
			UpdateLoad();
		};

		CalculateSpans();
		SyncListActive();
		IsSelectionMode = parentViewModel.IsMultiSelecting;
	}

	public void Dispose() {
		UnsubscribeThemeChanged();
		viewConfigService.PostItemSizeChanged -= ViewConfigService_PostItemSizeChanged;
		parentViewModel.CurrentPostChanged -= ParentViewModel_CurrentPostChanged;
		parentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
		userService.LoginChanged -= OnLoginChanged;
		UnhookScoreButton();
		UnhookParentPressed();

		ImageLoader.Progress -= ImageLoader_Progress;
		ImageLoader.ImageChanged -= ImageLoader_ImageChanged;
		ImageLoader.ImageGifChanged -= ImageLoader_ImageGifChanged;
		ImageLoader.Dispose();
	}

	private void ParentViewModel_CurrentPostChanged(PostsViewModel sender, E621Post? args) {
		SyncListActive();
		UpdateLoad();
	}

	private void SyncListActive() => listActive = !parentViewModel.CurrentHasPost || parentViewModel.CurrentPost?.ID == Post.ID;

	public void SetInViewport(bool visible) => SetViewportState(visible, inRealize: visible, inRetention: visible);

	public void SetViewportBand(bool visible, bool inRetention) =>
		SetViewportState(visible, inRealize: visible, inRetention: inRetention);

	public void SetViewportState(bool inActive, bool inRealize, bool inRetention, bool forceRealize = false) {
		bool effectiveRealize = inActive || inRealize;
		bool effectiveRetention = effectiveRealize || inRetention || forceRealize;
		bool keepForDetail = parentViewModel.CurrentPost?.ID == Post.ID;

		bool nextRealized;
		if (effectiveRealize || forceRealize || keepForDetail) {
			nextRealized = true;
		} else if (!effectiveRetention) {
			nextRealized = false;
		} else {
			nextRealized = IsVisualRealized;
		}

		if (inViewport == inActive
			&& inRealizationBand == effectiveRealize
			&& inRetentionWindow == effectiveRetention
			&& forceVisualRealized == forceRealize
			&& IsVisualRealized == nextRealized) {
			return;
		}

		inViewport = inActive;
		inRealizationBand = effectiveRealize;
		inRetentionWindow = effectiveRetention;
		forceVisualRealized = forceRealize;
		IsInViewport = inActive;
		if (IsVisualRealized != nextRealized) {
			IsVisualRealized = nextRealized;
		}
		UpdateLoad();
	}

	public bool HasLoadedMedia => BitmapImage != null || GifImage != null;

	private void UpdateLoad() {
		bool keepForDetail = parentViewModel.CurrentPost?.ID == Post.ID;
		if (keepForDetail && !IsVisualRealized) {
			IsVisualRealized = true;
		}

		if (IsVisualRealized && !HasLoadedMedia && (listActive || keepForDetail)) {
			ImageLoader.TryApplyCachedImmediately();
		}

		if (!listActive || (!inViewport && !keepForDetail)) {
			if (!keepForDetail) {
				if (!inRetentionWindow && !IsVisualRealized) {
					ReleaseFarOffscreenMedia();
				} else {
					ImageLoader.Pause();
				}
			}
			return;
		}

		ImageLoader.Initialize(MediaDownloadPriority.Visible);
	}

	internal void ReleaseFarOffscreenMedia() {
		ImageLoader.SuspendOffscreen();
		if (BitmapImage != null || GifImage != null) {
			BitmapImage = null;
			GifImage = null;
			if (LoadingStatus == PostLoadingStatus.HasCompleted) {
				LoadingStatus = PostLoadingStatus.NotStarted;
				LoadingStageText = LocalizationService.Instance.GetString(LocKeys.CacheStage_Waiting);
			}
		}
	}

	private void ViewConfigService_PostItemSizeChanged(IViewConfigService sender, EventArgs args) => CalculateSpans();

	private void CalculateSpans() {
		Vector2 size = Post.GetSize();
		if (size.X <= 0 || size.Y <= 0 || viewConfigService.PostItemHeight <= 0) {
			ColSpan = 1;
			RowSpan = 1;
			return;
		}

		double ratio = size.X / size.Y;
		double h = viewConfigService.PostItemWidth / ratio / viewConfigService.PostItemHeight;
		int h2 = (int)Math.Ceiling(h);
		if (h2 < 1) {
			h2 = 1;
		}

		ColSpan = 1;
		RowSpan = h2;
	}

	private SolidColorBrush? rootBorderBrush;
	private SolidColorBrush? bottomBorderBrush;
	private SolidColorBrush? selectionBadgeBrush;
	private UIElement? selectionHoverOverlay;
	private UIElement? selectionBadge;
	private UIElement? selectionCheck;
	private Button? scoreStatButton;
	private ScaleTransform? imageScale;
	private RotateTransform? imageRotate;
	private TranslateTransform? imageTranslate;
	private bool templateApplied;
	private bool isPressed;
	private IEasingFunction? chromeEasing;

	private static readonly TimeSpan ChromeDuration = TimeSpan.FromMilliseconds(200);
	private static readonly TimeSpan MotionDuration = TimeSpan.FromMilliseconds(300);
	private static readonly IEasingFunction MotionEasing = new CubicEase { EasingMode = EasingMode.EaseOut };
	private static readonly Color BadgeIdleColor = Color.FromArgb(0x99, 0, 0, 0);

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		UnhookScoreButton();
		rootBorderBrush = GetTemplateChild("RootBorderBrush") as SolidColorBrush;
		bottomBorderBrush = GetTemplateChild("BottomBorderBrush") as SolidColorBrush;
		selectionBadgeBrush = GetTemplateChild("SelectionBadgeBrush") as SolidColorBrush;
		selectionHoverOverlay = GetTemplateChild("SelectionHoverOverlay") as UIElement;
		selectionBadge = GetTemplateChild("SelectionBadge") as UIElement;
		selectionCheck = GetTemplateChild("SelectionCheck") as UIElement;
		imageScale = GetTemplateChild("ImageScale") as ScaleTransform;
		imageRotate = GetTemplateChild("ImageRotate") as RotateTransform;
		imageTranslate = GetTemplateChild("ImageTranslate") as TranslateTransform;
		if (imageScale == null && GetTemplateChild("ImageMotion") is Border motionBorder && motionBorder.RenderTransform is TransformGroup group && group.Children.Count >= 3) {
			imageScale = group.Children[0] as ScaleTransform;
			imageRotate = group.Children[1] as RotateTransform;
			imageTranslate = group.Children[2] as TranslateTransform;
		}

		templateApplied = rootBorderBrush != null;
		if (templateApplied) {
			chromeEasing ??= TryFindResource("DefaultEasingFunction") as IEasingFunction;
			HookScoreButton();
			UpdateVisualState(false);
		}
	}

	private void HookScoreButton() {
		UnhookScoreButton();
		scoreStatButton = GetTemplateChild("ScoreStatButton") as Button;
		if (scoreStatButton == null) {
			return;
		}

		scoreStatButton.PreviewMouseRightButtonDown += ScoreStatButton_PreviewMouseRightButtonDown;
		scoreStatButton.PreviewMouseRightButtonUp += ScoreStatButton_PreviewMouseRightButtonUp;
	}

	private void UnhookScoreButton() {
		if (scoreStatButton == null) {
			return;
		}

		scoreStatButton.PreviewMouseRightButtonDown -= ScoreStatButton_PreviewMouseRightButtonDown;
		scoreStatButton.PreviewMouseRightButtonUp -= ScoreStatButton_PreviewMouseRightButtonUp;
		scoreStatButton = null;
	}

	private void ScoreStatButton_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

	private void ScoreStatButton_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (VoteDownCommand.CanExecute(null)) {
			VoteDownCommand.Execute(null);
		}

		e.Handled = true;
	}

	public void ApplyTagLists(PostTagAppearance appearance) {
		IReadOnlyList<HighlightBadge> highlights = appearance.Highlights;
		int take = Math.Min(4, highlights.Count);
		bool badgesSame = HighlightBadges.Count == take;
		if (badgesSame) {
			for (int i = 0; i < take; i++) {
				HighlightBadge current = HighlightBadges[i];
				HighlightBadge next = highlights[i];
				if (current.Name != next.Name || current.TagsSummary != next.TagsSummary || current.Glyph != next.Glyph || current.Color != next.Color) {
					badgesSame = false;
					break;
				}
			}
		}

		if (!badgesSame) {
			HighlightBadges.Clear();
			for (int i = 0; i < take; i++) {
				HighlightBadges.Add(highlights[i]);
			}
		}

		ExtraHighlightCount = Math.Max(0, highlights.Count - take);
		ExtraHighlightToolTip = ExtraHighlightCount > 0
			? string.Join(", ", highlights.Skip(take).Select(h => h.Name))
			: string.Empty;
	}

	private void ImageLoader_Progress(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			_ = Dispatcher.BeginInvoke(ImageLoader_Progress, sender, args);
			return;
		}

		lastLoadingSource = sender;
		lastLoadingArgs = args;
		string tier = ImageLoader.GetTierLabel(sender);
		if (args.HasError) {
			LoadingStatus = PostLoadingStatus.HasError;
			LoadingErrorMessage = args.Exception?.Message ?? LocalizationService.Instance.GetString(LocKeys.E621_PostCard_ImageLoadFailed);
			LoadingStageText = args.FormatStageText(tier);
		} else if (args.HasCompleted) {
			LoadingStatus = PostLoadingStatus.HasCompleted;
			LoadingErrorMessage = string.Empty;
			LoadingStageText = string.Empty;
		} else if (!args.HasStarted) {
			LoadingStatus = PostLoadingStatus.NotStarted;
			LoadingErrorMessage = string.Empty;
			LoadingStageText = args.FormatStageText(tier);
		} else {
			LoadingStatus = PostLoadingStatus.Loading;
			LoadingErrorMessage = string.Empty;
			LoadingProgress = NumberHelper.Remap(args.Progress, 0, 100, 5, 95);
			LoadingStageText = args.FormatStageText(tier);
		}
	}

	internal void RefreshLocalization() {
		if (LoadingStatus == PostLoadingStatus.HasCompleted) {
			return;
		}

		if (lastLoadingSource != null && lastLoadingArgs is { } args) {
			string tier = ImageLoader.GetTierLabel(lastLoadingSource);
			LoadingStageText = args.FormatStageText(tier);
			if (args.HasError && args.Exception == null) {
				LoadingErrorMessage = LocalizationService.Instance.GetString(LocKeys.E621_PostCard_ImageLoadFailed);
			}
		} else if (LoadingStatus == PostLoadingStatus.NotStarted) {
			LoadingStageText = LocalizationService.Instance.GetString(LocKeys.CacheStage_Waiting);
		}
	}

	private void ImageLoader_ImageChanged(PostImageLoader sender, BitmapImage? args) {
		GifImage = null;
		BitmapImage = args;
	}

	private void ImageLoader_ImageGifChanged(PostImageLoader sender, GifImage? args) {
		BitmapImage = null;
		GifImage = args;
	}

	internal void RefreshThemeVisualState() => UpdateVisualState(useTransitions: false);

	private void SubscribeThemeChanged() {
		if (themeSubscribed) {
			return;
		}
		themeSubscribed = true;
		ThemeChangedEvent.GlobalChanged += OnGlobalThemeChanged;
	}

	private void UnsubscribeThemeChanged() {
		if (!themeSubscribed) {
			return;
		}
		themeSubscribed = false;
		ThemeChangedEvent.GlobalChanged -= OnGlobalThemeChanged;
	}

	private void OnGlobalThemeChanged(object? sender, ThemeChangedEventArgs e) {
		if (CheckAccess()) {
			UpdateVisualState(useTransitions: false);
		} else {
			_ = Dispatcher.BeginInvoke(() => UpdateVisualState(useTransitions: false));
		}
	}

	private void HookParentPressed() {
		UnhookParentPressed();
		parentItem = FindParent<ListBoxItem>(this);
		if (parentItem == null) {
			UpdateIsHot();
			return;
		}

		parentPressedDescriptor = DependencyPropertyDescriptor.FromProperty(
			ListBoxItemClickExtension.IsPressedProperty,
			typeof(ListBoxItem));
		parentPressedDescriptor.AddValueChanged(parentItem, OnParentPressedChanged);
		UpdateIsHot();
	}

	private void UnhookParentPressed() {
		if (parentItem != null && parentPressedDescriptor != null) {
			parentPressedDescriptor.RemoveValueChanged(parentItem, OnParentPressedChanged);
		}

		parentPressedDescriptor = null;
		parentItem = null;
		UpdateIsHot();
	}

	private void OnParentPressedChanged(object? sender, EventArgs e) => UpdateIsHot();

	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) {
		base.OnPropertyChanged(e);
		if (e.Property == IsMouseOverProperty) {
			UpdateIsHot();
		}
	}

	private void UpdateIsHot() {
		bool pressed = parentItem != null && ListBoxItemClickExtension.GetIsPressed(parentItem);
		bool hot = IsMouseOver || pressed;
		if (IsHot == hot && isPressed == pressed) {
			return;
		}

		isPressed = pressed;
		IsHot = hot;
		UpdateVisualState();
	}

	private void UpdateVisualState(bool useTransitions = true) {
		if (!templateApplied) {
			return;
		}

		Color border = FindColor("BorderColor", Color.FromRgb(0x3F, 0x3F, 0x46));
		Color footer = FindColor("RegionColor", Color.FromRgb(0x2D, 0x2D, 0x30));
		Color accent = FindAccentColor();
		bool selected = IsSelectionMode && IsSelected;
		bool pressed = isPressed;
		bool hover = IsHot && !pressed;
		bool selectionChrome = IsSelectionMode && (selected || hover || pressed);
		TimeSpan chromeDuration = useTransitions ? ChromeDuration : TimeSpan.Zero;
		TimeSpan motionDuration = useTransitions ? MotionDuration : TimeSpan.Zero;

		double overlay = 0;
		if (pressed) {
			overlay = IsSelectionMode ? 0.34 : 0.16;
		} else if (IsSelectionMode && hover) {
			overlay = 0.22;
		}

		double scale = 1;
		double angle = 0;
		double lift = 0;
		if (pressed) {
			scale = 0.96;
			lift = 2;
		} else if (selected && hover) {
			scale = 1.06;
			angle = -1.35;
			lift = -3;
		} else if (selected) {
			scale = 1.035;
			angle = -0.75;
			lift = -1.5;
		} else if (hover) {
			scale = 1.055;
			angle = 1.15;
			lift = -2.5;
		}

		AnimateColor(rootBorderBrush, selectionChrome ? accent : border, chromeDuration);
		AnimateColor(bottomBorderBrush, selectionChrome ? accent : footer, chromeDuration);
		AnimateColor(selectionBadgeBrush, selected ? accent : BadgeIdleColor, chromeDuration);
		AnimateOpacity(selectionHoverOverlay, overlay, chromeDuration);
		AnimateOpacity(selectionBadge, selected || (IsSelectionMode && (hover || pressed)) ? 1 : 0, chromeDuration);
		AnimateOpacity(selectionCheck, selected ? 1 : 0, chromeDuration);
		AnimateDouble(imageScale, ScaleTransform.ScaleXProperty, scale, motionDuration, MotionEasing);
		AnimateDouble(imageScale, ScaleTransform.ScaleYProperty, scale, motionDuration, MotionEasing);
		AnimateDouble(imageRotate, RotateTransform.AngleProperty, angle, motionDuration, MotionEasing);
		AnimateDouble(imageTranslate, TranslateTransform.YProperty, lift, motionDuration, MotionEasing);
	}

	private Color FindColor(string key, Color fallback) => TryFindResource(key) is Color color ? color : fallback;

	private Color FindAccentColor() {
		if (TryFindResource("PrimaryBrush") is SolidColorBrush brush) {
			return brush.Color;
		}

		return FindColor("PrimaryColor", Color.FromRgb(0xB4, 0x6B, 0xF0));
	}

	private void AnimateColor(SolidColorBrush? brush, Color to, TimeSpan duration) {
		if (brush == null) {
			return;
		}

		if (brush.IsFrozen) {
			return;
		}

		if (duration <= TimeSpan.Zero) {
			brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
			brush.Color = to;
			return;
		}

		brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, duration) {
			EasingFunction = chromeEasing,
		});
	}

	private void AnimateOpacity(UIElement? element, double to, TimeSpan duration) {
		if (element == null) {
			return;
		}

		if (duration <= TimeSpan.Zero) {
			element.BeginAnimation(UIElement.OpacityProperty, null);
			element.Opacity = to;
			return;
		}

		element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, duration) {
			EasingFunction = chromeEasing,
		});
	}

	private void AnimateDouble(Animatable? target, DependencyProperty property, double to, TimeSpan duration, IEasingFunction? easing = null) {
		if (target == null) {
			return;
		}

		if (duration <= TimeSpan.Zero) {
			target.BeginAnimation(property, null);
			target.SetValue(property, to);
			return;
		}

		target.BeginAnimation(property, new DoubleAnimation(to, duration) {
			EasingFunction = easing ?? chromeEasing,
		});
	}

	private static T? FindParent<T>(DependencyObject start) where T : DependencyObject {
		for (DependencyObject? current = ViewHelper.GetParent(start); current != null; current = ViewHelper.GetParent(current)) {
			if (current is T match) {
				return match;
			}
		}

		return null;
	}

	private void ParentViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName != nameof(PostsViewModel.IsMultiSelecting)) {
			return;
		}

		IsSelectionMode = parentViewModel.IsMultiSelecting;
	}

	public bool IsLoggedIn => PostInteractionService.IsLoggedIn(parentViewModel.ModuleType);

	private bool interactionBusy;

	private AsyncCommand? voteUpCommand;
	public IDelegateCommand VoteUpCommand => voteUpCommand ??= new AsyncCommand(() => VoteAsync(1), CanVote);

	private AsyncCommand? voteDownCommand;
	public IDelegateCommand VoteDownCommand => voteDownCommand ??= new AsyncCommand(() => VoteAsync(-1), CanVote);

	private AsyncCommand? toggleFavoriteCommand;
	public IDelegateCommand ToggleFavoriteCommand => toggleFavoriteCommand ??= new AsyncCommand(ToggleFavoriteAsync, CanVote);

	private DelegateCommand? openCommentsCommand;
	public IDelegateCommand OpenCommentsCommand => openCommentsCommand ??= new(OpenComments);

	private bool CanVote() => !interactionBusy && IsLoggedIn;

	private async Task VoteAsync(int score) {
		if (!CanVote()) {
			return;
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.VotePostAsync(Post, parentViewModel.ModuleType, score)) {
				parentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_VoteFailedToast));
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private async Task ToggleFavoriteAsync() {
		if (!CanVote()) {
			return;
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.ToggleFavoriteAsync(Post, parentViewModel.ModuleType)) {
				parentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_FavoriteFailedToast));
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private void OpenComments() => parentViewModel.OpenPostComments(Post);

	private void OnLoginChanged(E621User? user, E621Post? avatar) {
		Raise(nameof(IsLoggedIn));
		RaiseInteractionCommands();
	}

	private void RaiseInteractionCommands() {
		voteUpCommand?.RaiseCanExecuteChanged();
		voteDownCommand?.RaiseCanExecuteChanged();
		toggleFavoriteCommand?.RaiseCanExecuteChanged();
	}

}

public enum PostLoadingStatus {
	NotStarted,
	HasError,
	HasCompleted,
	Loading,
}
