using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class ImageDisplayer : UserControl, IPostDisplayer, INotifyPropertyChanged {

	public E621Post? Post {
		get => (E621Post)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(ImageDisplayer),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ImageDisplayer)d).Update();

	public PostDetailSessionState? RestoreState {
		get => (PostDetailSessionState?)GetValue(RestoreStateProperty);
		set => SetValue(RestoreStateProperty, value);
	}

	public static readonly DependencyProperty RestoreStateProperty = DependencyProperty.Register(
		nameof(RestoreState),
		typeof(PostDetailSessionState),
		typeof(ImageDisplayer),
		new PropertyMetadata(null, OnRestoreStateChanged)
	);

	public ImageFitMode DefaultFitMode {
		get => (ImageFitMode)GetValue(DefaultFitModeProperty);
		set => SetValue(DefaultFitModeProperty, value);
	}

	public static readonly DependencyProperty DefaultFitModeProperty = DependencyProperty.Register(
		nameof(DefaultFitMode),
		typeof(ImageFitMode),
		typeof(ImageDisplayer),
		new FrameworkPropertyMetadata(ImageFitMode.FitWindow, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDefaultFitModeChanged)
	);

	private static void OnDefaultFitModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ImageDisplayer displayer) {
			displayer.RaisePropertyChanged(nameof(IsFitWidthMode));
			displayer.RaisePropertyChanged(nameof(IsFitWindowMode));
			displayer.RaisePropertyChanged(nameof(IsActualSizeMode));
		}
	}

	public bool IsFitWindowMode => DefaultFitMode == ImageFitMode.FitWindow;
	public bool IsFitWidthMode => DefaultFitMode == ImageFitMode.FitWidth;
	public bool IsActualSizeMode => DefaultFitMode == ImageFitMode.ActualSize;

	public bool IsFlippedHorizontal {
		get => ImageViewer.IsFlippedHorizontal;
		set => ImageViewer.IsFlippedHorizontal = value;
	}

	public bool IsFlippedVertical {
		get => ImageViewer.IsFlippedVertical;
		set => ImageViewer.IsFlippedVertical = value;
	}

	private void RaisePropertyChanged(string propertyName) =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

	private static void OnRestoreStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ImageDisplayer displayer) {
			displayer.TryApplyRestoreState();
		}
	}

	private int appliedRestorePostId;

	private void TryApplyRestoreState() {
		if (Post is not { } post || RestoreState is not { } state || state.PostId != post.ID || appliedRestorePostId == post.ID) {
			return;
		}

		appliedRestorePostId = post.ID;
		if (state.ImageViewport != null) {
			ImageViewer.QueueRestoreViewport(state.ImageViewport);
		}
	}

	internal ImageViewportState? CaptureViewport(int postId) {
		if (Post?.ID != postId) {
			return null;
		}

		ImageViewportState? live = ImageViewer.CaptureViewport();
		if (live != null) {
			return live;
		}

		if (appliedRestorePostId != postId && RestoreState is { } state && state.PostId == postId) {
			return state.ImageViewport;
		}

		return null;
	}

	/// <summary>Site the post belongs to; notes are only fetched once it is known.</summary>
	public ModuleType? ModuleType {
		get => (ModuleType?)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType?),
		typeof(ImageDisplayer),
		new PropertyMetadata(null, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageDisplayer displayer = (ImageDisplayer)d;
		if (displayer.Post is { } post && post.GetFileType().IsImage()) {
			displayer.file?.AttachLocalFileResolver(
				E621MediaCacheKeys.CreateDownloadedFileResolver(displayer.ModuleType, post.ID),
				displayer.fileSize);
			displayer.ClearNotes();
			_ = displayer.LoadNotesAsync(post);
		}
	}

	public bool IsFileReady {
		get => (bool)GetValue(IsFileReadyProperty);
		private set => SetValue(IsFileReadyPropertyKey, value);
	}

	public static readonly DependencyPropertyKey IsFileReadyPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsFileReady),
		typeof(bool),
		typeof(ImageDisplayer),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsFileReadyProperty = IsFileReadyPropertyKey.DependencyProperty;

	public LoadingStatus LoadingStatus {
		get => (LoadingStatus)GetValue(LoadingStatusProperty);
		private set => SetValue(LoadingStatusPropertyKey, value);
	}

	private static readonly DependencyPropertyKey LoadingStatusPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingStatus),
		typeof(LoadingStatus),
		typeof(ImageDisplayer),
		new PropertyMetadata(null)
	);

	public static readonly DependencyProperty LoadingStatusProperty = LoadingStatusPropertyKey.DependencyProperty;

	/// <summary>Raised when the toolbar toggle saves <see cref="AppSettingsModel.ShowImageNotes"/>.</summary>
	internal static event Action? ShowNotesPreferenceChanged;

	internal static void NotifyShowNotesPreferenceChanged() => ShowNotesPreferenceChanged?.Invoke();

	public bool ShowNotes => AppSettingsService.Instance.Model.ShowImageNotes;

	public bool IsLoadingNotes {
		get => (bool)GetValue(IsLoadingNotesProperty);
		set => SetValue(IsLoadingNotesProperty, value);
	}

	public static readonly DependencyProperty IsLoadingNotesProperty = DependencyProperty.Register(
		nameof(IsLoadingNotes),
		typeof(bool),
		typeof(ImageDisplayer),
		new PropertyMetadata(false, OnNotesHintChanged)
	);

	public bool NotesLoadFailed { get; private set; }

	public string? NotesHint {
		get {
			if (!ShowNotes) {
				return null;
			}

			if (IsLoadingNotes) {
				return LocalizationService.Instance.GetString(LocKeys.E621_Detail_NotesLoading);
			}

			if (NotesLoadFailed) {
				return LocalizationService.Instance.GetString(LocKeys.E621_Media_NotesLoadFailed);
			}

			if (noteSource.Length > 0 && Notes.Count == 0) {
				return LocalizationService.Instance.GetString(LocKeys.E621_Media_NotesPlacing);
			}

			return null;
		}
	}

	public bool ShowNotesHint => NotesHint != null;

	public ObservableCollection<ImageNoteOverlay> Notes { get; } = [];

	private CancellationTokenSource? notesCts;
	private E621Note[] noteSource = [];
	private string[] notePlainTexts = [];
	private bool notesLoadedForPost;
	private int noteOriginalWidth;
	private int noteOriginalHeight;
	private Rect lastNoteImageRect = Rect.Empty;
	private int noteFront;
	private int currentPostId;

	private static void OnNotesHintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ImageDisplayer)d).RaiseNotesUi();

	public ImageDisplayer() {
		LoadingStatus = new LoadingStatus();
		InitializeComponent();
		ImageViewer.FlipChanged += ImageViewer_FlipChanged;
		Loaded += (_, _) => {
			HookShowNotesPreference(true);
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
			RestoreAfterLoad();
		};
		Unloaded += (_, _) => {
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
			HookShowNotesPreference(false);
			CleanupOnUnload();
		};
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				RestoreAfterLoad();
			}
		};
		PreviewKeyDown += ImageDisplayer_PreviewKeyDown;
		PreviewMouseLeftButtonDown += ImageDisplayer_PreviewMouseLeftButtonDown;
		PreviewMouseMove += ImageDisplayer_PreviewMouseMove;
		PreviewMouseLeftButtonUp += ImageDisplayer_PreviewMouseLeftButtonUp;
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => RaiseNotesUi();

	private void CleanupOnUnload() {
		Unbind();
		ClearNotes();
		DisposeNotesCts();
		ImageViewer.Clear();
	}

	internal bool TryEndReadingNote() => EndReading();

	internal bool IsPointerOverInteractiveOverlay() {
		if (Notes.Any(n => n.IsReading)) {
			return true;
		}
		return HasHoveredDescendant<ImageNoteControl>(this)
			|| HasHoveredDescendant<Controls.LoadingProgresControl>(this);
	}

	private static bool HasHoveredDescendant<T>(DependencyObject root) where T : UIElement {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is T typed && typed.IsVisible && typed.IsMouseOver) {
				return true;
			}
			if (HasHoveredDescendant<T>(child)) {
				return true;
			}
		}
		return false;
	}

	internal void ZoomIn() => ImageViewer.ZoomIn();
	internal void ZoomOut() => ImageViewer.ZoomOut();
	internal void PanBy(double deltaX, double deltaY) => ImageViewer.PanBy(deltaX, deltaY);
	internal void PanBySmooth(double deltaX, double deltaY) => ImageViewer.PanBySmooth(deltaX, deltaY);
	internal void ToggleFitOrActual() => ImageViewer.ToggleFitOrActual();
	internal void FitToWindow() {
		if (DefaultFitMode != ImageFitMode.FitWindow) {
			DefaultFitMode = ImageFitMode.FitWindow;
		} else {
			ImageViewer.FitToWindow();
		}
	}
	internal void ToggleFitWidthMode() {
		if (DefaultFitMode == ImageFitMode.FitWidth) {
			DefaultFitMode = ImageFitMode.FitWindow;
		} else {
			DefaultFitMode = ImageFitMode.FitWidth;
			ImageViewer.FitWidth(alignTop: true);
		}
	}
	internal void ActualSize() => ImageViewer.Actual();
	internal void RotateLeft() => ImageViewer.RotateLeft();
	internal void RotateRight() => ImageViewer.RotateRight();
	internal void ToggleFlipHorizontal() => ImageViewer.ToggleFlipHorizontal();
	internal void ToggleFlipVertical() => ImageViewer.ToggleFlipVertical();

	private void ImageViewer_FlipChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(nameof(IsFlippedHorizontal));
		RaisePropertyChanged(nameof(IsFlippedVertical));
		if (DataContext is PostDetailViewModel detailVm) {
			detailVm.NotifyActiveImageFlipChanged(ImageViewer.IsFlippedHorizontal, ImageViewer.IsFlippedVertical);
		}
		lastNoteImageRect = Rect.Empty;
		RelayoutNotes();
	}
	internal bool OpenContextMenu() => LeftHandNavigationHelper.TryOpenContextMenu(ImageViewer, System.Windows.Controls.Primitives.PlacementMode.Center);

	private void ImageDisplayer_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Escape && EndReading()) {
			e.Handled = true;
		}
	}

	private Point? imageFileDragOrigin;
	private bool imageFileDragForced;

	private static bool IsInsideInteractiveImageOverlay(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = ViewHelper.GetParent(current)) {
			if (current is ImageDisplayer) {
				return false;
			}
			if (current is ButtonBase
				or TextBoxBase
				or ImageNoteControl
				or Controls.LoadingProgresControl
				or Controls.BlacklistCover) {
				return true;
			}
		}
		return false;
	}

	private void ShowDetailToast(string message) =>
		(DataContext as PostDetailViewModel)?.ParentViewModel?.TabItem.ParentViewModel.ShowToast(message);

	private void ImageDisplayer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		imageFileDragOrigin = null;
		imageFileDragForced = false;

		if (e.OriginalSource is not DependencyObject source) {
			return;
		}

		if (ViewHelper.FindVisualParent<ImageNoteControl>(source) != null) {
			return;
		}

		EndReading();

		if (e.StylusDevice != null
			|| e.ClickCount > 1
			|| ImageViewer.HasActiveTouchContacts
			|| Post == null
			|| ModuleType == null
			|| IsInsideInteractiveImageOverlay(source)) {
			return;
		}

		bool forceFileDrag = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0;
		if (!forceFileDrag && ImageViewer.CanPanInViewport) {
			return;
		}

		imageFileDragOrigin = e.GetPosition(this);
		imageFileDragForced = forceFileDrag;
		if (forceFileDrag) {
			e.Handled = true;
		}
	}

	private void ImageDisplayer_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (imageFileDragOrigin is not { } origin) {
			return;
		}

		if (e.LeftButton != MouseButtonState.Pressed
			|| e.StylusDevice != null
			|| ImageViewer.HasActiveTouchContacts
			|| Post is not { } post
			|| ModuleType is not { } moduleType) {
			imageFileDragOrigin = null;
			imageFileDragForced = false;
			return;
		}

		if (!imageFileDragForced && ImageViewer.CanPanInViewport) {
			imageFileDragOrigin = null;
			return;
		}

		if ((e.GetPosition(this) - origin).Length <= PostFileDragHelper.DragThresholdDip) {
			return;
		}

		imageFileDragOrigin = null;
		imageFileDragForced = false;
		ImageViewer.CancelPan();
		PostFileDragHelper.TryBeginDrag(ImageViewer, [post], moduleType, ShowDetailToast);
	}

	private void ImageDisplayer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		imageFileDragOrigin = null;
		imageFileDragForced = false;
	}

	private bool showNotesPrefHooked;

	private void HookShowNotesPreference(bool on) {
		if (on == showNotesPrefHooked) {
			return;
		}

		showNotesPrefHooked = on;
		if (on) {
			ShowNotesPreferenceChanged += OnShowNotesPreferenceChanged;
		} else {
			ShowNotesPreferenceChanged -= OnShowNotesPreferenceChanged;
		}
	}

	private void OnShowNotesPreferenceChanged() {
		lastNoteImageRect = Rect.Empty;
		if (ShowNotes && !notesLoadedForPost && !IsLoadingNotes && Post is { HasNotes: true } post) {
			_ = LoadNotesAsync(post);
			return;
		}

		SetNotesLayoutHook(ShowNotes && noteSource.Length > 0);
		if (!ShowNotes) {
			EndReading();
		}

		RelayoutNotes();
		RaiseNotesUi();
	}

	private void RestoreAfterLoad() {
		if (Post is null) {
			return;
		}

		if (preview == null && sample == null && file == null) {
			Update();
		} else if (ImageViewer.BitmapImage == null && ImageViewer.GifImage == null) {
			Update();
		}
	}

	private void Update() => Update(Post);

	private long fileSize = 0;

	private BitmapCacheItem? preview;
	private BitmapCacheItem? sample;
	private BitmapCacheItem? file;

	private static bool LoadSample =>
		AppSettingsService.Instance.Model.PreviewQuality == PreviewQuality.Sample;

	public void Update(E621Post? post) {
		Unbind();
		ClearNotes();

		if (post is null || !post.GetFileType().IsImage()) {
			currentPostId = 0;
			preview = sample = file = null;
			LoadingStatus.Done();
			IsFileReady = false;
			ImageViewer.Clear();
			return;
		}

		bool postChanged = currentPostId != post.ID;
		currentPostId = post.ID;
		if (postChanged) {
			ImageViewer.Clear();
			if (appliedRestorePostId != post.ID) {
				appliedRestorePostId = 0;
			}
		}

		TryApplyRestoreState();

		if (ShowNotes) {
			_ = LoadNotesAsync(post);
		} else {
			RaiseNotesUi();
		}

		LoadingStatus.Initialize();

		IsFileReady = false;
		fileSize = post.File?.Size ?? 0;

		preview = GetCache(post, E621MediaCacheKeys.Preview, post.Preview?.URL);
		sample = LoadSample ? GetCache(post, E621MediaCacheKeys.Sample, post.Sample?.URL) : null;
		file = GetCache(post, E621MediaCacheKeys.File, post.File?.URL);
		file?.AttachLocalFileResolver(
			E621MediaCacheKeys.CreateDownloadedFileResolver(ModuleType, post.ID),
			fileSize);

		Bind();

		// Show preview/sample already cached from the post card while the full file loads.
		if (!ShowBestAvailable()) {
			ImageViewportState? pending = RestoreState is { } state && state.PostId == post.ID ? state.ImageViewport : null;
			ImageViewer.Clear();
			if (pending != null) {
				ImageViewer.QueueRestoreViewport(pending);
			}
		}

		if (file == null) {
			if (HasDecodedImage(sample) || HasDecodedImage(preview)) {
				LoadingStatus.Done();
			} else {
				LoadingStatus.ErrorClose(LocalizationService.Instance.GetString(LocKeys.E621_Media_NoImageUrl));
			}
			return;
		}

		// HasDecodedImage only means the BitmapImage object exists; it may still be downloading.
		if (file.HasCompleted) {
			LoadingStatus.Done();
			IsFileReady = true;
			return;
		}

		if (preview != null && !preview.HasCompleted && !preview.HasError) {
			preview.Initialize(MediaDownloadPriority.Critical);
			return;
		}

		ContinueAfterPreview();
	}

	private static BitmapCacheItem? GetCache(E621Post post, string variant, string? url) {
		if (url.IsBlank()) {
			return null;
		}
		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, variant, url));
		return item.IsNull ? null : item;
	}

	private static bool HasDecodedImage(BitmapCacheItem? item) => item != null && (item.Image != null || item.GifImage != null);

	private void Unbind() {
		preview?.Updated -= Preview_Updated;
		sample?.Updated -= Sample_Updated;
		file?.Updated -= File_Updated;
		preview = null;
		sample = null;
		file = null;
	}

	private void Bind() {
		preview?.Updated += Preview_Updated;
		sample?.Updated += Sample_Updated;
		file?.Updated += File_Updated;
	}

	private bool ShowBestAvailable() {
		if (HasDecodedImage(file)) {
			SetImageContent(file!);
			return true;
		}
		if (LoadSample && HasDecodedImage(sample)) {
			SetImageContent(sample!);
			return true;
		}
		if (HasDecodedImage(preview)) {
			SetImageContent(preview!);
			return true;
		}
		return false;
	}

	private void ContinueAfterPreview() {
		if (sample != null && !sample.HasCompleted && !sample.HasError) {
			sample.Initialize(MediaDownloadPriority.Critical);
			return;
		}

		StartFullFile();
	}

	private void StartFullFile() {
		if (file == null) {
			LoadingStatus.Done();
			return;
		}

		if (file.HasCompleted) {
			if (HasDecodedImage(file)) {
				SetImageContent(file);
			}
			LoadingStatus.Done();
			IsFileReady = true;
			return;
		}

		file.Initialize(MediaDownloadPriority.Critical);
	}

	private void Preview_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => Preview_Updated(sender, args), DispatcherPriority.Normal);
			return;
		}
		if (!ReferenceEquals(sender, preview)) {
			return;
		}
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		if (args.HasCompleted && !HasDecodedImage(sample) && !HasDecodedImage(file)) {
			SetImageContent(sender);
		}

		ContinueAfterPreview();
	}

	private void Sample_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => Sample_Updated(sender, args), DispatcherPriority.Normal);
			return;
		}
		if (!ReferenceEquals(sender, sample)) {
			return;
		}
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		if (args.HasCompleted && !HasDecodedImage(file)) {
			SetImageContent(sender);
		}

		StartFullFile();
	}

	private void File_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => File_Updated(sender, args), DispatcherPriority.Normal);
			return;
		}
		if (!ReferenceEquals(sender, file)) {
			return;
		}
		if (args.HasCompleted) {
			LoadingStatus.Done();
			if (HasDecodedImage(sender)) {
				SetImageContent(sender);
				IsFileReady = true;
			}
		} else if (args.HasError) {
			LoadingStatus.Error(LocalizationService.Instance.Format(LocKeys.E621_Media_LoadingErrorFormat, args.Exception?.Message ?? string.Empty));
		} else {
			long totalBytes = args.TotalBytes > 0 ? args.TotalBytes : fileSize;
			double? progress = args.Stage == CacheLoadingStage.Downloading && totalBytes > 0
				? (args.BytesReceived > 0
					? Math.Clamp(args.BytesReceived / (double)totalBytes, 0.0, 1.0)
					: args.Progress / 100d)
				: null;
			CacheLoadingModel displayModel = totalBytes > 0 && args.TotalBytes <= 0
				? args with { TotalBytes = totalBytes, BytesReceived = (long)(totalBytes * (args.Progress / 100d)) }
				: args;
			string downloadInfo = displayModel.FormatStageText(includePercent: false);
			LoadingStatus.SetProgress(progress, downloadInfo);
		}
	}

	private void SetImageContent(BitmapCacheItem item) {
		void Apply() {
			if (item.IsGif && item.GifImage != null) {
				ImageViewer.SetGifImage(item.GifImage);
			} else if (item.Image != null) {
				ImageViewer.SetBitmapImage(item.Image);
			}
		}

		if (CheckAccess()) {
			Apply();
			lastNoteImageRect = Rect.Empty;
			_ = Dispatcher.BeginInvoke(() => RelayoutNotes(), DispatcherPriority.Loaded);
		} else {
			_ = Dispatcher.BeginInvoke(() => {
				Apply();
				lastNoteImageRect = Rect.Empty;
				_ = Dispatcher.BeginInvoke(() => RelayoutNotes(), DispatcherPriority.Loaded);
			});
		}
	}

	private DelegateCommand? reloadCommand;
	public IDelegateCommand ReloadCommand => reloadCommand ??= new(Reload);
	private void Reload() {
		file?.Clear(bypassExternalLocalFile: true);
		Update();
	}

	private DelegateCommand? fitToWindowCommand;
	public IDelegateCommand FitToWindowCommand => fitToWindowCommand ??= new(FitToWindow);

	private DelegateCommand? toggleFitWidthCommand;
	public IDelegateCommand ToggleFitWidthCommand => toggleFitWidthCommand ??= new(ToggleFitWidthMode);

	private DelegateCommand? actualSizeCommand;
	public IDelegateCommand ActualSizeCommand => actualSizeCommand ??= new(ActualSize);

	private DelegateCommand? flipHorizontalCommand;
	public IDelegateCommand FlipHorizontalCommand => flipHorizontalCommand ??= new(ToggleFlipHorizontal);

	private DelegateCommand? flipVerticalCommand;
	public IDelegateCommand FlipVerticalCommand => flipVerticalCommand ??= new(ToggleFlipVertical);

	private DelegateCommand? copyImageCommand;
	public IDelegateCommand CopyImageCommand => copyImageCommand ??= new(CopyImage, CanCopyImage);
	private void CopyImage() {
		System.Windows.Media.Imaging.BitmapSource? bitmap = (System.Windows.Media.Imaging.BitmapSource?)ImageViewer.BitmapImage
			?? ImageViewer.GifImage?.GetPreviewBitmap();
		if (bitmap != null && PostImageClipboardHelper.CopyBitmapToClipboard(bitmap)) {
			(DataContext as PostDetailViewModel)?.ParentViewModel?.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Clipboard_CopiedImage));
		}
	}
	private bool CanCopyImage() => ImageViewer.BitmapImage != null || ImageViewer.GifImage != null;

	private void ImageViewer_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		ImageViewer.ToggleFitOrActual();
		e.Handled = true;
	}

	private void ImageViewer_MouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			ImageViewer.Initialize();
			e.Handled = true;
		}
	}

	private void ClearNotes() {
		DisposeNotesCts();
		noteSource = [];
		notePlainTexts = [];
		notesLoadedForPost = false;
		noteOriginalWidth = 0;
		noteOriginalHeight = 0;
		lastNoteImageRect = Rect.Empty;
		noteFront = 0;
		NotesLoadFailed = false;
		IsLoadingNotes = false;
		Notes.Clear();
		SetNotesLayoutHook(false);
		RaiseNotesUi();
	}

	private void DisposeNotesCts() {
		if (notesCts is { } oldCts) {
			notesCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	private bool notesLayoutHooked;

	/// <summary>LayoutUpdated fires for every layout pass in the window, so only listen while notes exist.</summary>
	private void SetNotesLayoutHook(bool on) {
		if (on == notesLayoutHooked) {
			return;
		}

		notesLayoutHooked = on;
		if (on) {
			ImageViewer.LayoutUpdated += ImageViewer_LayoutUpdated;
		} else {
			ImageViewer.LayoutUpdated -= ImageViewer_LayoutUpdated;
		}
	}

	private void ImageViewer_LayoutUpdated(object? sender, EventArgs e) => RelayoutNotes();

	private async Task LoadNotesAsync(E621Post post) {
		if (!post.HasNotes || ModuleType is not ModuleType moduleType) {
			IsLoadingNotes = false;
			NotesLoadFailed = false;
			RaiseNotesUi();
			return;
		}

		DisposeNotesCts();
		CancellationTokenSource cts = new();
		notesCts = cts;

		noteOriginalWidth = post.File?.Width ?? 0;
		noteOriginalHeight = post.File?.Height ?? 0;
		NotesLoadFailed = false;
		IsLoadingNotes = true;
		RaiseNotesUi();

		try {
			E621Note[] notes = await E621API.GetAPI(moduleType).GetNotesAsync(post.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, post)) {
				return;
			}

			noteSource = [.. notes.Where(n => n.IsActive && n.Width > 0 && n.Height > 0)];
			notePlainTexts = [.. noteSource.Select(n => NoteText.ToPlainText(n.Body))];
			notesLoadedForPost = true;
			IsLoadingNotes = false;
			SetNotesLayoutHook(ShowNotes && noteSource.Length > 0);
			RaiseNotesUi();
			RelayoutNotes();
		} catch (OperationCanceledException) {
		} catch (Exception) {
			if (!cts.IsCancellationRequested) {
				noteSource = [];
				notePlainTexts = [];
				notesLoadedForPost = false;
				Notes.Clear();
				IsLoadingNotes = false;
				NotesLoadFailed = true;
				SetNotesLayoutHook(false);
				RaiseNotesUi();
			}
		}
	}

	private void NotesHint_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (NotesLoadFailed && Post is { } post) {
			e.Handled = true;
			_ = LoadNotesAsync(post);
		}
	}

	internal void ActivateNote(ImageNoteOverlay? note, bool read) {
		if (note == null) {
			return;
		}

		foreach (ImageNoteOverlay other in Notes) {
			if (!ReferenceEquals(other, note)) {
				other.IsReading = false;
			}
		}

		note.ZIndex = ++noteFront;
		if (read) {
			note.IsReading = true;
			note.ClampReadingPosition(ActualWidth, ActualHeight);
			_ = Dispatcher.BeginInvoke(() => FocusNoteReader(this, note), DispatcherPriority.Input);
		}
	}

	private static void FocusNoteReader(DependencyObject root, ImageNoteOverlay note) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is ImageNoteControl control && ReferenceEquals(control.DataContext, note)) {
				control.FocusReader();
				return;
			}

			FocusNoteReader(child, note);
		}
	}

	private bool EndReading() {
		bool hadReading = false;
		foreach (ImageNoteOverlay note in Notes) {
			if (note.IsReading) {
				note.IsReading = false;
				hadReading = true;
			}
		}
		return hadReading;
	}

	private void RelayoutNotes() {
		if (!ShowNotes || noteSource.Length == 0 || noteOriginalWidth < 1 || noteOriginalHeight < 1) {
			if (Notes.Count > 0) {
				Notes.Clear();
			}

			lastNoteImageRect = Rect.Empty;
			return;
		}

		Rect image = ImageViewer.GetDisplayedImageRect();
		if (image.IsEmpty || image.Width < 1 || image.Height < 1) {
			return;
		}

		if (image == lastNoteImageRect && Notes.Count == noteSource.Length) {
			return;
		}

		lastNoteImageRect = image;

		double sx = image.Width / noteOriginalWidth;
		double sy = image.Height / noteOriginalHeight;
		bool flipH = ImageViewer.IsFlippedHorizontal;
		bool flipV = ImageViewer.IsFlippedVertical;

		while (Notes.Count > noteSource.Length) {
			Notes.RemoveAt(Notes.Count - 1);
		}

		for (int i = 0; i < noteSource.Length; i++) {
			E621Note note = noteSource[i];
			double mappedX = flipH ? Math.Max(0, noteOriginalWidth - note.X - note.Width) : note.X;
			double mappedY = flipV ? Math.Max(0, noteOriginalHeight - note.Y - note.Height) : note.Y;
			double left = image.X + (mappedX * sx);
			double top = image.Y + (mappedY * sy);
			double width = Math.Max(8, note.Width * sx);
			double height = Math.Max(8, note.Height * sy);
			string body = i < notePlainTexts.Length ? notePlainTexts[i] : NoteText.ToPlainText(note.Body);

			if (i < Notes.Count) {
				Notes[i].Update(left, top, width, height, body, ActualWidth, ActualHeight);
			} else {
				Notes.Add(new ImageNoteOverlay(left, top, width, height, body, ActualWidth, ActualHeight));
			}
		}

		RaiseNotesUi();
	}

	public bool HasNotes => noteSource.Length > 0;

	public int NoteCount => noteSource.Length;

	private void RaiseNotesUi() {
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNotes)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoteCount)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowNotes)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesLoadFailed)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesHint)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowNotesHint)));
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>e621 note bodies are a small HTML subset; tooltips need plain text.</summary>
internal static partial class NoteText {
	[GeneratedRegex(@"<\s*br\s*/?\s*>|</\s*p\s*>", RegexOptions.IgnoreCase)]
	private static partial Regex LineBreak();

