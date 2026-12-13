using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

internal partial class RelationsGraphView : UserControl, IPostTabContent {
	private readonly RelationsGraphViewModel viewModel;

	private const double MinScale = 0.15;
	private const double MaxScale = 4.0;
	private const double ZoomStep = 1.12;
	private const double GridSpacing = 48;
	private const double PanDragThreshold = 3;

	private bool isPanning;
	private bool panMoved;
	private Point panStartScreen;
	private double panStartTranslateX;
	private double panStartTranslateY;
	private bool pendingFit;

	private RelationGraphNodeVm? pressedNode;
	private Point pressedNodeScreen;

	public RelationsGraphView(PostTabItem postTabItem) {
		InitializeComponent();

		viewModel = IoC.Resolve<RelationsGraphViewModel>()!;
		viewModel.LayoutReady += OnLayoutReady;
		viewModel.Initialize(postTabItem);
		DataContext = viewModel;

		Loaded += (_, _) => {
			RedrawGrid();
			if (pendingFit || viewModel.Nodes.Count > 0) {
				FitToView();
			}
		};
	}

	public int CurrentPage => 1;

	public void RefreshPosts() {
		if (viewModel.RefreshCommand.CanExecute(null)) {
			viewModel.RefreshCommand.Execute(null);
		}
	}

	public TabSessionState CaptureSessionState(PostTabItem tabItem) => new() {
		Tags = tabItem.Tags,
		CurrentPage = 1,
		Kind = (int)tabItem.Kind,
		PoolId = tabItem.PoolId,
		SetId = tabItem.SetId,
		RelationsRootPostId = tabItem.RelationsRootPostId,
	};

	public void Dispose() {
		VideoDisplayer.ReleaseIn(this);
		PostDetailView.DisposeIn(this);
		viewModel.LayoutReady -= OnLayoutReady;
		viewModel.Dispose();
	}

	private void OnLayoutReady() {
		pendingFit = true;
		if (IsLoaded && Viewport.ActualWidth > 0 && Viewport.ActualHeight > 0) {
			FitToView();
		}
	}

