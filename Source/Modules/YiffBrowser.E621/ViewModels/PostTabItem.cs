using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal class PostTabItem : BindableBase, IDisposable {

	public E621API Api { get; }

	public E621MainViewModel ParentViewModel { get; }
	public ViewParameter ViewParameter { get; }

	public PostTabKind Kind { get; }

	public string[] Tags { get; }

	public int? PoolId { get; }

	public int? SetId { get; }

	public int? RelationsRootPostId { get; }

	/// <summary>Persistent local collection id when backed by <see cref="LocalCollectionService"/>; null for ad-hoc pinned post tabs.</summary>
	public string? CollectionId { get; }

	/// <summary>Optional display title override for ad-hoc pinned post or single-post tabs.</summary>
	public string? CustomTitle { get; set; }

	private readonly bool hasExplicitCustomTitle;

	/// <summary>Ordered post IDs for ad-hoc pinned post tabs (or cached IDs).</summary>
	public List<int> PinnedPostIds { get; } = [];

	/// <summary>Optional preloaded in-memory posts so opening a post/selection in a new tab requires zero network round-trips.</summary>
	public IReadOnlyList<E621Post>? InitialPosts { get; internal set; }

	public int InitialPage { get; }

	/// <summary>Optional initial e621ng ID cursor (e.g. <c>b1948201</c>) when <see cref="InitialPage"/> exceeds 750.</summary>
	public string? InitialPageCursor { get; }

	/// <summary>When set, <see cref="PostsViewModel"/> automatically enters detail view for this post on first load.</summary>
	public int? AutoOpenPostId { get; init; }

	/// <summary>Saved per-tab session state (scroll position + open post detail) awaiting first-load restoration.</summary>
	public TabSessionState? RestoredSession { get; set; }

	public FrameworkElement View { get; }

	private readonly IPostTabContent content;

	public ObservableCollection<E621Post> Posts { get; } = [];

	/// <summary>Up to four preview URLs for the tabs-manage 2×2 card mosaic.</summary>
	public ObservableCollection<string?> CoverPreviewUrls { get; } = [];

	/// <summary>Up to four cached <see cref="BitmapSource"/> thumbnails loaded via <see cref="BitmapCacheService"/>.</summary>
	public ObservableCollection<BitmapSource?> CoverPreviewImages { get; } = [];

	private readonly BitmapCacheItem?[] coverCacheItems = new BitmapCacheItem?[4];

	public string? CoverImageUrl {
		get => GetProperty(() => CoverImageUrl);
		private set => SetProperty(() => CoverImageUrl, value);
	}

	public BitmapSource? CoverImage {
		get => GetProperty(() => CoverImage);
		private set => SetProperty(() => CoverImage, value);
	}

	public IconNameEnum EmptyPlaceholderIcon => Kind switch {
		PostTabKind.Subscriptions => IconNameEnum.Rss_Regular,
		PostTabKind.Downloads => IconNameEnum.Folder_Regular,
		PostTabKind.Collection => IconNameEnum.Bookmark_Regular,
		PostTabKind.Relations => IconNameEnum.Organization_Regular,
		PostTabKind.Pool => IconNameEnum.Grid_Regular,
		PostTabKind.Set => IconNameEnum.Grid_Regular,
		_ => IconNameEnum.Search_Regular,
	};

	public bool HasAnyCoverPreview {
		get => GetProperty(() => HasAnyCoverPreview);
		private set => SetProperty(() => HasAnyCoverPreview, value);
	}

	public bool HasMultipleCoverPreviews {
		get => GetProperty(() => HasMultipleCoverPreviews);
		private set => SetProperty(() => HasMultipleCoverPreviews, value);
	}

	public string Title {
		get => GetProperty(() => Title);
		set => SetProperty(() => Title, value);
	}

	public E621Pool? Pool {
		get => GetProperty(() => Pool);
		set {
			SetProperty(() => Pool, value);
			if (Kind == PostTabKind.Pool && PoolId is int id) {
				Title = PostTabTitleHelper.ForPool(id, value?.Name);
			}
		}
	}

	public E621PostSet? PostSet {
		get => GetProperty(() => PostSet);
		set {
			SetProperty(() => PostSet, value);
			if (Kind == PostTabKind.Set && SetId is int id) {
				Title = PostTabTitleHelper.ForSet(id, value?.DisplayName);
			}
		}
	}

	public LoadingStatus LoadingStatus { get; } = new();

	/// <summary>Selection flag used only on the tabs-manage grid.</summary>
	public bool IsManageSelected {
		get => GetProperty(() => IsManageSelected);
		set => SetProperty(() => IsManageSelected, value);
	}

	private TabGroupItem? group;
	public TabGroupItem? Group {
		get => group;
		internal set {
			if (ReferenceEquals(group, value)) {
				return;
			}

			if (group != null) {
				group.PropertyChanged -= OnGroupPropertyChanged;
			}

			group = value;

			if (group != null) {
				group.PropertyChanged += OnGroupPropertyChanged;
			}

			RaiseGroupPropertiesChanged();
		}
	}

	public bool IsInGroup => Group != null;

	public bool IsFirstInGroup {
		get => GetProperty(() => IsFirstInGroup);
		private set {
			if (SetProperty(() => IsFirstInGroup, value)) {
				RaisePropertyChanged(() => IsContainerCollapsed);
			}
		}
	}

	public bool IsLastInGroup {
		get => GetProperty(() => IsLastInGroup);
		private set => SetProperty(() => IsLastInGroup, value);
	}

	public bool IsTabHeaderHidden => Group is { IsCollapsed: true };

	public bool IsContainerCollapsed => Group is { IsCollapsed: true } && !IsFirstInGroup;

	public SolidColorBrush GroupAccentBrush => Group?.AccentBrush ?? TabGroupColorPalette.Transparent;

	public SolidColorBrush GroupTintBrush => Group?.TintBrush ?? TabGroupColorPalette.Transparent;

	public SolidColorBrush GroupPillForegroundBrush => Group?.PillForegroundBrush ?? TabGroupColorPalette.Presets[0].ForegroundBrush;

	public string GroupPillLabel => Group?.PillLabel ?? string.Empty;

	public string GroupDisplayName => Group?.DisplayName ?? string.Empty;

	internal void RefreshGroupVisualState(bool isFirst, bool isLast) {
		IsFirstInGroup = isFirst;
		IsLastInGroup = isLast;
		RaiseGroupPropertiesChanged();
	}

	internal void RefreshLocalization() {
		Title = Kind switch {
			PostTabKind.Pool when PoolId is int pid => PostTabTitleHelper.ForPool(pid, Pool?.Name),
			PostTabKind.Set when SetId is int sid => PostTabTitleHelper.ForSet(sid, PostSet?.DisplayName),
			PostTabKind.Relations when RelationsRootPostId is int rid => PostTabTitleHelper.ForRelations(rid),
			PostTabKind.Collection when !hasExplicitCustomTitle && string.IsNullOrWhiteSpace(CollectionId) =>
				PostTabTitleHelper.ForCollection(null, PinnedPostIds),
			PostTabKind.Downloads => LocalizationService.Instance.GetString(LocKeys.E621_DownloadsLibrary_TabTitle),
			PostTabKind.Subscriptions => LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_TabTitle),
			PostTabKind.Search when Tags.Length == 0 || (Tags.Length == 1 && string.IsNullOrWhiteSpace(Tags[0])) =>
				PostTabTitleHelper.FromTags(Tags),
			_ => Title,
		};
		RaiseGroupPropertiesChanged();
	}

	private void OnGroupPropertyChanged(object? sender, PropertyChangedEventArgs e) => RaiseGroupPropertiesChanged();

	private void RaiseGroupPropertiesChanged() {
		RaisePropertyChanged(() => Group);
		RaisePropertyChanged(() => IsInGroup);
		RaisePropertyChanged(() => IsTabHeaderHidden);
		RaisePropertyChanged(() => IsContainerCollapsed);
		RaisePropertyChanged(() => GroupAccentBrush);
		RaisePropertyChanged(() => GroupTintBrush);
		RaisePropertyChanged(() => GroupPillForegroundBrush);
		RaisePropertyChanged(() => GroupPillLabel);
		RaisePropertyChanged(() => GroupDisplayName);
	}

	public int CurrentPage {
		get => GetProperty(() => CurrentPage);
		set {
			if (SetProperty(() => CurrentPage, Math.Max(1, value))) {
				RaisePropertyChanged(() => ShowPageBadge);
			}
		}
	}

	public bool ShowPageBadge => CurrentPage > 1;

	public E621Post? DetailPost {
		get => GetProperty(() => DetailPost);
		private set => SetProperty(() => DetailPost, value);
	}

	public bool IsViewingDetail => DetailPost != null;

	public bool IsVideoPlaying {
		get => GetProperty(() => IsVideoPlaying);
		private set => SetProperty(() => IsVideoPlaying, value);
	}

	public bool IsViewingImageDetail {
		get => GetProperty(() => IsViewingImageDetail);
		private set => SetProperty(() => IsViewingImageDetail, value);
	}

	public bool IsViewingVideoDetail {
		get => GetProperty(() => IsViewingVideoDetail);
		private set => SetProperty(() => IsViewingVideoDetail, value);
	}

	internal void UpdateDetailIndicator(E621Post? post, bool videoPlaying) {
		DetailPost = post;
		RaisePropertyChanged(() => IsViewingDetail);
		E621FileType type = post?.GetFileType() ?? E621FileType.Unknown;
		bool isVideo = type.IsVideo();
		bool isImage = type.IsImage();
		IsVideoPlaying = isVideo && videoPlaying;
		IsViewingVideoDetail = isVideo && !videoPlaying;
		IsViewingImageDetail = isImage;
	}

	public PostTabItem(E621MainViewModel parentViewModel, string[] tags, int initialPage = 1, string? initialPageCursor = null)
		: this(parentViewModel, PostTabKind.Search, tags, poolId: null, relationsRootPostId: null, setId: null, initialPage, initialPageCursor: initialPageCursor) {
	}

	private sealed class HeadlessPostTabContent : FrameworkElement, IPostTabContent {
		public int CurrentPage { get; set; } = 1;
		public Func<int, string?>? CursorResolver { get; set; }
		public void RefreshPosts() { }
		public string? TryGetPageCursor(int page) => CursorResolver?.Invoke(page);
		public TabSessionState CaptureSessionState(PostTabItem tabItem) => new() {
			Tags = tabItem.Tags,
			CurrentPage = CurrentPage,
			PageCursor = TryGetPageCursor(CurrentPage),
			Kind = (int)tabItem.Kind,
		};
		public void Dispose() { }
	}

	internal static PostTabItem CreateHeadlessForTesting(
		E621MainViewModel parentViewModel,
		ViewParameter viewParameter,
		string[] tags,
		int initialPage = 1,
		string? initialPageCursor = null,
		Func<int, string?>? cursorResolver = null
	) {
		HeadlessPostTabContent headlessContent = new() {
			CurrentPage = Math.Max(1, initialPage),
			CursorResolver = cursorResolver,
		};
		return new PostTabItem(
			parentViewModel,
			PostTabKind.Search,
			tags,
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: initialPage,
			initialPageCursor: initialPageCursor,
			viewParameterOverride: viewParameter,
			contentOverride: headlessContent);
	}

	private PostTabItem(
		E621MainViewModel parentViewModel,
		PostTabKind kind,
		string[] tags,
		int? poolId,
		int? relationsRootPostId,
		int? setId,
		int initialPage,
		string? collectionId = null,
		string? customTitle = null,
		IEnumerable<int>? pinnedPostIds = null,
		IReadOnlyList<E621Post>? initialPosts = null,
		int? autoOpenPostId = null,
		string? initialPageCursor = null,
		ViewParameter? viewParameterOverride = null,
		IPostTabContent? contentOverride = null
	) {
		ParentViewModel = parentViewModel ?? throw new ArgumentNullException(nameof(parentViewModel));
		ViewParameter = viewParameterOverride ?? parentViewModel.ViewParameter ?? throw new ArgumentNullException(nameof(ViewParameter));

		Api = E621API.GetAPI(ViewParameter.ModuleType);

		Kind = kind;
		Tags = tags ?? [];
		PoolId = poolId;
		SetId = setId;
		RelationsRootPostId = relationsRootPostId;
		CollectionId = string.IsNullOrWhiteSpace(collectionId) ? null : collectionId;
		CustomTitle = string.IsNullOrWhiteSpace(customTitle) ? null : customTitle.Trim();
		hasExplicitCustomTitle = CustomTitle != null;
		AutoOpenPostId = autoOpenPostId;
		InitialPosts = initialPosts;
		if (pinnedPostIds != null) {
			HashSet<int> seen = [];
			foreach (int id in pinnedPostIds) {
				if (id > 0 && seen.Add(id)) {
					PinnedPostIds.Add(id);
				}
			}
		} else if (initialPosts is { Count: > 0 }) {
			HashSet<int> seen = [];
			foreach (E621Post post in initialPosts) {
				if (post.ID > 0 && seen.Add(post.ID)) {
					PinnedPostIds.Add(post.ID);
				}
			}
		}

		InitialPage = Math.Max(1, initialPage);
		InitialPageCursor = E621API.IsValidPageCursor(initialPageCursor) ? initialPageCursor!.Trim().ToLowerInvariant() : null;
		CurrentPage = InitialPage;

		Title = kind switch {
			PostTabKind.Pool when poolId is int pid => PostTabTitleHelper.ForPool(pid),
			PostTabKind.Set when setId is int sid => PostTabTitleHelper.ForSet(sid),
			PostTabKind.Relations when relationsRootPostId is int rid => PostTabTitleHelper.ForRelations(rid),
			PostTabKind.Collection => PostTabTitleHelper.ForCollection(CustomTitle, PinnedPostIds),
			PostTabKind.Downloads => LocalizationService.Instance.GetString(LocKeys.E621_DownloadsLibrary_TabTitle),
			PostTabKind.Subscriptions => LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_TabTitle),
			_ => PostTabTitleHelper.FromTags(Tags),
		};

		for (int i = 0; i < 4; i++) {
			CoverPreviewUrls.Add(null);
			CoverPreviewImages.Add(null);
		}

		Posts.CollectionChanged += OnPostsCollectionChanged;

		content = contentOverride ?? (kind switch {
			PostTabKind.Relations => CreateRelationsContent(),
			_ => CreatePostsContent(),
		});
		View = content as FrameworkElement ?? new FrameworkElement();
	}

	public static PostTabItem CreatePool(E621MainViewModel parent, int poolId, int initialPage = 1) =>
		new(parent, PostTabKind.Pool, [$"pool:{poolId}"], poolId, null, null, initialPage);

	public static PostTabItem CreateSet(E621MainViewModel parent, int setId, int initialPage = 1) =>
		new(parent, PostTabKind.Set, [$"set:{setId}"], null, null, setId, initialPage);

	public static PostTabItem CreateRelations(E621MainViewModel parent, int rootPostId) =>
		new(parent, PostTabKind.Relations, [$"id:{rootPostId}"], null, rootPostId, null, 1);

	public static PostTabItem CreateDownloadsLibrary(E621MainViewModel parent, int initialPage = 1) =>
		new(parent, PostTabKind.Downloads, [], null, null, null, initialPage);

	public static PostTabItem CreateSubscriptions(E621MainViewModel parent, int initialPage = 1) =>
		new(parent, PostTabKind.Subscriptions, [], null, null, null, initialPage);

	public static PostTabItem CreateSinglePost(E621MainViewModel parent, E621Post post) {
		string? firstArtist = post.Tags?.Artist?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
		string title = PostTabTitleHelper.ForSinglePost(post.ID, firstArtist);
		return new PostTabItem(
			parent,
			PostTabKind.Collection,
			[$"id:{post.ID}"],
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: 1,
			collectionId: null,
			customTitle: title,
			pinnedPostIds: [post.ID],
			initialPosts: [post],
			autoOpenPostId: post.ID);
	}

	public static PostTabItem CreatePinnedPosts(E621MainViewModel parent, IReadOnlyList<E621Post> posts, string? customTitle = null) {
		List<E621Post> unique = posts.Where(p => p != null && p.ID > 0).DistinctBy(p => p.ID).ToList();
		if (unique.Count == 1 && string.IsNullOrWhiteSpace(customTitle)) {
			return CreateSinglePost(parent, unique[0]);
		}

		string title = PostTabTitleHelper.ForCollection(customTitle, unique.Select(p => p.ID).ToArray());
		return new PostTabItem(
			parent,
			PostTabKind.Collection,
			[],
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: 1,
			collectionId: null,
			customTitle: title,
			pinnedPostIds: unique.Select(p => p.ID),
			initialPosts: unique,
			autoOpenPostId: unique.Count == 1 ? unique[0].ID : null);
	}

	public static PostTabItem CreatePinnedPostIds(
		E621MainViewModel parent,
		IEnumerable<int> postIds,
		string? customTitle = null,
		int initialPage = 1,
		bool autoOpenIfSingle = false
	) {
		int[] ids = postIds.Where(id => id > 0).Distinct().ToArray();
		string title = PostTabTitleHelper.ForCollection(customTitle, ids);
		return new PostTabItem(
			parent,
			PostTabKind.Collection,
			ids.Length == 1 ? [$"id:{ids[0]}"] : [],
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: initialPage,
			collectionId: null,
			customTitle: title,
			pinnedPostIds: ids,
			initialPosts: null,
			autoOpenPostId: autoOpenIfSingle && ids.Length == 1 ? ids[0] : null);
	}

	public static PostTabItem CreateLocalCollection(E621MainViewModel parent, LocalCollection collection, int initialPage = 1) =>
		new(
			parent,
			PostTabKind.Collection,
			[],
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: initialPage,
			collectionId: collection.Id,
			customTitle: collection.Name,
			pinnedPostIds: collection.PostIds);

	public static PostTabItem CreateLocalCollectionById(
		E621MainViewModel parent,
		string collectionId,
		string? fallbackTitle = null,
		int initialPage = 1
	) {
		LocalCollection? col = parent.ViewParameter != null
			? LocalCollectionService.Get(parent.ViewParameter.ModuleType).FindById(collectionId)
			: null;
		return new PostTabItem(
			parent,
			PostTabKind.Collection,
			[],
			poolId: null,
			relationsRootPostId: null,
			setId: null,
			initialPage: initialPage,
			collectionId: collectionId,
			customTitle: col?.Name ?? fallbackTitle ?? LocalizationService.Instance.GetString(LocKeys.E621_Tabs_TitleCollectionFallback),
			pinnedPostIds: col?.PostIds);
	}

	private IPostTabContent CreatePostsContent() {
		PostsView view = new(this);
		return view;
	}

	private IPostTabContent CreateRelationsContent() {
		RelationsGraphView view = new(this);
		return view;
	}

	private void OnPostsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateCoverPreviews();

	private void UpdateCoverPreviews() {
		int nonNullCount = 0;
		for (int i = 0; i < 4; i++) {
			E621Post? post = i < Posts.Count ? Posts[i] : null;
			string? url = post?.Preview?.URL;
			if (string.IsNullOrWhiteSpace(url)) {
				url = null;
			}

			if (url != null) {
				nonNullCount++;
			}

			if (!string.Equals(CoverPreviewUrls[i], url, StringComparison.Ordinal)) {
				CoverPreviewUrls[i] = url;
				BindCoverCacheSlot(i, post, url);
			} else if (url != null && CoverPreviewImages[i] == null && coverCacheItems[i] == null) {
				BindCoverCacheSlot(i, post, url);
			}
		}

		CoverImageUrl = CoverPreviewUrls.FirstOrDefault(u => u != null);
		CoverImage = CoverPreviewImages.FirstOrDefault(img => img != null);
		HasAnyCoverPreview = nonNullCount > 0;
		HasMultipleCoverPreviews = nonNullCount > 1;
	}

	private void BindCoverCacheSlot(int slotIndex, E621Post? post, string? url) {
		UnbindCoverCacheSlot(slotIndex);

		if (post == null || string.IsNullOrWhiteSpace(url)) {
			CoverPreviewImages[slotIndex] = null;
			return;
		}

		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, url));
		if (item.IsNull) {
			CoverPreviewImages[slotIndex] = null;
			return;
		}

		BitmapSource? immediate = TabSwitcherEntry.ExtractStaticBitmap(item);
		if (immediate != null) {
			CoverPreviewImages[slotIndex] = immediate;
			return;
		}

		CoverPreviewImages[slotIndex] = null;
		coverCacheItems[slotIndex] = item;
		item.Updated += OnCoverCacheItemUpdated;
		if (!item.HasCompleted && !item.HasError) {
			item.Initialize(MediaDownloadPriority.Visible);
		}
	}

	private void UnbindCoverCacheSlot(int slotIndex) {
		BitmapCacheItem? existing = coverCacheItems[slotIndex];
		if (existing != null) {
			existing.Updated -= OnCoverCacheItemUpdated;
			coverCacheItems[slotIndex] = null;
		}
	}

	private void OnCoverCacheItemUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		void Apply() {
			bool anyUpdated = false;
			for (int i = 0; i < coverCacheItems.Length; i++) {
				if (!ReferenceEquals(coverCacheItems[i], sender)) {
					continue;
				}
				coverCacheItems[i] = null;
				sender.Updated -= OnCoverCacheItemUpdated;
				CoverPreviewImages[i] = TabSwitcherEntry.ExtractStaticBitmap(sender);
				anyUpdated = true;
			}

			if (anyUpdated) {
				CoverImage = CoverPreviewImages.FirstOrDefault(img => img != null);
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	public void Refresh() => content.RefreshPosts();

	public int GetContentPage() => content.CurrentPage;

	public string? GetPageCursor(int page) => content.TryGetPageCursor(page);

	public TabSessionState CaptureSessionState() {
		TabSessionState state = content.CaptureSessionState(this);
		state.GroupId = Group?.Id;
		return state;
	}

	public void Dispose() {
		for (int i = 0; i < coverCacheItems.Length; i++) {
			UnbindCoverCacheSlot(i);
		}
		if (group != null) {
			group.PropertyChanged -= OnGroupPropertyChanged;
			group = null;
		}
		Posts.CollectionChanged -= OnPostsCollectionChanged;
		content.Dispose();
	}
}
