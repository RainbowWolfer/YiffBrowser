using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

public class DTextThumbControl : Control {
	static DTextThumbControl() => DefaultStyleKeyProperty.OverrideMetadata(
		typeof(DTextThumbControl),
		new FrameworkPropertyMetadata(typeof(DTextThumbControl)));

	private CancellationTokenSource? loadCts;
	private BitmapCacheItem? bitmapCacheItem;
	private IDisposable? imagePin;
	private Point? mouseDownPoint;
	private MouseButton? mouseDownButton;

	public int PostId {
		get => (int)GetValue(PostIdProperty);
		set => SetValue(PostIdProperty, value);
	}

	public static readonly DependencyProperty PostIdProperty = DependencyProperty.Register(
		nameof(PostId),
		typeof(int),
		typeof(DTextThumbControl),
		new PropertyMetadata(0, OnSourceChanged));

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(DTextThumbControl),
		new PropertyMetadata(ModuleType.E621, OnSourceChanged));

	public E621Post? ResolvedPost {
		get => (E621Post?)GetValue(ResolvedPostProperty);
		private set => SetValue(ResolvedPostPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ResolvedPostPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ResolvedPost),
		typeof(E621Post),
		typeof(DTextThumbControl),
		new PropertyMetadata(null));

	public static readonly DependencyProperty ResolvedPostProperty = ResolvedPostPropertyKey.DependencyProperty;

	public ImageSource? PreviewImage {
		get => (ImageSource?)GetValue(PreviewImageProperty);
		private set => SetValue(PreviewImagePropertyKey, value);
	}

	private static readonly DependencyPropertyKey PreviewImagePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(PreviewImage),
		typeof(ImageSource),
		typeof(DTextThumbControl),
		new PropertyMetadata(null));

	public static readonly DependencyProperty PreviewImageProperty = PreviewImagePropertyKey.DependencyProperty;

	public bool IsLoading {
		get => (bool)GetValue(IsLoadingProperty);
		private set => SetValue(IsLoadingPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsLoadingPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsLoading),
		typeof(bool),
		typeof(DTextThumbControl),
		new PropertyMetadata(false));

	public static readonly DependencyProperty IsLoadingProperty = IsLoadingPropertyKey.DependencyProperty;

	public bool IsUnavailable {
		get => (bool)GetValue(IsUnavailableProperty);
		private set => SetValue(IsUnavailablePropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsUnavailablePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsUnavailable),
		typeof(bool),
		typeof(DTextThumbControl),
		new PropertyMetadata(false));

	public static readonly DependencyProperty IsUnavailableProperty = IsUnavailablePropertyKey.DependencyProperty;

	public bool IsSafeMode {
		get => (bool)GetValue(IsSafeModeProperty);
		private set => SetValue(IsSafeModePropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsSafeModePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsSafeMode),
		typeof(bool),
		typeof(DTextThumbControl),
		new PropertyMetadata(false));

	public static readonly DependencyProperty IsSafeModeProperty = IsSafeModePropertyKey.DependencyProperty;

	public bool IsPressed {
		get => (bool)GetValue(IsPressedProperty);
		private set => SetValue(IsPressedPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsPressedPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsPressed),
		typeof(bool),
		typeof(DTextThumbControl),
		new PropertyMetadata(false));

	public static readonly DependencyProperty IsPressedProperty = IsPressedPropertyKey.DependencyProperty;

	internal E621MainViewModel? MainViewModel { get; set; }
	public Action<DTextLinkTarget>? OnLinkNavigated { get; set; }

	public DTextThumbControl() {
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
		PreviewMouseDown += OnPreviewMouseDownHandler;
		PreviewMouseUp += OnPreviewMouseUpHandler;
		MouseLeave += (_, _) => IsPressed = false;
		LostMouseCapture += (_, _) => IsPressed = false;
		ContextMenuOpening += OnContextMenuOpeningHandler;
	}

	private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is DTextThumbControl control && control.IsLoaded) {
			control.BeginLoad();
		}
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		IsSafeMode = AppConfig.SafeMode;
		BeginLoad();
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) {
		CancelAndReset();
	}

	private void CancelAndReset() {
		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		UnbindBitmap();
	}

	private void UnbindBitmap() {
		if (bitmapCacheItem != null) {
			bitmapCacheItem.Updated -= OnBitmapUpdated;
			bitmapCacheItem = null;
		}
		imagePin?.Dispose();
		imagePin = null;
	}

	private async void BeginLoad() {
		CancelAndReset();
		ResolvedPost = null;
		PreviewImage = null;
		IsUnavailable = false;
		IsLoading = false;

		int postId = PostId;
		ModuleType moduleType = ModuleType;
		IsSafeMode = AppConfig.SafeMode;

		if (postId <= 0 || IsSafeMode) {
			return;
		}

		if (DTextPostPreviewCache.TryGetCached(moduleType, postId, out E621Post? cached)) {
			ApplyResolvedPost(cached);
			return;
		}

		CancellationTokenSource cts = new();
		loadCts = cts;
		IsLoading = true;

		try {
			E621Post? post = await DTextPostPreviewCache.GetPostAsync(moduleType, postId, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(loadCts, cts)) {
				return;
			}
			ApplyResolvedPost(post);
		} catch (OperationCanceledException) {
		} catch {
			if (!cts.IsCancellationRequested && ReferenceEquals(loadCts, cts)) {
				IsLoading = false;
				IsUnavailable = true;
			}
		}
	}

	private void ApplyResolvedPost(E621Post? post) {
		if (post == null) {
			IsLoading = false;
			IsUnavailable = true;
			return;
		}

		ResolvedPost = post;
		string? url = post.Preview?.URL.NotBlankCheck() ?? post.Sample?.URL.NotBlankCheck();
		if (string.IsNullOrWhiteSpace(url)) {
			IsLoading = false;
			IsUnavailable = true;
			return;
		}

		UnbindBitmap();
		bitmapCacheItem = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, url));
		if (bitmapCacheItem.IsNull) {
			IsLoading = false;
			IsUnavailable = true;
			return;
		}

		bitmapCacheItem.Updated += OnBitmapUpdated;
		bitmapCacheItem.Initialize(MediaDownloadPriority.Deferred);
		if (bitmapCacheItem.HasCompleted) {
			ApplyBitmap(bitmapCacheItem);
		}
	}

	private void OnBitmapUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		sender.Updated -= OnBitmapUpdated;
		if (!ReferenceEquals(bitmapCacheItem, sender)) {
			return;
		}

		if (args.HasCompleted) {
			ApplyBitmap(sender);
		} else {
			IsLoading = false;
			IsUnavailable = true;
		}
	}

	private void ApplyBitmap(BitmapCacheItem item) {
		imagePin?.Dispose();
		imagePin = item.Pin();
		PreviewImage = item.Image ?? item.GifImage?.GetPreviewBitmap();
		IsLoading = false;
		IsUnavailable = PreviewImage == null;
	}

	private DTextLinkTarget BuildTarget() =>
		new(DTextLinkKind.Post, $"/posts/{PostId}", TargetId: PostId, RelativePath: $"/posts/{PostId}");

	private void OnPreviewMouseDownHandler(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) {
			mouseDownPoint = null;
			mouseDownButton = null;
			IsPressed = false;
			return;
		}
		mouseDownPoint = e.GetPosition(this);
		mouseDownButton = e.ChangedButton;
		IsPressed = true;
		if (e.ChangedButton == MouseButton.Middle) {
			e.Handled = true;
		}
	}

	private void OnPreviewMouseUpHandler(object sender, MouseButtonEventArgs e) {
		Point? start = mouseDownPoint;
		MouseButton? button = mouseDownButton;
		mouseDownPoint = null;
		mouseDownButton = null;
		IsPressed = false;

		if (start == null || button != e.ChangedButton || PostId <= 0) {
			return;
		}

		Point end = e.GetPosition(this);
		if (Math.Abs(end.X - start.Value.X) > SystemParameters.MinimumHorizontalDragDistance
			|| Math.Abs(end.Y - start.Value.Y) > SystemParameters.MinimumVerticalDragDistance) {
			return;
		}

		DTextLinkTarget target = BuildTarget();
		bool background = e.ChangedButton == MouseButton.Middle || Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
		if (DTextLinkNavigator.Navigate(target, ModuleType, this, MainViewModel, openInBackground: background)) {
			OnLinkNavigated?.Invoke(target);
		}
		e.Handled = true;
	}

	private void OnContextMenuOpeningHandler(object sender, ContextMenuEventArgs e) {
		if (PostId <= 0) {
			e.Handled = true;
			return;
		}

		DTextLinkTarget target = BuildTarget();
		ContextMenu menu = new();
		if (TryFindResource("ContextMenu.Custom") is Style menuStyle) {
			menu.Style = menuStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		MenuItem openItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInNewTab) };
		IconExtension.SetIcon(openItem, IconNameEnum.Open_Regular);
		openItem.Click += (_, _) => {
			if (DTextLinkNavigator.Navigate(target, ModuleType, this, MainViewModel, openInBackground: false)) {
				OnLinkNavigated?.Invoke(target);
			}
		};
		menu.Items.Add(openItem);

		MenuItem openBgItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInBackgroundTab) };
		IconExtension.SetIcon(openBgItem, IconNameEnum.TabAdd_Regular);
		openBgItem.Click += (_, _) => {
			if (DTextLinkNavigator.Navigate(target, ModuleType, this, MainViewModel, openInBackground: true)) {
				OnLinkNavigated?.Invoke(target);
			}
		};
		menu.Items.Add(openBgItem);

		MenuItem browserItem = new() { Header = loc.GetString(LocKeys.E621_DText_OpenExternalBrowser) };
		IconExtension.SetIcon(browserItem, IconNameEnum.Globe_Regular);
		browserItem.Click += (_, _) => target.ResolveWebUrl(ModuleType).OpenInBrowser();
		menu.Items.Add(browserItem);

		MenuItem copyItem = new() { Header = loc.GetString(LocKeys.E621_DText_CopyLink) };
		IconExtension.SetIcon(copyItem, IconNameEnum.Link_Regular);
		copyItem.Click += (_, _) => {
			string url = target.ResolveWebUrl(ModuleType);
			url.CopyToClipboard();
			(MainViewModel ?? DTextLinkNavigator.ResolveMainViewModel(this))?.ShowToast(loc.GetString(LocKeys.E621_DText_CopiedLinkToast));
		};
		menu.Items.Add(copyItem);

		ContextMenu = menu;
	}
}
