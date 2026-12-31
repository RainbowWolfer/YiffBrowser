using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Icons;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Converters;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal sealed class TabSwitcherGridTile : BindableBase {
	private BitmapCacheItem? subscribedItem;

	public int PostId {
		get => GetProperty(() => PostId);
		private set => SetProperty(() => PostId, value);
	}

	public ImageSource? ImageSource {
		get => GetProperty(() => ImageSource);
		private set => SetProperty(() => ImageSource, value);
	}

	public bool HasImage => ImageSource != null;

	public bool IsBlacklisted {
		get => GetProperty(() => IsBlacklisted);
		private set => SetProperty(() => IsBlacklisted, value);
	}

	public bool IsActiveDetailTile {
		get => GetProperty(() => IsActiveDetailTile);
		private set => SetProperty(() => IsActiveDetailTile, value);
	}

	public int GridRow {
		get => GetProperty(() => GridRow);
		private set => SetProperty(() => GridRow, value);
	}

	public int GridColumn {
		get => GetProperty(() => GridColumn);
		private set => SetProperty(() => GridColumn, value);
	}

	public int GridRowSpan {
		get => Math.Max(1, GetProperty(() => GridRowSpan));
		private set => SetProperty(() => GridRowSpan, Math.Max(1, value));
	}

	public int GridColumnSpan {
		get => Math.Max(1, GetProperty(() => GridColumnSpan));
		private set => SetProperty(() => GridColumnSpan, Math.Max(1, value));
	}

	public bool IsSlotVisible {
		get => GetProperty(() => IsSlotVisible);
		private set {
			if (SetProperty(() => IsSlotVisible, value)) {
				RaisePropertyChanged(() => SlotVisibility);
			}
		}
	}

	public Visibility SlotVisibility => IsSlotVisible ? Visibility.Visible : Visibility.Collapsed;

	public void Bind(
		E621Post? post,
		bool isBlacklisted,
		int gridRow,
		int gridColumn,
		int gridRowSpan,
		int gridColumnSpan,
		bool isSlotVisible,
		bool isActiveDetailTile
	) {
		Unbind();
		PostId = post?.ID ?? 0;
		IsBlacklisted = isBlacklisted;
		GridRow = gridRow;
		GridColumn = gridColumn;
		GridRowSpan = Math.Max(1, gridRowSpan);
		GridColumnSpan = Math.Max(1, gridColumnSpan);
		IsSlotVisible = isSlotVisible;
		IsActiveDetailTile = isActiveDetailTile;

		string? url = isSlotVisible ? post?.Preview?.URL : null;
		if (post == null || !isSlotVisible || url.IsBlank()) {
			ImageSource = null;
			RaisePropertyChanged(() => HasImage);
			return;
		}

		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, url));
		if (item.IsNull) {
			ImageSource = null;
			RaisePropertyChanged(() => HasImage);
			return;
		}

		BitmapSource? immediate = TabSwitcherEntry.ExtractStaticBitmap(item);
		if (immediate != null) {
			ImageSource = immediate;
			RaisePropertyChanged(() => HasImage);
			return;
		}

		ImageSource = null;
		RaisePropertyChanged(() => HasImage);
		subscribedItem = item;
		item.Updated += OnCacheItemUpdated;
		if (!item.HasCompleted && !item.HasError) {
			item.Initialize(MediaDownloadPriority.Visible);
		}
	}

	private void OnCacheItemUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		void Apply() {
			if (!ReferenceEquals(sender, subscribedItem)) {
				return;
			}
			BitmapSource? loaded = TabSwitcherEntry.ExtractStaticBitmap(sender);
			subscribedItem.Updated -= OnCacheItemUpdated;
			subscribedItem = null;
			ImageSource = loaded;
			RaisePropertyChanged(() => HasImage);
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	public void Unbind() {
		if (subscribedItem != null) {
			subscribedItem.Updated -= OnCacheItemUpdated;
			subscribedItem = null;
		}
	}
}