	[GeneratedRegex(@"<[^>]*>")]
	private static partial Regex Tag();

	public static string ToPlainText(string? body) {
		if (string.IsNullOrWhiteSpace(body)) {
			return string.Empty;
		}

		string text = LineBreak().Replace(body, "\n");
		text = Tag().Replace(text, string.Empty);
		return WebUtility.HtmlDecode(text).Trim();
	}
}

public sealed class ImageNoteOverlay : BindableBase {
	private double rawLeft;
	private double rawTop;
	private double viewportWidth;
	private double viewportHeight;

	public ImageNoteOverlay(double left, double top, double width, double height, string body, double viewportWidth = 0, double viewportHeight = 0) {
		Update(left, top, width, height, body, viewportWidth, viewportHeight);
	}

	public double Left {
		get => GetProperty(() => Left);
		private set => SetProperty(() => Left, value);
	}

	public double Top {
		get => GetProperty(() => Top);
		private set => SetProperty(() => Top, value);
	}

	public double Width {
		get => GetProperty(() => Width);
		private set => SetProperty(() => Width, value);
	}

	public double Height {
		get => GetProperty(() => Height);
		private set => SetProperty(() => Height, value);
	}

	public string Body {
		get => GetProperty(() => Body);
		private set => SetProperty(() => Body, value);
	}

