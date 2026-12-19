using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.ViewModels;

internal sealed class RelationsGraphViewModel(
	IAppSettingsService appSettingsService,
	IDownloadService downloadService,
	IDownloadIndexService downloadIndexService,
	IEventAggregator eventAggregator
) : ViewModelBase, IDisposable {

	public event Action? LayoutReady;
	public event Action<RelationGraphNodeViewModel?>? ReturnedFromDetail;

	private readonly Dispatcher? uiDispatcher =
		Application.Current?.Dispatcher
		?? (SynchronizationContext.Current is DispatcherSynchronizationContext ? Dispatcher.CurrentDispatcher : null);

	private CancellationTokenSource? loadCts;
	private TagListsService? tagListsService;
	private RelationTreeNode? loadedRoot;
	private int loadedSeedId;
	private IReadOnlyList<RelationNodeLayoutSlot> currentSlots = [];
	private int? lastDetailPostId;
	private bool hasCompletedInitialLoad;
	private bool disposed;

	internal bool HasCompletedInitialLoad => hasCompletedInitialLoad;

	public RelationsGraphViewModel() : this(
		IoC.Resolve<IAppSettingsService>()!,
		IoC.Resolve<IDownloadService>()!,
		IoC.Resolve<IDownloadIndexService>()!,
		IoC.Resolve<IEventAggregator>()!
	) {
	}

	private void InitDefaultVisibility() {
		// Visibility defaults to Visible (enum 0), which would let the detail overlay
		// cover the graph before anything is loaded.
		GraphVisibility = Visibility.Visible;
		DetailVisibility = Visibility.Collapsed;
		LoadingVisibility = Visibility.Collapsed;
		EmptyVisibility = Visibility.Collapsed;
	}

	/// <summary>Set before the tree loads so the header/status can render immediately.</summary>
	public string HeaderTitle {
		get => GetProperty(() => HeaderTitle);
		private set => SetProperty(() => HeaderTitle, value);
	}

	public string StatusText {
		get => GetProperty(() => StatusText);
		private set => SetProperty(() => StatusText, value);
	}

	public PostsViewModel? PostsHost {
		get => GetProperty(() => PostsHost);
		private set => SetProperty(() => PostsHost, value);
	}

	public PostTabItem TabItem {
		get => GetProperty(() => TabItem);
		private set => SetProperty(() => TabItem, value);
	}

	public ModuleType ModuleType => TabItem?.ViewParameter?.ModuleType ?? ModuleType.E621;

	public Visibility GraphVisibility {
		get => GetProperty(() => GraphVisibility);
		private set => SetProperty(() => GraphVisibility, value);
	}

	public Visibility DetailVisibility {
		get => GetProperty(() => DetailVisibility);
		private set {
			if (SetProperty(() => DetailVisibility, value)) {
				RaisePropertyChanged(nameof(HasOpenDetail));
			}
		}
	}

	public bool HasOpenDetail => DetailVisibility == Visibility.Visible;

	public Visibility LoadingVisibility {
		get => GetProperty(() => LoadingVisibility);
		private set {
			if (SetProperty(() => LoadingVisibility, value)) {
				RaisePropertyChanged(nameof(IsLoading));
			}
		}
	}

	public bool IsLoading => LoadingVisibility == Visibility.Visible;

	public Visibility EmptyVisibility {
		get => GetProperty(() => EmptyVisibility);
		private set => SetProperty(() => EmptyVisibility, value);
	}

	public RelationGraphOrientation Orientation {
		get => GetProperty(() => Orientation);
		private set {
			if (SetProperty(() => Orientation, value)) {
				RaisePropertyChanged(nameof(OrientationIcon));
				RaisePropertyChanged(nameof(OrientationLabel));
			}
		}
	}

	public IconNameEnum OrientationIcon => Orientation == RelationGraphOrientation.TopDown
		? IconNameEnum.ArrowDown_Regular
		: IconNameEnum.ArrowRight_Regular;

	public string OrientationLabel => Orientation == RelationGraphOrientation.TopDown
		? "Layout: Top-Down (click for Left-Right)"
		: "Layout: Left-Right (click for Top-Down)";

	public string HintText => BuildHintText();

	public ObservableCollection<RelationGraphNodeViewModel> Nodes { get; } = [];
	public ObservableCollection<RelationGraphEdgeViewModel> Edges { get; } = [];

	public double GraphWidth {
		get => GetProperty(() => GraphWidth);
		private set => SetProperty(() => GraphWidth, value);
	}

	public double GraphHeight {
		get => GetProperty(() => GraphHeight);
		private set => SetProperty(() => GraphHeight, value);
	}

	private RelationGraphNodeViewModel? focusedNode;
	public RelationGraphNodeViewModel? FocusedNode {
		get => focusedNode;
		set {
			if (ReferenceEquals(focusedNode, value)) {
				return;
			}
			focusedNode?.IsKeyboardFocused = false;
			focusedNode = value;
			focusedNode?.IsKeyboardFocused = true;
			RaisePropertyChanged(nameof(FocusedNode));
			UpdateActiveEdges();
		}
	}

	private RelationGraphNodeViewModel? hoveredNode;
	public RelationGraphNodeViewModel? HoveredNode {
		get => hoveredNode;
		set {
			if (ReferenceEquals(hoveredNode, value)) {
				return;
			}
			hoveredNode = value;
			RaisePropertyChanged(nameof(HoveredNode));
			UpdateActiveEdges();
		}
	}

	public void Initialize(PostTabItem postTabItem) {
		InitDefaultVisibility();
		TabItem = postTabItem;
		HeaderTitle = postTabItem.Title;
		Orientation = postTabItem.RestoredSession?.RelationsLayout == (int)RelationGraphOrientation.LeftRight
			? RelationGraphOrientation.LeftRight
			: RelationGraphOrientation.TopDown;

		PostsHost = IoC.Resolve<PostsViewModel>()!;
		PostsHost.Initialize(postTabItem, autoRefresh: false, headless: true);
		PostsHost.CurrentPostChanged += OnCurrentPostChanged;

		tagListsService = TagListsService.Get(ModuleType);
		tagListsService.EnsureLoaded();
		tagListsService.Changed += OnTagListsChanged;
		eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		downloadIndexService.IndexChanged += OnDownloadIndexChanged;
		if (ShortcutService.Instance is { } shortcutSvc) {
			shortcutSvc.ShortcutsChanged += OnShortcutsChanged;
		}

		RaisePropertyChanged(nameof(HintText));
		RaisePropertyChanged(nameof(OrientationIcon));
		RaisePropertyChanged(nameof(OrientationLabel));

		Refresh();
	}

	public void Dispose() {
		if (disposed) {
			return;
		}
		disposed = true;

		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}

		if (tagListsService != null) {
			tagListsService.Changed -= OnTagListsChanged;
			tagListsService = null;
		}
		eventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		downloadIndexService.IndexChanged -= OnDownloadIndexChanged;
		if (ShortcutService.Instance is { } shortcutSvc) {
			shortcutSvc.ShortcutsChanged -= OnShortcutsChanged;
		}

		ClearGraph();
		if (PostsHost != null) {
			PostsHost.CurrentPostChanged -= OnCurrentPostChanged;
			PostsHost.Dispose();
		}
	}

	private void RunOnUi(Action action) {
		if (disposed) {
			return;
		}
		if (uiDispatcher == null || uiDispatcher.CheckAccess()) {
			action();
		} else {
			_ = uiDispatcher.BeginInvoke(() => {
				if (!disposed) {
					action();
				}
			});
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) => RunOnUi(() => {
		foreach (RelationGraphNodeViewModel node in Nodes) {
			node.RefreshTagLists();
		}
	});

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) => RunOnUi(() => {
		downloadIndexService.EnsureRoot(args.Model.DownloadFolderPath);
		foreach (RelationGraphNodeViewModel node in Nodes) {
			node.RefreshTagLists();
		}
		RefreshDownloadedBadges();
	});

	private void OnDownloadIndexChanged(object? sender, EventArgs e) => RunOnUi(RefreshDownloadedBadges);

	private void OnShortcutsChanged(object? sender, EventArgs e) => RunOnUi(() => RaisePropertyChanged(nameof(HintText)));

	private void RefreshDownloadedBadges() {
		string site = E621API.GetHost(ModuleType);
		foreach (RelationGraphNodeViewModel node in Nodes) {
			node.IsDownloaded = downloadIndexService.IsDownloaded(site, node.Post.ID.ToString());
		}
	}

	private void UpdateActiveEdges() {
		int? activeId = (hoveredNode ?? focusedNode)?.Post.ID;
		foreach (RelationGraphEdgeViewModel edge in Edges) {
			edge.IsActiveEdge = activeId is int id && (edge.FromPostId == id || edge.ToPostId == id);
		}
	}

	private void OnCurrentPostChanged(PostsViewModel sender, E621Post? args) {
		bool hasPost = args != null;
		if (hasPost) {
			lastDetailPostId = args!.ID;
			DetailVisibility = Visibility.Visible;
			GraphVisibility = Visibility.Collapsed;
			return;
		}

		DetailVisibility = Visibility.Collapsed;
		GraphVisibility = Visibility.Visible;

		RelationGraphNodeViewModel? matched = lastDetailPostId is int pid
			? Nodes.FirstOrDefault(n => n.Post.ID == pid)
			: FocusedNode;
		if (matched != null) {
			FocusedNode = matched;
		}
		ReturnedFromDetail?.Invoke(matched);
	}

	public void OpenNode(RelationGraphNodeViewModel? node) {
		if (node == null) {
			return;
		}
		FocusedNode = node;
		if (node.Post.HasNoValidURLs()) {
			TabItem?.ParentViewModel.ShowToast($"Post #{node.Post.ID} was deleted or has no media file");
			return;
		}
		PostsHost?.CurrentPost = node.Post;
	}

	public void OpenFocusedNode() {
		if (FocusedNode == null && Nodes.Count > 0) {
			FocusedNode = Nodes.FirstOrDefault(n => n.IsSeed) ?? Nodes[0];
		}
		OpenNode(FocusedNode);
	}

	public void OpenNodeInNewTab(E621Post? post, bool activate) {
		if (post == null || TabItem == null) {
			return;
		}
		if (post.HasNoValidURLs()) {
			TabItem.ParentViewModel.ShowToast($"Post #{post.ID} was deleted or has no media file");
			return;
		}
		TabItem.ParentViewModel.OpenSinglePostInNewTab(post, TabItem, activate);
	}

	public void OpenPostInBrowser(E621Post? post) {
		if (post != null) {
			post.GetPostLink(ModuleType).OpenInBrowser();
		}
	}

	public void CopyPostId(E621Post? post) {
		if (post != null) {
			post.ID.ToString().CopyToClipboard();
			TabItem?.ParentViewModel.ShowToast($"Copied ID #{post.ID}");
		}
	}

	public void CopyPostLink(E621Post? post) {
		if (post != null) {
			post.GetPostLink(ModuleType).CopyToClipboard();
			TabItem?.ParentViewModel.ShowToast($"Copied link for #{post.ID}");
		}
	}

	public Task CopyPostImageAsync(E621Post? post) =>
		PostImageClipboardHelper.CopyPostImageAsync(post, msg => TabItem?.ParentViewModel.ShowToast(msg));

	public void DownloadPost(E621Post? post) {
		if (post == null || TabItem == null || post.File == null || post.File.URL.IsBlank()) {
			return;
		}
		QueueDownloads([post]);
	}

	public bool MoveFocus(NavDirection direction) {
		if (Nodes.Count == 0) {
			return false;
		}

		if (FocusedNode == null) {
			FocusedNode = Nodes.FirstOrDefault(n => n.IsSeed) ?? Nodes[0];
			return true;
		}

		int targetId = RelationGraphLayoutEngine.FindDirectionalTarget(
			currentSlots,
			FocusedNode.Post.ID,
			direction,
			Orientation
		);
		if (targetId <= 0) {
			return false;
		}

		RelationGraphNodeViewModel? target = Nodes.FirstOrDefault(n => n.Post.ID == targetId);
		if (target == null) {
			return false;
		}

		FocusedNode = target;
		return true;
	}

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(Refresh);

	private DelegateCommand? toggleOrientationCommand;
	public IDelegateCommand ToggleOrientationCommand => toggleOrientationCommand ??= new(ToggleOrientation);

	private DelegateCommand? openAllInNewTabCommand;
	public IDelegateCommand OpenAllInNewTabCommand => openAllInNewTabCommand ??= new(OpenAllInNewTab, CanOpenAllInNewTab);

	private DelegateCommand? downloadAllCommand;
	public IDelegateCommand DownloadAllCommand => downloadAllCommand ??= new(DownloadAll, CanDownloadAll);

	private void ToggleOrientation() {
		int? focusedId = FocusedNode?.Post.ID;
		Orientation = Orientation == RelationGraphOrientation.TopDown
			? RelationGraphOrientation.LeftRight
			: RelationGraphOrientation.TopDown;

		if (loadedRoot != null) {
			BuildLayout(loadedRoot, loadedSeedId, focusedId);
			LayoutReady?.Invoke();
		}

		TabItem?.ParentViewModel.ScheduleSessionSave();
	}

	private bool CanOpenAllInNewTab() => Nodes.Any(n => !n.Post.HasNoValidURLs());

	private void OpenAllInNewTab() {
		if (TabItem == null) {
			return;
		}
		List<E621Post> posts = Nodes
			.Select(n => n.Post)
			.Where(p => !p.HasNoValidURLs())
			.DistinctBy(p => p.ID)
			.ToList();
		if (posts.Count == 0) {
			TabItem.ParentViewModel.ShowToast("No viewable posts in this relation tree");
			return;
		}
		TabItem.ParentViewModel.OpenPinnedPostsInNewTab(posts, TabItem, activate: true, customTitle: $"Relations · #{loadedSeedId}");
	}

	private bool CanDownloadAll() => Nodes.Any(n => n.CanDownload);

	private void DownloadAll() {
		List<E621Post> posts = Nodes
			.Select(n => n.Post)
			.Where(p => p.File != null && p.File.URL.IsNotBlank())
			.DistinctBy(p => p.ID)
			.ToList();
		if (posts.Count > 0) {
			QueueDownloads(posts);
		}
	}

	private void QueueDownloads(IReadOnlyList<E621Post> posts) {
		if (TabItem == null || posts.Count == 0) {
			return;
		}
		string folder = appSettingsService.Model.DownloadFolderPath;
		if (folder.IsBlank()) {
			TabItem.ParentViewModel.ShowToast("Set a download folder in Settings");
			if (TabItem.ParentViewModel.ShowAppSettingsDialogCommand.CanExecute(null)) {
				TabItem.ParentViewModel.ShowAppSettingsDialogCommand.Execute(null);
			}
			return;
		}

		string site = E621API.GetHost(ModuleType);
		List<E621PostDownloadable> items = posts
			.Select(p => new E621PostDownloadable(
				p,
				site,
				DownloadGroupingHelper.ResolveSubDirectory(appSettingsService.Model, TabItem.Tags, p)))
			.Where(d => d.CanDownload)
			.ToList();

		if (items.Count == 0) {
			return;
		}

		downloadService.StartDownloads(items, folder);
		TabItem.ParentViewModel.ShowToast(
			items.Count == 1
				? $"Queued #{posts[0].ID} for download"
				: $"Queued {items.Count} posts for download");
	}

	private void RaiseActionCommandsCanExecuteChanged() {
		openAllInNewTabCommand?.RaiseCanExecuteChanged();
		downloadAllCommand?.RaiseCanExecuteChanged();
	}

	private async void Refresh() {
		if (TabItem?.RelationsRootPostId is not int seedId || seedId <= 0) {
			StatusText = "Missing relations root post id.";
			EmptyVisibility = Visibility.Visible;
			return;
		}

		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		loadCts = new CancellationTokenSource();
		CancellationToken token = loadCts.Token;

		TabItem.LoadingStatus.Initialize();
		LoadingVisibility = Visibility.Visible;
		EmptyVisibility = Visibility.Collapsed;
		StatusText = "Loading relationship tree...";

		bool firstLoad = !hasCompletedInitialLoad;
		int? preserveFocusId = FocusedNode?.Post.ID;

		loadedRoot = null;
		loadedSeedId = seedId;
		ClearGraph();
		TabItem.Posts.Clear();
		PostsHost?.CurrentPost = null;

		try {
			RelationTreeBuildResult result = await TabItem.Api.BuildRelationTreeAsync(seedId, token);
			token.ThrowIfCancellationRequested();

			TabSessionState? restoredSession = firstLoad ? TabItem.RestoredSession : null;
			if (firstLoad && restoredSession?.RelationsLayout is int savedLayout) {
				Orientation = savedLayout == (int)RelationGraphOrientation.LeftRight
					? RelationGraphOrientation.LeftRight
					: RelationGraphOrientation.TopDown;
			}

			foreach (E621Post post in result.FlatOrdered) {
				if (!post.HasNoValidURLs()) {
					TabItem.Posts.Add(post);
				}
			}
			PostsHost?.SyncVisiblePostsForHeadless();

			loadedRoot = result.Root;
			int maxDepth = BuildLayout(result.Root, seedId, preserveFocusId);

			if (Nodes.Count == 0) {
				StatusText = "No related posts found.";
				EmptyVisibility = Visibility.Visible;
			} else {
				int deletedCount = Nodes.Count(n => n.IsDeleted);
				string deletedSuffix = deletedCount > 0 ? $" ({deletedCount} deleted)" : string.Empty;
				int levels = maxDepth + 1;
				StatusText = $"{Nodes.Count} related post{(Nodes.Count == 1 ? "" : "s")}{deletedSuffix} · {levels} level{(levels == 1 ? "" : "s")}";
				LayoutReady?.Invoke();
			}

			TabItem.LoadingStatus.Done();
			hasCompletedInitialLoad = true;
			if (firstLoad) {
				TabItem.RestoredSession = null;
			}

			if (restoredSession?.OpenPostDetail is { PostId: > 0 } restoredDetail && PostsHost != null) {
				await PostsHost.RestoreOpenPostDetailForHostAsync(restoredDetail, token);
			}
		} catch (OperationCanceledException) {
			// A newer refresh owns the status from here on.
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			StatusText = ex.Message;
			EmptyVisibility = Visibility.Visible;
			TabItem.LoadingStatus.ErrorClose(ex);
		} finally {
			if (!token.IsCancellationRequested) {
				LoadingVisibility = Visibility.Collapsed;
			}
		}
	}

	private void ClearGraph() {
		focusedNode = null;
		hoveredNode = null;
		foreach (RelationGraphNodeViewModel node in Nodes) {
			node.Dispose();
		}

		Nodes.Clear();
		Edges.Clear();
		currentSlots = [];
		GraphWidth = 0;
		GraphHeight = 0;
		RaisePropertyChanged(nameof(FocusedNode));
		RaisePropertyChanged(nameof(HoveredNode));
		RaiseActionCommandsCanExecuteChanged();
	}

	private int BuildLayout(RelationTreeNode? root, int seedId, int? preferredFocusId) {
		ClearGraph();
		if (root == null) {
			return 0;
		}

		RelationGraphLayoutResult layout = RelationGraphLayoutEngine.BuildLayout(root, seedId, Orientation);
		currentSlots = layout.Nodes;
		string site = E621API.GetHost(ModuleType);

		foreach (RelationNodeLayoutSlot slot in layout.Nodes) {
			bool downloaded = downloadIndexService.IsDownloaded(site, slot.TreeNode.Post.ID.ToString());
			Nodes.Add(new RelationGraphNodeViewModel(slot, ModuleType, downloaded, uiDispatcher));
		}

		foreach (RelationEdgeLayoutSlot edge in layout.Edges) {
			Edges.Add(new RelationGraphEdgeViewModel(edge));
		}

		GraphWidth = layout.GraphWidth;
		GraphHeight = layout.GraphHeight;

		RelationGraphNodeViewModel? focusTarget = (preferredFocusId is int fid ? Nodes.FirstOrDefault(n => n.Post.ID == fid) : null)
			?? Nodes.FirstOrDefault(n => n.IsSeed)
			?? Nodes.FirstOrDefault();
		FocusedNode = focusTarget;

		RaiseActionCommandsCanExecuteChanged();
		return layout.MaxDepth;
	}

	private static string BuildHintText() {
		List<string> parts = [];

		string up = ShortcutUI.FormatPrimary(ShortcutActions.NavUp);
		string left = ShortcutUI.FormatPrimary(ShortcutActions.NavLeft);
		string down = ShortcutUI.FormatPrimary(ShortcutActions.NavDown);
		string right = ShortcutUI.FormatPrimary(ShortcutActions.NavRight);
		if (!string.IsNullOrEmpty(up) && !string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(down) && !string.IsNullOrEmpty(right)) {
			parts.Add($"{up}{left}{down}{right}: navigate");
		}

		string confirm = ShortcutUI.FormatPrimary(ShortcutActions.NavConfirm);
		if (!string.IsNullOrEmpty(confirm)) {
			parts.Add($"{confirm}: open");
		}

		string menu = ShortcutUI.FormatPrimary(ShortcutActions.NavContextMenu);
		if (!string.IsNullOrEmpty(menu)) {
			parts.Add($"{menu}: menu");
		}

		parts.Add("Drag: pan");
		parts.Add("Scroll: zoom");

		string fit = ShortcutUI.FormatPrimary(ShortcutActions.RelationsFitView);
		if (!string.IsNullOrEmpty(fit)) {
			parts.Add($"{fit}: fit");
		}

		string layout = ShortcutUI.FormatPrimary(ShortcutActions.RelationsToggleLayout);
		if (!string.IsNullOrEmpty(layout)) {
			parts.Add($"{layout}: layout");
		}

		return string.Join(" · ", parts);
	}
}