internal sealed class TabSwitcherEntry : BindableBase {
	private static readonly HashSet<string> NonArtistMetaTags = new(StringComparer.OrdinalIgnoreCase) {
		"conditional_dnp",
		"avoid_posting",
		"sound_warning",
		"epilepsy_warning",
		"third-party_edit",
	};

	private static readonly ConcurrentDictionary<E621Rating, (SolidColorBrush Fg, SolidColorBrush Bg, SolidColorBrush Border)> RatingBrushCache = new();

	private readonly bool isLastTab;
	private BitmapCacheItem? subscribedTargetItem;
	private BitmapCacheItem? subscribedFallbackItem;
	private bool isPreviewActive;

	public TabSwitcherEntry(PostTabItem tab, int tabNumber, bool isCurrent, bool isLastTab = false) {
		Tab = tab ?? throw new ArgumentNullException(nameof(tab));
		TabNumber = tabNumber;
		IsCurrent = isCurrent;
		this.isLastTab = isLastTab;
		GridPreviewTiles = [
			new TabSwitcherGridTile(),
			new TabSwitcherGridTile(),
			new TabSwitcherGridTile(),
			new TabSwitcherGridTile(),
		];
		InitializeDetailMetadata();
	}

	public PostTabItem Tab { get; }
	public int TabNumber { get; }
	public bool IsCurrent { get; }
	public string Title => Tab.Title;
	public bool HasGroup => Tab.IsInGroup;
	public string GroupName => Tab.GroupDisplayName;
	public SolidColorBrush GroupAccentBrush => Tab.GroupAccentBrush;
	public SolidColorBrush GroupPillForegroundBrush => Tab.GroupPillForegroundBrush;

	public string ShortcutHint => TabNumber <= 8
		? $"Ctrl+{TabNumber}"
		: isLastTab
			? "Ctrl+9"
			: string.Empty;

	public bool HasShortcutHint => !string.IsNullOrEmpty(ShortcutHint);
	public string PageBadge => Tab.CurrentPage > 1 ? $"P.{Tab.CurrentPage}" : string.Empty;
	public bool HasPageBadge => Tab.CurrentPage > 1;