	public int ZIndex {
		get => GetProperty(() => ZIndex);
		set => SetProperty(() => ZIndex, value);
	}

	public bool IsReading {
		get => GetProperty(() => IsReading);
		set {
			if (SetProperty(() => IsReading, value)) {
				RaisePropertyChanged(() => DisplayWidth);
				RaisePropertyChanged(() => DisplayHeight);
				ApplyClampedPosition();
			}
		}
	}

	public double DisplayWidth => IsReading ? Math.Max(Width, 180) : Width;

	public double DisplayHeight => IsReading ? Math.Max(Height, 100) : Height;

	public void ClampReadingPosition(double currentViewportWidth, double currentViewportHeight) {
		viewportWidth = currentViewportWidth;
		viewportHeight = currentViewportHeight;
		ApplyClampedPosition();
	}

	public void Update(double left, double top, double width, double height, string body, double currentViewportWidth = 0, double currentViewportHeight = 0) {
		rawLeft = left;
		rawTop = top;
		viewportWidth = currentViewportWidth;
		viewportHeight = currentViewportHeight;
		bool sizeChanged = Math.Abs(Width - width) > 0.01 || Math.Abs(Height - height) > 0.01;
		Width = width;
		Height = height;
		if (Body != body) {
			Body = body;
		}
		if (sizeChanged) {
			RaisePropertyChanged(() => DisplayWidth);
			RaisePropertyChanged(() => DisplayHeight);
		}
		ApplyClampedPosition();
	}

	private void ApplyClampedPosition() {
		double targetLeft = rawLeft;
		double targetTop = rawTop;
		if (IsReading && viewportWidth > 0 && viewportHeight > 0) {
			double maxLeft = Math.Max(4, viewportWidth - DisplayWidth - 4);
			double maxTop = Math.Max(4, viewportHeight - DisplayHeight - 4);
			targetLeft = Math.Clamp(rawLeft, 4, maxLeft);
			targetTop = Math.Clamp(rawTop, 4, maxTop);
		}
		Left = targetLeft;
		Top = targetTop;
	}
}