	private void NodeCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Left) {
			return;
		}
		if (sender is FrameworkElement { DataContext: RelationGraphNodeVm node }) {
			pressedNode = node;
			pressedNodeScreen = e.GetPosition(Viewport);
		}
	}

	private void NodeCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		RelationGraphNodeVm? node = pressedNode;
		pressedNode = null;

		// Ignore if this release finishes a pan, or the pointer dragged off the click.
		if (node == null || isPanning || panMoved) {
			return;
		}
		if ((e.GetPosition(Viewport) - pressedNodeScreen).LengthSquared > PanDragThreshold * PanDragThreshold) {
			return;
		}
		if (sender is not FrameworkElement { DataContext: RelationGraphNodeVm upNode } || upNode != node) {
			return;
		}

		viewModel.OpenNode(node);
		e.Handled = true;
	}

	private void FitView_Click(object sender, RoutedEventArgs e) => FitToView();

	private void ResetZoom_Click(object sender, RoutedEventArgs e) {
		double oldScale = WorldScale.ScaleX;
		if (oldScale <= 0) {
			oldScale = 1;
		}

		Point center = new(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2);
		double worldX = (center.X - WorldTranslate.X) / oldScale;
		double worldY = (center.Y - WorldTranslate.Y) / oldScale;
		SetTransform(1, center.X - worldX, center.Y - worldY);
		RedrawGrid();
	}

	private void Viewport_SizeChanged(object sender, SizeChangedEventArgs e) {
		RedrawGrid();
		if (pendingFit) {
			FitToView();
		}
	}

	private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e) {
		Viewport.Focus();

		double factor = e.Delta > 0 ? ZoomStep : 1 / ZoomStep;
		double oldScale = WorldScale.ScaleX;
		double newScale = Math.Clamp(oldScale * factor, MinScale, MaxScale);
		if (Math.Abs(newScale - oldScale) < 0.0001) {
			e.Handled = true;
			return;
		}

		Point mouse = e.GetPosition(Viewport);
		double worldX = (mouse.X - WorldTranslate.X) / oldScale;
		double worldY = (mouse.Y - WorldTranslate.Y) / oldScale;

		SetTransform(newScale, mouse.X - (worldX * newScale), mouse.Y - (worldY * newScale));
		RedrawGrid();
		e.Handled = true;
	}

	private void Viewport_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		Viewport.Focus();

		bool middle = e.ChangedButton == MouseButton.Middle;
		bool leftOnEmpty = e.ChangedButton == MouseButton.Left && IsEmptyViewportHit(e.OriginalSource);

		if (!middle && !leftOnEmpty) {
			return;
		}

		isPanning = true;
		panMoved = false;
		panStartScreen = e.GetPosition(Viewport);
		panStartTranslateX = WorldTranslate.X;
		panStartTranslateY = WorldTranslate.Y;
		Viewport.CaptureMouse();
		Viewport.Cursor = Cursors.SizeAll;
		e.Handled = true;
	}

	private void Viewport_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (!isPanning) {
			return;
		}

		Point current = e.GetPosition(Viewport);
		Vector delta = current - panStartScreen;
		if (!panMoved && delta.Length >= PanDragThreshold) {
			panMoved = true;
		}

		SetTranslate(panStartTranslateX + delta.X, panStartTranslateY + delta.Y);
		RedrawGrid();
		e.Handled = true;
	}

	private void Viewport_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (!isPanning) {
			return;
		}

		EndPan();
		e.Handled = true;
	}

	private void Viewport_MouseLeave(object sender, MouseEventArgs e) {
		if (isPanning && !Viewport.IsMouseCaptured) {
			EndPan();
		}
	}

	private void EndPan() {
		isPanning = false;
		// Must clear this: leaving it true permanently swallowed every later node click.
		panMoved = false;
		pressedNode = null;
		if (Viewport.IsMouseCaptured) {
			Viewport.ReleaseMouseCapture();
		}
		Viewport.Cursor = Cursors.Arrow;
	}

	/// <summary>
	/// Left-drag pans only on empty chrome (viewport / world / graph host), never on a node card.
	/// </summary>
	private bool IsEmptyViewportHit(object? source) {
		if (source is not DependencyObject current) {
			return false;
		}

		while (current != null) {
			if (current is FrameworkElement { DataContext: RelationGraphNodeVm }) {
				return false;
			}
			if (ReferenceEquals(current, Viewport)
				|| ReferenceEquals(current, World)
				|| ReferenceEquals(current, GraphHost)
				|| ReferenceEquals(current, GridCanvas)) {
				return true;
			}
			current = VisualTreeHelper.GetParent(current);
		}

		return false;
	}

	private void FitToView() {
		double graphW = viewModel.GraphWidth;
		double graphH = viewModel.GraphHeight;
		double viewW = Viewport.ActualWidth;
		double viewH = Viewport.ActualHeight;

		if (graphW <= 0 || graphH <= 0 || viewW <= 0 || viewH <= 0) {
			return;
		}

		const double padding = 48;
		double scale = Math.Min((viewW - padding) / graphW, (viewH - padding) / graphH);
		scale = Math.Clamp(scale, MinScale, MaxScale);

		double tx = (viewW - (graphW * scale)) / 2;
		double ty = (viewH - (graphH * scale)) / 2;
		SetTransform(scale, tx, ty);
		RedrawGrid();
		pendingFit = false;
	}

	private void SetTransform(double scale, double translateX, double translateY) {
		WorldScale.ScaleX = scale;
		WorldScale.ScaleY = scale;
		WorldTranslate.X = translateX;
		WorldTranslate.Y = translateY;
	}

	private void SetTranslate(double translateX, double translateY) {
		WorldTranslate.X = translateX;
		WorldTranslate.Y = translateY;
	}

	/// <summary>
	/// Lightweight tiled dot grid rendered via a frozen <see cref="DrawingBrush"/> on the viewport
	/// background — avoids allocating thousands of Ellipse UIElements on every pan/zoom frame.
	/// </summary>
	private void RedrawGrid() {
		if (Viewport == null || WorldScale == null || WorldTranslate == null) {
			return;
		}

		double scale = WorldScale.ScaleX;
		if (scale <= 0 || Viewport.ActualWidth <= 0 || Viewport.ActualHeight <= 0) {
			return;
		}

		double spacing = GridSpacing * scale;
		while (spacing < 16) {
			spacing *= 2;
		}

		Brush dotBrush = TryBrush("BorderBrush", Brushes.Gray).Clone();
		dotBrush.Opacity = 0.25;
		if (dotBrush.CanFreeze) {
			dotBrush.Freeze();
		}

		double radius = Math.Clamp(1.2, 0.8, 2.0);
		DrawingGroup group = new();
		group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, spacing, spacing))));
		group.Children.Add(new GeometryDrawing(dotBrush, null, new EllipseGeometry(new Point(radius, radius), radius, radius)));
		group.Freeze();

		DrawingBrush tileBrush = new(group) {
			TileMode = TileMode.Tile,
			ViewportUnits = BrushMappingMode.Absolute,
			ViewboxUnits = BrushMappingMode.Absolute,
			Viewbox = new Rect(0, 0, spacing, spacing),
			Viewport = new Rect(WorldTranslate.X - radius, WorldTranslate.Y - radius, spacing, spacing),
		};
		tileBrush.Freeze();
		Viewport.Background = tileBrush;
	}

	private static Brush TryBrush(string key, Brush fallback) {
		try {
			if (Application.Current?.TryFindResource(key) is Brush brush) {
				return brush;
			}
		} catch {
			// ignore
		}
		return fallback;
	}

	protected override void OnPreviewKeyDown(KeyEventArgs e) {
		base.OnPreviewKeyDown(e);
		if (e.Key == Key.Home) {
			FitToView();
			e.Handled = true;
		} else if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control) {
			ResetZoom_Click(this, new RoutedEventArgs());
			e.Handled = true;
		}
	}
}