internal sealed class RelationGraphNodeViewModel : INotifyPropertyChanged, IDisposable {
	public event PropertyChangedEventHandler? PropertyChanged;

	private readonly Dispatcher? uiDispatcher;
	private BitmapCacheItem? previewItem;
	private IDisposable? previewPin;
	private bool disposed;

	public RelationGraphNodeViewModel(
		RelationNodeLayoutSlot slot,
		ModuleType moduleType,
		bool isDownloaded,
		Dispatcher? uiDispatcher
	) {
		this.uiDispatcher = uiDispatcher;
		Post = slot.TreeNode.Post;
		Depth = slot.TreeNode.Depth;
		IsSeed = slot.TreeNode.IsSeed;
		HasParent = slot.ParentPostId.HasValue;
		Role = slot.Role;
		RoleBadgeText = slot.BadgeText;
		IsOnSeedLineage = slot.IsOnSeedLineage;
		ModuleType = moduleType;
		X = slot.X;
		Y = slot.Y;
		IsDownloaded = isDownloaded;

		E621FileType fileType = Post.GetFileType();
		IsVideo = fileType.IsVideo();
		HasMediaBadge = IsVideo || fileType.IsGif() || fileType == E621FileType.SWF;
		MediaBadgeText = fileType switch {
			_ when IsVideo && NumberHelper.ConvertDouble(Post.Duration, out double dur) => $"{Math.Round(dur)}s",
			_ when IsVideo => "VID",
			_ when fileType.IsGif() => "GIF",
			E621FileType.SWF => "SWF",
			_ => string.Empty,
		};
		HasSound = Post.GetSoundWarningType() is SoundWarningType.Sound or SoundWarningType.SoundWarning;
		IsDeleted = Post.Flags?.deleted == true;

		SolidColorBrush ratingBrush = new(InternalHelper.GetRatingColor(Post.Rating));
		ratingBrush.Freeze();
		RatingBrush = ratingBrush;

		ApplyTagLists();
		Post.PropertyChanged += OnPostPropertyChanged;
		LoadPreview();
	}

