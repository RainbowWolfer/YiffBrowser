using RW.Common.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Controls;

internal class SlidePanelImageControl : Control {
	static SlidePanelImageControl() => DefaultStyleKeyProperty.OverrideMetadata(typeof(SlidePanelImageControl), new FrameworkPropertyMetadata(typeof(SlidePanelImageControl)));

	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(null, OnUrlChanged)
	);

	public string Url {
		get => (string)GetValue(UrlProperty);
		set => SetValue(UrlProperty, value);
	}

	public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
		nameof(Url),
		typeof(string),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(string.Empty, OnUrlChanged)
	);

	private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SlidePanelImageControl)d).Reload();

	public bool IsDownloaded {
		get => (bool)GetValue(IsDownloadedProperty);
		set => SetValue(IsDownloadedProperty, value);
	}

	public static readonly DependencyProperty IsDownloadedProperty = DependencyProperty.Register(
		nameof(IsDownloaded),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public BitmapImage? ImageSource {
		get => (BitmapImage?)GetValue(ImageSourceProperty);
		private set => SetValue(ImageSourcePropertyKey, value);
	}

	private static readonly DependencyPropertyKey ImageSourcePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ImageSource),
		typeof(BitmapImage),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(null)
	);

	public static readonly DependencyProperty ImageSourceProperty = ImageSourcePropertyKey.DependencyProperty;

	public bool IsImageLoading {
		get => (bool)GetValue(IsImageLoadingProperty);
		private set => SetValue(IsImageLoadingPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsImageLoadingPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsImageLoading),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsImageLoadingProperty = IsImageLoadingPropertyKey.DependencyProperty;

	public bool HasImageError {
		get => (bool)GetValue(HasImageErrorProperty);
		private set => SetValue(HasImageErrorPropertyKey, value);
	}

	private static readonly DependencyPropertyKey HasImageErrorPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(HasImageError),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty HasImageErrorProperty = HasImageErrorPropertyKey.DependencyProperty;

	private BitmapCacheItem? cacheItem;

	public SlidePanelImageControl() {
		Loaded += (_, _) => Reload();
		Unloaded += (_, _) => Unbind();
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		Reload();
	}

	private void Reload() {
		Unbind();
		ImageSource = null;
		HasImageError = false;

		if (!IsLoaded || Url.IsBlank()) {
			IsImageLoading = false;
			return;
		}

		MediaCacheKey? cacheKey = Post != null ? E621MediaCacheKeys.For(Post, E621MediaCacheKeys.Preview, Url) : null;
		cacheItem = BitmapCacheService.Get(Url, cacheKey);
		if (cacheItem.IsNull) {
			IsImageLoading = false;
			HasImageError = true;
			return;
		}

		cacheItem.Updated += Item_Updated;
		if (cacheItem.HasCompleted) {
			Apply(cacheItem);
			return;
		}

		IsImageLoading = true;
		cacheItem.Initialize(MediaDownloadPriority.Background);
	}

	private void Item_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		if (!CheckAccess()) {
			Dispatcher.BeginInvoke(() => Item_Updated(sender, args));
			return;
		}

		if (!ReferenceEquals(sender, cacheItem)) {
			return;
		}

		if (args.HasError) {
			IsImageLoading = false;
			HasImageError = true;
			return;
		}

		Apply(sender);
	}

	private void Apply(BitmapCacheItem item) {
		BitmapImage? bitmap = item.Image ?? item.GifImage?.GetPreviewBitmap();
		ImageSource = bitmap;
		IsImageLoading = false;
		HasImageError = bitmap == null;
	}

	private void Unbind() {
		cacheItem?.Updated -= Item_Updated;
		cacheItem = null;
	}
}