internal class RelationsGraphViewModel : ViewModelBase, IDisposable {

	public event Action? LayoutReady;

	public RelationsGraphViewModel() {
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

	/// <summary>
	/// Visibility is driven from the view model instead of nested bindings + converters:
	/// a failed binding would leave both layers at their default Visible and the detail
	/// overlay would cover the graph.
	/// </summary>
	public Visibility GraphVisibility {
		get => GetProperty(() => GraphVisibility);
		private set => SetProperty(() => GraphVisibility, value);
	}

	public Visibility DetailVisibility {
		get => GetProperty(() => DetailVisibility);
		private set => SetProperty(() => DetailVisibility, value);
	}

	public Visibility LoadingVisibility {
		get => GetProperty(() => LoadingVisibility);
		private set => SetProperty(() => LoadingVisibility, value);
	}

	public Visibility EmptyVisibility {
		get => GetProperty(() => EmptyVisibility);
		private set => SetProperty(() => EmptyVisibility, value);
	}

	public ObservableCollection<RelationGraphNodeVm> Nodes { get; } = [];
	public ObservableCollection<RelationGraphEdgeVm> Edges { get; } = [];

	public double GraphWidth {
		get => GetProperty(() => GraphWidth);
		private set => SetProperty(() => GraphWidth, value);
	}

	public double GraphHeight {
		get => GetProperty(() => GraphHeight);
		private set => SetProperty(() => GraphHeight, value);
	}

	private CancellationTokenSource? loadCts;

	public void Initialize(PostTabItem postTabItem) {
		TabItem = postTabItem;
		HeaderTitle = postTabItem.Title;

		GraphVisibility = Visibility.Visible;
		DetailVisibility = Visibility.Collapsed;
		LoadingVisibility = Visibility.Collapsed;
		EmptyVisibility = Visibility.Collapsed;

		PostsHost = IoC.Resolve<PostsViewModel>()!;
		PostsHost.Initialize(postTabItem, autoRefresh: false, headless: true);
		PostsHost.CurrentPostChanged += OnCurrentPostChanged;

		Refresh();
	}

	public void Dispose() {
		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		ClearGraph();
		if (PostsHost != null) {
			PostsHost.CurrentPostChanged -= OnCurrentPostChanged;
			PostsHost.Dispose();
		}
	}

	private void OnCurrentPostChanged(PostsViewModel sender, E621Post? args) {
		bool hasPost = args != null;
		DetailVisibility = hasPost ? Visibility.Visible : Visibility.Collapsed;
		GraphVisibility = hasPost ? Visibility.Collapsed : Visibility.Visible;
	}

	public void OpenNode(RelationGraphNodeVm node) => PostsHost?.CurrentPost = node.Post;

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(Refresh);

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

		ClearGraph();
		TabItem.Posts.Clear();
		PostsHost?.CurrentPost = null;

		try {
			RelationTreeBuildResult result = await TabItem.Api.BuildRelationTreeAsync(seedId, token);
			token.ThrowIfCancellationRequested();

			foreach (E621Post post in result.AllPosts) {
				TabItem.Posts.Add(post);
			}
			PostsHost?.SyncVisiblePostsForHeadless();

			BuildLayout(result.Root, seedId);

			if (Nodes.Count == 0) {
				StatusText = "No related posts found.";
				EmptyVisibility = Visibility.Visible;
			} else {
				StatusText = $"{Nodes.Count} related post(s)";
				LayoutReady?.Invoke();
			}

			TabItem.LoadingStatus.Done();
		} catch (OperationCanceledException) {
			// A newer refresh owns the status from here on.
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			StatusText = ex.Message;
			EmptyVisibility = Visibility.Visible;
			TabItem.LoadingStatus.ErrorClose(ex.Message);
		} finally {
			if (!token.IsCancellationRequested) {
				LoadingVisibility = Visibility.Collapsed;
			}
		}
	}

