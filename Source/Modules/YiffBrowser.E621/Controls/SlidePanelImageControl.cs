using RW.Common.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Controls;

internal class SlidePanelImageControl : Control {
	static SlidePanelImageControl() {
		DefaultStyleKeyProperty.OverrideMetadata(typeof(SlidePanelImageControl), new FrameworkPropertyMetadata(typeof(SlidePanelImageControl)));
	}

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

	private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		((SlidePanelImageControl)d).Reload();
	}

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

		cacheItem = BitmapCacheService.Get(Url);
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
			Dispatcher.Invoke(() => Item_Updated(sender, args));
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
		ImageSource = item.Image;
		IsImageLoading = false;
		HasImageError = item.Image == null;
	}

	private void Unbind() {
		if (cacheItem != null) {
			cacheItem.Updated -= Item_Updated;
			cacheItem = null;
		}
	}
}
