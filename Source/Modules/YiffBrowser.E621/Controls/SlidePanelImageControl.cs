using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

internal class SlidePanelImageControl : Control {
	public const int MaxVisibleHighlightBadges = 2;

	static SlidePanelImageControl() => DefaultStyleKeyProperty.OverrideMetadata(typeof(SlidePanelImageControl), new FrameworkPropertyMetadata(typeof(SlidePanelImageControl)));

	public ObservableCollection<HighlightBadge> HighlightBadges { get; } = [];

	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(null, OnPostChanged)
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

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(ModuleType.E621, OnTagContextChanged)
	);

	public int TagListsVersion {
		get => (int)GetValue(TagListsVersionProperty);
		set => SetValue(TagListsVersionProperty, value);
	}

	public static readonly DependencyProperty TagListsVersionProperty = DependencyProperty.Register(
		nameof(TagListsVersion),
		typeof(int),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(0, OnTagContextChanged)
	);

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

	public bool IsPostSelected {
		get => (bool)GetValue(IsPostSelectedProperty);
		set => SetValue(IsPostSelectedProperty, value);
	}

	public static readonly DependencyProperty IsPostSelectedProperty = DependencyProperty.Register(
		nameof(IsPostSelected),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public bool HasMediaBadge {
		get => (bool)GetValue(HasMediaBadgeProperty);
		private set => SetValue(HasMediaBadgePropertyKey, value);
	}

	private static readonly DependencyPropertyKey HasMediaBadgePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(HasMediaBadge),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty HasMediaBadgeProperty = HasMediaBadgePropertyKey.DependencyProperty;

	public bool IsVideoMedia {
		get => (bool)GetValue(IsVideoMediaProperty);
		private set => SetValue(IsVideoMediaPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsVideoMediaPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsVideoMedia),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsVideoMediaProperty = IsVideoMediaPropertyKey.DependencyProperty;

	public string MediaBadgeText {
		get => (string)GetValue(MediaBadgeTextProperty);
		private set => SetValue(MediaBadgeTextPropertyKey, value);
	}

	private static readonly DependencyPropertyKey MediaBadgeTextPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(MediaBadgeText),
		typeof(string),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(string.Empty)
	);

	public static readonly DependencyProperty MediaBadgeTextProperty = MediaBadgeTextPropertyKey.DependencyProperty;

	public bool HasSoundWarningBadge {
		get => (bool)GetValue(HasSoundWarningBadgeProperty);
		private set => SetValue(HasSoundWarningBadgePropertyKey, value);
	}

	private static readonly DependencyPropertyKey HasSoundWarningBadgePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(HasSoundWarningBadge),
		typeof(bool),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty HasSoundWarningBadgeProperty = HasSoundWarningBadgePropertyKey.DependencyProperty;

	public int ExtraHighlightCount {
		get => (int)GetValue(ExtraHighlightCountProperty);
		private set => SetValue(ExtraHighlightCountPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ExtraHighlightCountPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ExtraHighlightCount),
		typeof(int),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(0)
	);

	public static readonly DependencyProperty ExtraHighlightCountProperty = ExtraHighlightCountPropertyKey.DependencyProperty;

	public string ExtraHighlightToolTip {
		get => (string)GetValue(ExtraHighlightToolTipProperty);
		private set => SetValue(ExtraHighlightToolTipPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ExtraHighlightToolTipPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ExtraHighlightToolTip),
		typeof(string),
		typeof(SlidePanelImageControl),
		new PropertyMetadata(string.Empty)
	);

	public static readonly DependencyProperty ExtraHighlightToolTipProperty = ExtraHighlightToolTipPropertyKey.DependencyProperty;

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

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		SlidePanelImageControl control = (SlidePanelImageControl)d;
		control.RefreshPostMetadata();
		control.RefreshHighlights();
		control.Reload();
	}

	private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SlidePanelImageControl)d).Reload();

	private static void OnTagContextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SlidePanelImageControl)d).RefreshHighlights();

	private BitmapCacheItem? cacheItem;
	private TextBlock? toolTipHeaderBlock;
	private TextBlock? toolTipMetaBlock;
	private TextBlock? toolTipStatusBlock;

	public SlidePanelImageControl() {
		ToolTip = BuildToolTipVisual();
		Loaded += (_, _) => {
			RefreshPostMetadata();
			RefreshHighlights();
			Reload();
		};
		Unloaded += (_, _) => Unbind();
	}

	private StackPanel BuildToolTipVisual() {
		toolTipHeaderBlock = new TextBlock {
			FontSize = 12,
			FontWeight = FontWeights.SemiBold,
		};
		toolTipMetaBlock = new TextBlock {
			FontSize = 12,
			Opacity = 0.82,
		};
		toolTipStatusBlock = new TextBlock {
			Margin = new Thickness(0, 2, 0, 0),
			FontSize = 12,
			Opacity = 0.92,
			Visibility = Visibility.Collapsed,
		};
		StackPanel panel = new();
		panel.Children.Add(toolTipHeaderBlock);
		panel.Children.Add(toolTipMetaBlock);
		panel.Children.Add(toolTipStatusBlock);
		return panel;
	}

	protected override void OnToolTipOpening(ToolTipEventArgs e) {
		UpdateToolTipContent();
		base.OnToolTipOpening(e);
	}

	internal void UpdateToolTipContent() {
		if (Post is not { } post) {
			return;
		}
		if (toolTipHeaderBlock != null) {
			toolTipHeaderBlock.Text = $"#{post.ID}";
		}
		if (toolTipMetaBlock != null) {
			string hint = E621TypeHintConverter.FormatPostHint(post, mode: 2);
			toolTipMetaBlock.Text = hint;
			toolTipMetaBlock.Visibility = string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;
		}
		if (toolTipStatusBlock != null) {
			LocalizationService loc = LocalizationService.Instance;
			List<string> parts = [];
			if (IsPostSelected) {
				parts.Add($"✓ {loc.GetString(LocKeys.E621_PostCard_SelectedToolTip)}");
			}
			if (IsDownloaded) {
				parts.Add($"↓ {loc.GetString(LocKeys.E621_PostCard_DownloadedToolTip)}");
			}
			if (post.IsFavorited) {
				parts.Add($"♥ {loc.GetString(LocKeys.E621_PostCard_FavoritedToolTip)}");
			}
			foreach (HighlightBadge badge in HighlightBadges) {
				if (!string.IsNullOrWhiteSpace(badge.Name)) {
					parts.Add($"★ {badge.Name}");
				}
			}
			if (ExtraHighlightCount > 0) {
				parts.Add($"+{ExtraHighlightCount}");
			}
			toolTipStatusBlock.Text = string.Join(" · ", parts);
			toolTipStatusBlock.Visibility = parts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		RefreshPostMetadata();
		RefreshHighlights();
		Reload();
	}

	private void RefreshPostMetadata() {
		if (Post is not { } post) {
			HasMediaBadge = false;
			IsVideoMedia = false;
			MediaBadgeText = string.Empty;
			HasSoundWarningBadge = false;
			return;
		}

		E621FileType fileType = post.GetFileType();
		SoundWarningType soundType = post.GetSoundWarningType();
		bool isVideo = fileType.IsVideo();
		bool showMedia = isVideo || fileType.IsGif() || fileType == E621FileType.SWF;

		IsVideoMedia = isVideo;
		HasMediaBadge = showMedia;
		if (showMedia) {
			if (isVideo && NumberHelper.ConvertDouble(post.Duration, out double duration) && duration > 0) {
				MediaBadgeText = $"{Math.Max(1, (int)Math.Round(duration))}s";
			} else {
				MediaBadgeText = fileType.ToString();
			}
		} else {
			MediaBadgeText = string.Empty;
		}

		HasSoundWarningBadge = soundType is SoundWarningType.Sound or SoundWarningType.SoundWarning;
	}

	internal void RefreshHighlights() {
		HighlightBadges.Clear();
		if (Post is not { } post || TagListsService.TryGet(ModuleType) is not { } tagListsService) {
			ExtraHighlightCount = 0;
			ExtraHighlightToolTip = string.Empty;
			return;
		}

		PostTagAppearance appearance = tagListsService.Evaluate(post);
		IReadOnlyList<HighlightBadge> all = appearance.Highlights;
		int shown = Math.Min(MaxVisibleHighlightBadges, all.Count);
		for (int i = 0; i < shown; i++) {
			HighlightBadges.Add(all[i]);
		}

		int extra = Math.Max(0, all.Count - shown);
		ExtraHighlightCount = extra;
		if (extra > 0) {
			List<string> names = new(extra);
			for (int i = shown; i < all.Count; i++) {
				names.Add(all[i].Name);
			}
			ExtraHighlightToolTip = string.Join("\n", names);
		} else {
			ExtraHighlightToolTip = string.Empty;
		}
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
			_ = Dispatcher.BeginInvoke(() => Item_Updated(sender, args));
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