	private const double NodeWidth = 132;
	private const double NodeHeight = 156;
	private const double HGap = 20;
	private const double VGap = 44;
	private const double Margin = 20;

	private void ClearGraph() {
		foreach (RelationGraphNodeVm node in Nodes) {
			node.Dispose();
		}

		Nodes.Clear();
		Edges.Clear();
		GraphWidth = 0;
		GraphHeight = 0;
	}

	private void BuildLayout(RelationTreeNode? root, int seedId) {
		ClearGraph();
		if (root == null) {
			return;
		}

		Dictionary<RelationTreeNode, double> widths = [];

		double Measure(RelationTreeNode node) {
			if (node.Children.Count == 0) {
				return widths[node] = NodeWidth;
			}

			double width = node.Children.Sum(Measure) + (HGap * (node.Children.Count - 1));
			return widths[node] = Math.Max(width, NodeWidth);
		}

		Measure(root);

		void Place(RelationTreeNode node, double left, double top) {
			double x = left + ((widths[node] - NodeWidth) / 2);
			Nodes.Add(new RelationGraphNodeVm(node, seedId, TabItem.ViewParameter.ModuleType) {
				X = x,
				Y = top,
			});

			double childLeft = left;
			double childTop = top + NodeHeight + VGap;

			foreach (RelationTreeNode child in node.Children) {
				double childX = childLeft + ((widths[child] - NodeWidth) / 2);
				Edges.Add(RelationGraphEdgeVm.Create(
					new Point(x + (NodeWidth / 2), top + NodeHeight),
					new Point(childX + (NodeWidth / 2), childTop)
				));

				Place(child, childLeft, childTop);
				childLeft += widths[child] + HGap;
			}
		}

		Place(root, Margin, Margin);

		GraphWidth = Nodes.Max(n => n.X + NodeWidth) + Margin;
		GraphHeight = Nodes.Max(n => n.Y + NodeHeight) + Margin;
	}
}