	private void RunOnUi(Action action) {
		if (disposed) {
			return;
		}
		if (uiDispatcher == null || uiDispatcher.CheckAccess()) {
			action();
		} else {
			_ = uiDispatcher.BeginInvoke(() => {
				if (!disposed) {
					action();
				}
			});
		}
	}

	private void OnPostPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(E621Post.IsFavorited) or nameof(E621Post.FavCount) or nameof(E621Post.Score)) {
			RunOnUi(() => {
				Raise(nameof(IsFavorited));
				Raise(nameof(ToolTipText));
			});
		}
	}

	private void LoadPreview() {
		string? url = Post.Preview?.URL;
		if (url.IsBlank()) {
			return;
		}

		previewItem = BitmapCacheService.Get(url, E621MediaCacheKeys.For(Post, E621MediaCacheKeys.Preview, url));
		if (previewItem.IsNull) {
			previewItem = null;
			return;
		}

		previewItem.Updated += PreviewUpdated;
		previewItem.Initialize(MediaDownloadPriority.Background);
		if (previewItem.HasCompleted) {
			ApplyPreview(previewItem);
		}
	}

	private void PreviewUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		sender.Updated -= PreviewUpdated;
		if (!disposed && args.HasCompleted) {
			RunOnUi(() => ApplyPreview(sender));
		}
	}

	private void ApplyPreview(BitmapCacheItem item) {
		item.Updated -= PreviewUpdated;
		BitmapImage? bitmap = item.Image ?? item.GifImage?.GetPreviewBitmap();
		if (bitmap != null) {
			previewPin?.Dispose();
			previewPin = item.Pin();
			PreviewImage = bitmap;
			Raise(nameof(ShowPlaceholder));
		}
	}

	public E621Post Post { get; }
	public ModuleType ModuleType { get; }
	public int Depth { get; }
	public bool IsSeed { get; }
	public bool HasParent { get; }
	public RelationNodeRole Role { get; }
	public string RoleBadgeText { get; }
	public bool IsOnSeedLineage { get; }
	public double X { get; }
	public double Y { get; }

	public bool IsDeleted { get; }
	public bool ShowPlaceholder => IsDeleted || (Post.Preview?.URL.IsBlank() != false && PreviewImage == null);
	public IconNameEnum PlaceholderIcon => IsDeleted ? IconNameEnum.Delete_Regular : IconNameEnum.Image_Regular;
	public string PlaceholderText => IsDeleted ? "Deleted" : "No preview";

	public string RatingLetter => Post.Rating switch {
		E621Rating.Safe => "S",
		E621Rating.Questionable => "Q",
		_ => "E",
	};
	public Brush RatingBrush { get; }

	public bool HasMediaBadge { get; }
	public bool IsVideo { get; }
	public string MediaBadgeText { get; }
	public bool HasSound { get; }

	public bool IsFavorited => Post.IsFavorited;
	public bool CanDownload => Post.File != null && Post.File.URL.IsNotBlank();

	public bool IsDownloaded {
		get;
		set {
			if (field != value) {
				field = value;
				Raise(nameof(IsDownloaded));
			}
		}
	}

	public bool IsKeyboardFocused {
		get;
		set {
			if (field != value) {
				field = value;
				Raise(nameof(IsKeyboardFocused));
			}
		}
	}

	public bool IsBlacklistedRevealed {
		get;
		set {
			if (field != value) {
				field = value;
				Raise(nameof(IsBlacklistedRevealed));
			}
		}
	}

	public ObservableCollection<HighlightBadge> HighlightBadges { get; } = [];
	public int ExtraHighlightCount { get; private set; }
	public bool HasExtraHighlights => ExtraHighlightCount > 0;
	public string ExtraHighlightToolTip { get; private set; } = string.Empty;

	public void RefreshTagLists() => ApplyTagLists();

	private void ApplyTagLists() {
		PostTagAppearance appearance = TagListsService.Get(ModuleType).Evaluate(Post);
		int take = Math.Min(3, appearance.Highlights.Count);
		HighlightBadges.Clear();
		for (int i = 0; i < take; i++) {
			HighlightBadges.Add(appearance.Highlights[i]);
		}

		ExtraHighlightCount = Math.Max(0, appearance.Highlights.Count - take);
		ExtraHighlightToolTip = ExtraHighlightCount > 0
			? string.Join(", ", appearance.Highlights.Skip(take).Select(h => h.Name))
			: string.Empty;
		Raise(nameof(ExtraHighlightCount));
		Raise(nameof(HasExtraHighlights));
		Raise(nameof(ExtraHighlightToolTip));
	}

	public void Dispose() {
		if (disposed) {
			return;
		}

		disposed = true;
		Post.PropertyChanged -= OnPostPropertyChanged;
		previewItem?.Updated -= PreviewUpdated;
		previewItem = null;
		previewPin?.Dispose();
		previewPin = null;
	}

	public string Title => $"#{Post.ID}";

	public BitmapImage? PreviewImage {
		get;
		private set {
			field = value;
			Raise(nameof(PreviewImage));
		}
	}

	public string ToolTipText {
		get {
			List<string> lines = [
				$"Post #{Post.ID} · {RoleBadgeText}",
				$"Rating: {Post.Rating} · Score: {Post.Score?.Total ?? 0} · Favs: {Post.FavCount}",
			];
			if (Post.File is { Width: > 0, Height: > 0 } file) {
				string ext = string.IsNullOrWhiteSpace(file.Ext) ? string.Empty : $" ({file.Ext.ToUpperInvariant()})";
				lines.Add($"{file.Width} × {file.Height}{ext}");
			}
			if (IsDeleted) {
				lines.Add("[Deleted]");
			}
			return string.Join("\n", lines);
		}
	}

	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

internal sealed class RelationGraphEdgeViewModel(RelationEdgeLayoutSlot slot) : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public int FromPostId { get; } = slot.FromPostId;
	public int ToPostId { get; } = slot.ToPostId;
	public bool IsLineageEdge { get; } = slot.IsLineageEdge;
	public Geometry Data { get; } = slot.Geometry;

	public bool IsActiveEdge {
		get;
		set {
			if (field != value) {
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActiveEdge)));
			}
		}
	}
}