	public string DetailSummary => Tab.Kind switch {
		PostTabKind.Pool => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummaryPool, TabNumber, Tab.CurrentPage),
		PostTabKind.Set => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummarySet, TabNumber, Tab.CurrentPage),
		PostTabKind.Relations => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummaryRelations, TabNumber),
		PostTabKind.Collection => Tab.CollectionId != null
			? LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummaryCollection, TabNumber, Tab.Posts.Count)
			: LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummaryPinned, TabNumber, Tab.Posts.Count),
		PostTabKind.Downloads => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummaryDownloads, TabNumber, Tab.CurrentPage, Tab.Posts.Count),
		PostTabKind.Subscriptions => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummarySubscriptions, TabNumber, Tab.CurrentPage, Tab.Posts.Count),
		_ => LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_SummarySearch, TabNumber, Tab.CurrentPage, Tab.Posts.Count),
	};

	public IconNameEnum Icon => Tab.IsVideoPlaying
		? IconNameEnum.Speaker1_Regular
		: Tab.IsViewingVideoDetail
			? IconNameEnum.Video_Regular
			: Tab.IsViewingImageDetail
				? IconNameEnum.Image_Regular
				: Tab.Kind switch {
					PostTabKind.Pool => IconNameEnum.BookOpen_Regular,
					PostTabKind.Set => IconNameEnum.Tag_Regular,
					PostTabKind.Relations => IconNameEnum.BranchForkHint_Regular,
					PostTabKind.Collection => IconNameEnum.Bookmark_Regular,
					PostTabKind.Downloads => IconNameEnum.FolderOpen_Regular,
					PostTabKind.Subscriptions => IconNameEnum.Rss_Regular,
					_ => IconNameEnum.Search_Regular,
				};

	public E621Post? DetailPost => Tab.DetailPost;
	public bool IsViewingDetail => DetailPost != null;
	public bool IsGridMode => DetailPost == null;

	public IReadOnlyList<TabSwitcherGridTile> GridPreviewTiles { get; }

	public bool HasAnyGridPreview {
		get => GetProperty(() => HasAnyGridPreview);
		private set => SetProperty(() => HasAnyGridPreview, value);
	}

	public ImageSource? DetailImageSource {
		get => GetProperty(() => DetailImageSource);
		private set {
			if (SetProperty(() => DetailImageSource, value)) {
				RaisePropertyChanged(() => ShowDetailLoadingSpinner);
			}
		}
	}

	public bool IsDetailImageLoading {
		get => GetProperty(() => IsDetailImageLoading);
		private set {
			if (SetProperty(() => IsDetailImageLoading, value)) {
				RaisePropertyChanged(() => ShowDetailLoadingSpinner);
			}
		}
	}

	public bool ShowDetailLoadingSpinner => IsViewingDetail && isPreviewActive && IsDetailImageLoading && DetailImageSource == null;

	public bool IsDetailBlacklisted {
		get => GetProperty(() => IsDetailBlacklisted);
		private set => SetProperty(() => IsDetailBlacklisted, value);
	}

	public string DetailBlacklistBadgeText {
		get => GetProperty(() => DetailBlacklistBadgeText) ?? string.Empty;
		private set => SetProperty(() => DetailBlacklistBadgeText, value);
	}

	public bool IsDetailVideo => DetailPost?.GetFileType().IsVideo() == true;

	public IconNameEnum DetailVideoBadgeIcon => Tab.IsVideoPlaying
		? IconNameEnum.Speaker1_Regular
		: IconNameEnum.Video_Regular;

	public string DetailVideoBadgeText {
		get => GetProperty(() => DetailVideoBadgeText) ?? string.Empty;
		private set => SetProperty(() => DetailVideoBadgeText, value);
	}

	public string DetailPostIdText {
		get => GetProperty(() => DetailPostIdText) ?? string.Empty;
		private set => SetProperty(() => DetailPostIdText, value);
	}

	public IconNameEnum DetailRatingIcon {
		get => GetProperty(() => DetailRatingIcon);
		private set => SetProperty(() => DetailRatingIcon, value);
	}

	public string DetailRatingShortText {
		get => GetProperty(() => DetailRatingShortText) ?? string.Empty;
		private set => SetProperty(() => DetailRatingShortText, value);
	}

	public string DetailRatingToolTip {
		get => GetProperty(() => DetailRatingToolTip) ?? string.Empty;
		private set => SetProperty(() => DetailRatingToolTip, value);
	}

	public SolidColorBrush DetailRatingForeground {
		get => GetProperty(() => DetailRatingForeground) ?? TabGroupColorPalette.Transparent;
		private set => SetProperty(() => DetailRatingForeground, value);
	}

	public SolidColorBrush DetailRatingBackground {
		get => GetProperty(() => DetailRatingBackground) ?? TabGroupColorPalette.Transparent;
		private set => SetProperty(() => DetailRatingBackground, value);
	}

	public SolidColorBrush DetailRatingBorderBrush {
		get => GetProperty(() => DetailRatingBorderBrush) ?? TabGroupColorPalette.Transparent;
		private set => SetProperty(() => DetailRatingBorderBrush, value);
	}

	public string DetailFormatResolutionText {
		get => GetProperty(() => DetailFormatResolutionText) ?? string.Empty;
		private set => SetProperty(() => DetailFormatResolutionText, value);
	}

	public bool HasDetailFormatInfo => DetailFormatResolutionText.Length > 0;

	public string DetailArtistText {
		get => GetProperty(() => DetailArtistText) ?? string.Empty;
		private set => SetProperty(() => DetailArtistText, value);
	}

	public bool HasDetailArtist => DetailArtistText.Length > 0;

	private void InitializeDetailMetadata() {
		if (DetailPost is not { } post) {
			return;
		}

		DetailPostIdText = $"#{post.ID}";
		DetailRatingIcon = post.Rating.GetRatingIcon();
		DetailRatingShortText = post.Rating.ToString()[..1];
		DetailRatingToolTip = LocalizationService.Instance.GetEnumDisplay(post.Rating);

		(SolidColorBrush fg, SolidColorBrush bg, SolidColorBrush border) = GetRatingBrushes(post.Rating);
		DetailRatingForeground = fg;
		DetailRatingBackground = bg;
		DetailRatingBorderBrush = border;

		DetailFormatResolutionText = FormatDetailMediaSummary(post);
		RaisePropertyChanged(() => HasDetailFormatInfo);

		DetailArtistText = FormatPrimaryArtists(post);
		RaisePropertyChanged(() => HasDetailArtist);

		DetailVideoBadgeText = FormatVideoOverlayBadge(post);
		EvaluateDetailBlacklist(post);
	}

	private void EvaluateDetailBlacklist(E621Post post) {
		if (Tab.ViewParameter is not { } viewParam) {
			IsDetailBlacklisted = false;
			DetailBlacklistBadgeText = string.Empty;
			return;
		}
		ModuleType moduleType = viewParam.ModuleType;
		TagListsService? tagLists = TagListsService.TryGet(moduleType);
		if (tagLists == null) {
			IsDetailBlacklisted = false;
			DetailBlacklistBadgeText = string.Empty;
			return;
		}

		PostTagAppearance eval = tagLists.Evaluate(post);
		bool blocked = eval.IsBlacklisted && !tagLists.IsRevealed(post.ID);
		IsDetailBlacklisted = blocked;
		if (!blocked) {
			DetailBlacklistBadgeText = string.Empty;
			return;
		}

		DetailBlacklistBadgeText = eval.MatchedBlockLines.Count > 0 && eval.MatchedBlockLines[0].IsNotBlank()
			? LocalizationService.Instance.Format(LocKeys.E621_TabSwitcher_BlacklistedWithRuleFormat, eval.MatchedBlockLines[0])
			: LocalizationService.Instance.GetString(LocKeys.E621_TabSwitcher_BlacklistedBadge);
	}

	internal void ActivatePreview() {
		DeactivatePreview();
		isPreviewActive = true;

		LoadGridPreviews();
		if (DetailPost is { } detailPost) {
			EvaluateDetailBlacklist(detailPost);
			LoadDetailPreview(detailPost);
		}

		RaisePropertyChanged(() => ShowDetailLoadingSpinner);
	}

	internal void DeactivatePreview() {
		isPreviewActive = false;
		UnsubscribeDetailCacheItems();
		foreach (TabSwitcherGridTile tile in GridPreviewTiles) {
			tile.Unbind();
		}
		IsDetailImageLoading = false;
	}

	private void LoadDetailPreview(E621Post post) {
		UnsubscribeDetailCacheItems();

		// 1. For unblocked video posts, prefer the live / paused video frame snapshot first.
		if (!IsDetailBlacklisted && post.GetFileType().IsVideo()) {
			BitmapSource? snapshot = VideoDisplayer.TryGetTabVideoSnapshot(Tab.View, post.ID);
			if (snapshot != null) {
				DetailImageSource = snapshot;
				IsDetailImageLoading = false;
				return;
			}
		}

		// 2. When blacklisted, avoid triggering high-res downloads if a thumbnail is available.
		if (IsDetailBlacklisted) {
			BitmapCacheItem? blockedSample = GetCacheItem(post, E621MediaCacheKeys.Sample, post.Sample?.URL);
			BitmapCacheItem? blockedPreview = GetCacheItem(post, E621MediaCacheKeys.Preview, post.Preview?.URL);
			BitmapSource? readyBlocked = ExtractStaticBitmap(blockedSample) ?? ExtractStaticBitmap(blockedPreview);
			if (readyBlocked != null) {
				DetailImageSource = readyBlocked;
				IsDetailImageLoading = false;
				return;
			}

			BitmapCacheItem? toLoadBlocked = blockedPreview ?? blockedSample;
			if (toLoadBlocked != null) {
				SubscribeDetailTarget(toLoadBlocked, fallbackItem: null);
			} else {
				DetailImageSource = null;
				IsDetailImageLoading = false;
			}
			return;
		}

		// 3. Normal detail preview: prefer Sample (or already-decoded File), using cached Preview as zero-flash placeholder while Sample loads.
		(BitmapCacheItem? targetItem, BitmapCacheItem? immediateSource, BitmapCacheItem? fallbackPreview) = ResolveDetailCachePlan(post);
		if (immediateSource != null && ReferenceEquals(immediateSource, targetItem)) {
			DetailImageSource = ExtractStaticBitmap(immediateSource);
			IsDetailImageLoading = false;
			return;
		}

		if (immediateSource != null) {
			DetailImageSource = ExtractStaticBitmap(immediateSource);
		} else {
			DetailImageSource = null;
		}

		if (targetItem != null) {
			SubscribeDetailTarget(targetItem, immediateSource == null ? fallbackPreview : null);
		} else {
			IsDetailImageLoading = false;
		}
	}

	internal static (BitmapCacheItem? Target, BitmapCacheItem? Immediate, BitmapCacheItem? FallbackPreview) ResolveDetailCachePlan(E621Post post) {
		bool isVideo = post.GetFileType().IsVideo();
		BitmapCacheItem? sampleItem = GetCacheItem(post, E621MediaCacheKeys.Sample, post.Sample?.URL);
		BitmapCacheItem? fileItem = isVideo ? null : GetCacheItem(post, E621MediaCacheKeys.File, post.File?.URL);
		BitmapCacheItem? previewItem = GetCacheItem(post, E621MediaCacheKeys.Preview, post.Preview?.URL);

		if (ExtractStaticBitmap(sampleItem) != null) {
			return (sampleItem, sampleItem, null);
		}
		if (ExtractStaticBitmap(fileItem) != null) {
			return (fileItem, fileItem, null);
		}

		BitmapCacheItem? target = sampleItem ?? fileItem ?? previewItem;
		BitmapCacheItem? immediate = ExtractStaticBitmap(previewItem) != null ? previewItem : null;
		BitmapCacheItem? fallback = immediate == null && previewItem != null && !ReferenceEquals(previewItem, target)
			? previewItem
			: null;
		return (target, immediate, fallback);
	}

	private void SubscribeDetailTarget(BitmapCacheItem targetItem, BitmapCacheItem? fallbackItem) {
		subscribedTargetItem = targetItem;
		IsDetailImageLoading = true;
		targetItem.Updated += OnTargetCacheUpdated;
		if (!targetItem.HasCompleted && !targetItem.HasError) {
			targetItem.Initialize(MediaDownloadPriority.Visible);
		} else if (ExtractStaticBitmap(targetItem) is { } ready) {
			UnsubscribeDetailCacheItems();
			DetailImageSource = ready;
			IsDetailImageLoading = false;
			return;
		}

		if (fallbackItem != null && !ReferenceEquals(fallbackItem, targetItem)) {
			subscribedFallbackItem = fallbackItem;
			fallbackItem.Updated += OnFallbackCacheUpdated;
			if (!fallbackItem.HasCompleted && !fallbackItem.HasError) {
				fallbackItem.Initialize(MediaDownloadPriority.Visible);
			}
		}
	}

	private void OnTargetCacheUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		void Apply() {
			if (!ReferenceEquals(sender, subscribedTargetItem)) {
				return;
			}
			BitmapSource? loaded = ExtractStaticBitmap(sender);
			UnsubscribeDetailCacheItems();
			if (loaded != null) {
				DetailImageSource = loaded;
			}
			IsDetailImageLoading = false;
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void OnFallbackCacheUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		void Apply() {
			if (!ReferenceEquals(sender, subscribedFallbackItem)) {
				return;
			}
			subscribedFallbackItem.Updated -= OnFallbackCacheUpdated;
			subscribedFallbackItem = null;
			if (DetailImageSource == null && ExtractStaticBitmap(sender) is { } previewBmp) {
				DetailImageSource = previewBmp;
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void UnsubscribeDetailCacheItems() {
		if (subscribedTargetItem != null) {
			subscribedTargetItem.Updated -= OnTargetCacheUpdated;
			subscribedTargetItem = null;
		}
		if (subscribedFallbackItem != null) {
			subscribedFallbackItem.Updated -= OnFallbackCacheUpdated;
			subscribedFallbackItem = null;
		}
	}

	private void LoadGridPreviews() {
		ModuleType moduleType = Tab.ViewParameter?.ModuleType ?? ModuleType.E621;
		TagListsService? tagLists = Tab.ViewParameter != null ? TagListsService.TryGet(moduleType) : null;
		HiddenPostsService? hiddenPosts = Tab.ViewParameter != null ? HiddenPostsService.TryGet(moduleType) : null;
		bool bypassHidden = HiddenPostsService.ShouldBypassHiddenFilter(Tab.Kind, Tab.Tags ?? []);
		BlacklistDisplayMode blacklistMode = IoC.Container != null
			? AppSettingsService.Instance.Model.BlacklistDisplayMode
			: BlacklistDisplayMode.Overlay;

		IReadOnlyList<E621Post> candidates = ResolveGridCandidatePosts();
		List<(E621Post Post, bool IsBlacklisted)> selected = new(4);

		foreach (E621Post post in candidates) {
			if (selected.Count >= 4) {
				break;
			}
			if (post.Preview?.URL.IsBlank() != false) {
				continue;
			}
			if (!bypassHidden && hiddenPosts?.IsHidden(post.ID) == true) {
				continue;
			}
			bool blacklisted = tagLists != null && tagLists.Evaluate(post).IsBlacklisted && !tagLists.IsRevealed(post.ID);
			if (blacklisted && blacklistMode == BlacklistDisplayMode.Hide) {
				continue;
			}
			selected.Add((post, blacklisted));
		}

		int? activeDetailPostId = DetailPost?.ID;
		int count = selected.Count;
		for (int i = 0; i < GridPreviewTiles.Count; i++) {
			(int row, int col, int rowSpan, int colSpan, bool visible) = ComputeMosaicSlot(i, count);
			if (i < count && visible) {
				bool isActiveTile = count >= 2 && activeDetailPostId is int detailId && selected[i].Post.ID == detailId;
				GridPreviewTiles[i].Bind(
					selected[i].Post,
					selected[i].IsBlacklisted,
					row,
					col,
					rowSpan,
					colSpan,
					isSlotVisible: true,
					isActiveDetailTile: isActiveTile);
			} else {
				GridPreviewTiles[i].Bind(
					post: null,
					isBlacklisted: false,
					row,
					col,
					rowSpan,
					colSpan,
					isSlotVisible: false,
					isActiveDetailTile: false);
			}
		}

		HasAnyGridPreview = count > 0;
	}

	internal static (int Row, int Column, int RowSpan, int ColumnSpan, bool Visible) ComputeMosaicSlot(int tileIndex, int totalVisibleCount) {
		if (tileIndex < 0 || tileIndex >= 4 || totalVisibleCount <= 0) {
			return (Math.Clamp(tileIndex / 2, 0, 1), Math.Clamp(tileIndex % 2, 0, 1), 1, 1, false);
		}

		return totalVisibleCount switch {
			1 => tileIndex == 0
				? (0, 0, 2, 2, true)
				: (0, 0, 1, 1, false),
			2 => tileIndex switch {
				0 => (0, 0, 2, 1, true),
				1 => (0, 1, 2, 1, true),
				_ => (0, 0, 1, 1, false),
			},
			3 => tileIndex switch {
				0 => (0, 0, 2, 1, true),
				1 => (0, 1, 1, 1, true),
				2 => (1, 1, 1, 1, true),
				_ => (0, 0, 1, 1, false),
			},
			_ => (tileIndex / 2, tileIndex % 2, 1, 1, true),
		};
	}

	private IReadOnlyList<E621Post> ResolveGridCandidatePosts() {
		if (Tab.Posts is { Count: > 0 } posts) {
			return posts;
		}
		if (Tab.View is RelationsGraphView { ViewModel.Nodes: { Count: > 0 } nodes }) {
			List<E621Post> nodePosts = new(Math.Min(8, nodes.Count));
			foreach (RelationGraphNodeViewModel node in nodes) {
				if (node.Post != null) {
					nodePosts.Add(node.Post);
				}
			}
			return nodePosts;
		}
		return [];
	}

	private static BitmapCacheItem? GetCacheItem(E621Post post, string variant, string? url) {
		if (url.IsBlank()) {
			return null;
		}
		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, variant, url));
		return item.IsNull ? null : item;
	}

	internal static BitmapSource? ExtractStaticBitmap(BitmapCacheItem? item) =>
		item == null ? null : (BitmapSource?)item.Image ?? item.GifImage?.GetPreviewBitmap();

	internal static string FormatDetailMediaSummary(E621Post? post) {
		if (post == null) {
			return string.Empty;
		}

		List<string> parts = new(3);
		string ext = PostHeaderInfoFormatter.FormatExtensionBadge(post);
		if (ext.Length > 0) {
			parts.Add(ext);
		}

		int width = post.File?.Width > 0 ? post.File.Width : (post.Sample?.Width ?? 0);
		int height = post.File?.Height > 0 ? post.File.Height : (post.Sample?.Height ?? 0);
		if (width > 0 && height > 0) {
			parts.Add($"{width}×{height}");
		}

		if (post.Duration.IsNotBlank()) {
			string formattedDuration = TimeDurationConverter.Convert(post.Duration);
			if (formattedDuration.IsNotBlank()) {
				parts.Add(formattedDuration);
			}
		}

		return string.Join(" · ", parts);
	}

	internal static string FormatVideoOverlayBadge(E621Post? post) {
		if (post == null || !post.GetFileType().IsVideo()) {
			return string.Empty;
		}

		string ext = PostHeaderInfoFormatter.FormatExtensionBadge(post);
		if (ext.Length == 0) {
			ext = "VIDEO";
		}

		if (post.Duration.IsNotBlank()) {
			string formattedDuration = TimeDurationConverter.Convert(post.Duration);
			if (formattedDuration.IsNotBlank()) {
				return $"{ext} · {formattedDuration}";
			}
		}

		return ext;
	}

	internal static string FormatPrimaryArtists(E621Post? post) {
		List<string>? raw = post?.Tags?.Artist is { Count: > 0 } artists
			? artists
			: post?.Tags?.Director;
		if (raw == null || raw.Count == 0) {
			return string.Empty;
		}

		List<string> primary = [];
		List<string> fallback = [];
		foreach (string candidate in raw) {
			if (string.IsNullOrWhiteSpace(candidate)) {
				continue;
			}
			string trimmed = candidate.Trim();
			if (NonArtistMetaTags.Contains(trimmed)) {
				fallback.Add(trimmed);
			} else {
				primary.Add(trimmed);
			}
		}

		List<string> source = primary.Count > 0 ? primary : fallback;
		if (source.Count == 0) {
			return string.Empty;
		}
		if (source.Count == 1) {
			return source[0];
		}
		if (source.Count == 2) {
			return $"{source[0]}, {source[1]}";
		}
		return $"{source[0]}, {source[1]} +{source.Count - 2}";
	}

	private static (SolidColorBrush Fg, SolidColorBrush Bg, SolidColorBrush Border) GetRatingBrushes(E621Rating rating) =>
		RatingBrushCache.GetOrAdd(rating, static r => {
			Color color = r.GetRatingColor();
			SolidColorBrush fg = new(color);
			SolidColorBrush bg = new(Color.FromArgb(0x22, color.R, color.G, color.B));
			SolidColorBrush border = new(Color.FromArgb(0x66, color.R, color.G, color.B));
			fg.Freeze();
			bg.Freeze();
			border.Freeze();
			return (fg, bg, border);
		});
}