internal sealed class RelationGraphNodeVm : INotifyPropertyChanged, IDisposable {
	public event PropertyChangedEventHandler? PropertyChanged;
	private BitmapCacheItem? previewItem;
	private IDisposable? previewPin;
	private bool disposed;

	public RelationGraphNodeVm(RelationTreeNode node, int seedId, ModuleType moduleType) {
		Post = node.Post;
		Depth = node.Depth;
		IsSeed = node.Post.ID == seedId;
		HasParent = node.Depth > 0;
		ModuleType = moduleType;
		ApplyTagLists();
		TagListsService.Get(ModuleType).Changed += OnTagListsChanged;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		LoadPreview();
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
			ApplyPreview(sender);
		}
	}

	private void ApplyPreview(BitmapCacheItem item) {
		item.Updated -= PreviewUpdated;
		BitmapImage? bitmap = item.Image ?? item.GifImage?.GetPreviewBitmap();
		if (bitmap != null) {
			previewPin?.Dispose();
			previewPin = item.Pin();
			PreviewImage = bitmap;
		}
	}

	public E621Post Post { get; }
	public ModuleType ModuleType { get; }
	public int Depth { get; }
	public bool IsSeed { get; }
	public bool HasParent { get; }
	public ObservableCollection<HighlightBadge> HighlightBadges { get; } = [];
	public int ExtraHighlightCount { get; private set; }
	public bool HasExtraHighlights => ExtraHighlightCount > 0;
	public string ExtraHighlightToolTip { get; private set; } = string.Empty;

	private void OnTagListsChanged(object? sender, EventArgs e) => ApplyTagLists();

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) => ApplyTagLists();

	private void ApplyTagLists() {
		PostTagAppearance appearance = TagListsService.Get(ModuleType).Evaluate(Post);
		int take = Math.Min(4, appearance.Highlights.Count);
		HighlightBadges.Clear();
		for (int i = 0; i < take; i++) {
			HighlightBadges.Add(appearance.Highlights[i]);
		}

		ExtraHighlightCount = Math.Max(0, appearance.Highlights.Count - take);
		ExtraHighlightToolTip = ExtraHighlightCount > 0
			? string.Join(", ", appearance.Highlights.Skip(take).Select(h => h.Name))
			: string.Empty;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExtraHighlightCount)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasExtraHighlights)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ExtraHighlightToolTip)));
	}

	public void Dispose() {
		if (disposed) {
			return;
		}

		disposed = true;
		TagListsService.Get(ModuleType).Changed -= OnTagListsChanged;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		previewItem?.Updated -= PreviewUpdated;
		previewItem = null;
		previewPin?.Dispose();
		previewPin = null;
	}

	public double X { get; set; }
	public double Y { get; set; }

	public string Title => $"#{Post.ID}";
	public string? PreviewUrl => Post.Preview?.URL;

	public BitmapImage? PreviewImage {
		get;
		private set {
			field = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PreviewImage)));
		}
	}

	public string Badge => IsSeed
		? "current"
		: HasParent ? $"child · d{Depth}" : "root";

	public string ToolTipText => $"Post #{Post.ID} ({Post.Rating})";

	public Thickness BorderThickness => new(IsSeed ? 2 : 1);
}

internal sealed class RelationGraphEdgeVm {
	public required Geometry Data { get; init; }

	public static RelationGraphEdgeVm Create(Point from, Point to) {
		double midY = (from.Y + to.Y) / 2;

		PathFigure figure = new() { StartPoint = from };
		figure.Segments.Add(new BezierSegment(
			new Point(from.X, midY),
			new Point(to.X, midY),
			to,
			isStroked: true
		));

		PathGeometry geometry = new();
		geometry.Figures.Add(figure);
		geometry.Freeze();

		return new RelationGraphEdgeVm { Data = geometry };
	}
}
