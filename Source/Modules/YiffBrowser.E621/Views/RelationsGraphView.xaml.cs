using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class RelationsGraphView : UserControl, IPostTabContent {
	private readonly RelationsGraphViewModel viewModel;
	private readonly IThemeManager? themeManager;

	private const double MinScale = 0.15;
	private const double MaxScale = 4.0;
	private const double MaxAutoFitScale = 1.0;
	private const double ZoomStep = 1.12;
	private const double GridSpacing = 48;
	private const double GridDotRadius = 1.2;
	private const double PanDragThreshold = 3;
	private const double TouchTapDragThreshold = 10.0;
	private const double SmoothPanDecayRate = 20.0;
	private const double SmoothPanSnapEpsilon = 0.5;

	private bool isPanning;
	private bool panMoved;
	private Point panStartScreen;
	private double panStartTranslateX;
	private double panStartTranslateY;
	private bool pendingFit;

	private bool smoothPanActive;
	private double smoothTargetX;
	private double smoothTargetY;
	private long smoothLastTimestamp;

	private RelationGraphNodeViewModel? pressedNode;
	private Point pressedNodeScreen;
	private RelationGraphNodeViewModel? middlePressedNode;

	private readonly HashSet<int> activeTouchIds = [];
	private RelationGraphNodeViewModel? touchPressedNode;
	private long touchDownTimestamp;
	private bool touchExceededTap;
	private bool touchHadMultiContact;

	private double cachedGridSpacing = -1;
	private bool? cachedIsDarkTheme;
	private DrawingGroup? cachedGridGroup;
	private DrawingBrush? cachedTileBrush;

	internal RelationsGraphViewModel ViewModel => viewModel;
	internal FrameworkElement ViewportElement => Viewport;

	public RelationsGraphView(PostTabItem postTabItem) {
		InitializeComponent();

		themeManager = IoC.Resolve<IThemeManager>();
		if (themeManager != null) {
			themeManager.ThemeChanged += OnThemeChanged;
		}

		viewModel = IoC.Resolve<RelationsGraphViewModel>()!;
		viewModel.LayoutReady += OnLayoutReady;
		viewModel.ReturnedFromDetail += OnReturnedFromDetail;
		viewModel.Initialize(postTabItem);
		DataContext = viewModel;

		Loaded += (_, _) => {
			RedrawGrid(forceRebuildBrush: true);
			if (pendingFit || viewModel.Nodes.Count > 0) {
				FitToView();
			}
		};
		Unloaded += (_, _) => CancelSmoothPan();
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is false) {
				CancelSmoothPan();
			}
		};
	}

	public int CurrentPage => 1;

	public void RefreshPosts() {
		if (viewModel.RefreshCommand.CanExecute(null)) {
			viewModel.RefreshCommand.Execute(null);
		}
	}

	public TabSessionState CaptureSessionState(PostTabItem tabItem) {
		TabSessionState state = new() {
			Tags = tabItem.Tags,
			CurrentPage = 1,
			Kind = (int)tabItem.Kind,
			PoolId = tabItem.PoolId,
			SetId = tabItem.SetId,
			RelationsRootPostId = tabItem.RelationsRootPostId,
			RelationsLayout = (int)viewModel.Orientation,
			GroupId = tabItem.Group?.Id,
		};
		if (!viewModel.HasCompletedInitialLoad && tabItem.RestoredSession is { } pending) {
			state.RelationsLayout = pending.RelationsLayout;
			state.OpenPostDetail = pending.OpenPostDetail;
			return state;
		}
		state.OpenPostDetail = viewModel.PostsHost?.CaptureOpenDetailSessionState(this);
		return state;
	}

	public void Dispose() {
		CancelSmoothPan();
		if (themeManager != null) {
			themeManager.ThemeChanged -= OnThemeChanged;
		}
		VideoDisplayer.ReleaseIn(this);
		PostDetailView.DisposeIn(this);
		viewModel.LayoutReady -= OnLayoutReady;
		viewModel.ReturnedFromDetail -= OnReturnedFromDetail;
		viewModel.Dispose();
	}

	private void OnThemeChanged(IThemeManager sender, ThemeChangedEventArgs args) {
		void Refresh() {
			cachedGridGroup = null;
			cachedTileBrush = null;
			RedrawGrid(forceRebuildBrush: true);
		}

		if (Dispatcher.CheckAccess()) {
			Refresh();
		} else {
			_ = Dispatcher.BeginInvoke(Refresh);
		}
	}

	private void OnLayoutReady() {
		pendingFit = true;
		if (IsLoaded && Viewport.ActualWidth > 0 && Viewport.ActualHeight > 0) {
			FitToView();
		}
	}

	private void OnReturnedFromDetail(RelationGraphNodeViewModel? node) {
		_ = Dispatcher.BeginInvoke(() => {
			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(this),
				reclaimFromOwnedWindow: true);
			if (node != null) {
				EnsureNodeInView(node);
			}
			FocusCanvas();
		}, DispatcherPriority.Loaded);
		_ = Dispatcher.BeginInvoke(() => {
			if (viewModel.HasOpenDetail
				|| !IsVisible
				|| ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
				|| LeftHandNavigationHelper.FindOpenContextMenu() != null) {
				return;
			}
			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(this),
				reclaimFromOwnedWindow: true);
			FocusCanvas();
		}, DispatcherPriority.Input);
	}

	private void NodeCard_MouseEnter(object sender, MouseEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationGraphNodeViewModel node }) {
			viewModel.HoveredNode = node;
		}
	}

	private void NodeCard_MouseLeave(object sender, MouseEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationGraphNodeViewModel node } && ReferenceEquals(viewModel.HoveredNode, node)) {
			viewModel.HoveredNode = null;
		}
	}

	private void NodeCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Left || e.StylusDevice != null) {
			return;
		}
		if (sender is FrameworkElement { DataContext: RelationGraphNodeViewModel node }) {
			pressedNode = node;
			pressedNodeScreen = e.GetPosition(Viewport);
		}
	}

	private void NodeCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (e.StylusDevice != null) {
			return;
		}
		RelationGraphNodeViewModel? node = pressedNode;
		pressedNode = null;

		if (node == null || isPanning || panMoved) {
			return;
		}
		if ((e.GetPosition(Viewport) - pressedNodeScreen).LengthSquared > PanDragThreshold * PanDragThreshold) {
			return;
		}
		if (sender is not FrameworkElement { DataContext: RelationGraphNodeViewModel upNode } || !ReferenceEquals(upNode, node)) {
			return;
		}

		viewModel.OpenNode(node);
		e.Handled = true;
	}

	private void NodeCard_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (sender is not FrameworkElement { DataContext: RelationGraphNodeViewModel node } el) {
			return;
		}
		if (isPanning && panMoved) {
			return;
		}

		OpenNodeContextMenu(node, el, fromKeyboard: false);
		e.Handled = true;
	}

	private void FitView_Click(object sender, RoutedEventArgs e) => FitToView();

	private void ResetZoom_Click(object sender, RoutedEventArgs e) {
		CancelSmoothPan();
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
		FocusCanvas();

		double factor = e.Delta > 0 ? ZoomStep : 1 / ZoomStep;
		Point anchor = e.GetPosition(Viewport);
		ZoomAround(anchor, factor);
		e.Handled = true;
	}

	private void Viewport_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		FocusCanvas();

		if (e.ChangedButton == MouseButton.Middle) {
			CancelSmoothPan();
			middlePressedNode = FindHitNode(e.OriginalSource);
			isPanning = true;
			panMoved = false;
			panStartScreen = e.GetPosition(Viewport);
			panStartTranslateX = WorldTranslate.X;
			panStartTranslateY = WorldTranslate.Y;
			Viewport.CaptureMouse();
			e.Handled = true;
			return;
		}

		if (e.ChangedButton == MouseButton.Left && e.StylusDevice == null && IsEmptyViewportHit(e.OriginalSource)) {
			CancelSmoothPan();
			middlePressedNode = null;
			isPanning = true;
			panMoved = false;
			panStartScreen = e.GetPosition(Viewport);
			panStartTranslateX = WorldTranslate.X;
			panStartTranslateY = WorldTranslate.Y;
			Viewport.CaptureMouse();
			Viewport.Cursor = Cursors.SizeAll;
			e.Handled = true;
		}
	}

	private void Viewport_PreviewTouchDown(object sender, TouchEventArgs e) {
		FocusCanvas();
		activeTouchIds.Add(e.TouchDevice.Id);
		if (activeTouchIds.Count == 1) {
			touchPressedNode = FindHitNode(e.OriginalSource);
			touchDownTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
			touchExceededTap = false;
			touchHadMultiContact = false;
		} else {
			touchHadMultiContact = true;
		}
	}

	private void Viewport_PreviewTouchUp(object sender, TouchEventArgs e) => activeTouchIds.Remove(e.TouchDevice.Id);

	private void Viewport_LostTouchCapture(object sender, TouchEventArgs e) => activeTouchIds.Remove(e.TouchDevice.Id);

	private void Viewport_ManipulationStarting(object sender, ManipulationStartingEventArgs e) {
		CancelSmoothPan();
		FocusCanvas();
		e.ManipulationContainer = Viewport;
		e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
		e.Handled = true;
	}

	private void Viewport_ManipulationDelta(object sender, ManipulationDeltaEventArgs e) {
		ApplyViewportManipulation(e.ManipulationOrigin, e.DeltaManipulation.Scale, e.DeltaManipulation.Translation);
		if (e.CumulativeManipulation.Translation.Length > TouchTapDragThreshold
			|| Math.Abs(e.CumulativeManipulation.Scale.X - 1.0) > 0.04
			|| Math.Abs(e.CumulativeManipulation.Scale.Y - 1.0) > 0.04) {
			touchExceededTap = true;
		}
		e.Handled = true;
	}

	private void Viewport_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e) {
		RelationGraphNodeViewModel? tappedNode = touchPressedNode;
		bool canTap = tappedNode != null
			&& !touchExceededTap
			&& !touchHadMultiContact
			&& System.Diagnostics.Stopwatch.GetElapsedTime(touchDownTimestamp).TotalMilliseconds < 500;

		ResetTouchState();

		if (canTap && tappedNode != null) {
			viewModel.OpenNode(tappedNode);
		}
	}

	private void ResetTouchState() {
		activeTouchIds.Clear();
		touchPressedNode = null;
		touchExceededTap = false;
		touchHadMultiContact = false;
		touchDownTimestamp = 0;
	}

	internal void ApplyViewportManipulation(Point origin, Vector scale, Vector translation) {
		double scaleFactor = (scale.X + scale.Y) / 2.0;
		if (double.IsFinite(scaleFactor) && scaleFactor > 0.01 && Math.Abs(scaleFactor - 1.0) > 1e-4) {
			ZoomAround(origin, scaleFactor);
		}
		if (translation.LengthSquared > 1e-4) {
			SetTranslate(WorldTranslate.X + translation.X, WorldTranslate.Y + translation.Y);
			RedrawGrid();
		}
	}

	private void Viewport_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (!isPanning) {
			return;
		}

		Point current = e.GetPosition(Viewport);
		Vector delta = current - panStartScreen;
		if (!panMoved && delta.Length >= PanDragThreshold) {
			panMoved = true;
			Viewport.Cursor = Cursors.SizeAll;
		}

		if (panMoved) {
			SetTranslate(panStartTranslateX + delta.X, panStartTranslateY + delta.Y);
			RedrawGrid();
		}
		e.Handled = true;
	}

	private void Viewport_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (!isPanning) {
			return;
		}

		RelationGraphNodeViewModel? clickedMiddleNode = middlePressedNode;
		bool moved = panMoved;
		EndPan();

		if (e.ChangedButton == MouseButton.Middle && !moved && clickedMiddleNode != null) {
			RelationGraphNodeViewModel? upNode = FindHitNode(e.OriginalSource);
			if (ReferenceEquals(upNode, clickedMiddleNode)) {
				viewModel.OpenNodeInNewTab(clickedMiddleNode.Post, activate: false);
			}
		}

		e.Handled = true;
	}

	private void Viewport_MouseLeave(object sender, MouseEventArgs e) {
		if (isPanning && !Viewport.IsMouseCaptured) {
			EndPan();
		}
	}

	private void EndPan() {
		isPanning = false;
		panMoved = false;
		pressedNode = null;
		middlePressedNode = null;
		if (Viewport.IsMouseCaptured) {
			Viewport.ReleaseMouseCapture();
		}
		Viewport.Cursor = Cursors.Arrow;
	}

	private static RelationGraphNodeViewModel? FindHitNode(object? source) {
		DependencyObject? current = source as DependencyObject;
		while (current != null) {
			if (current is FrameworkElement { DataContext: RelationGraphNodeViewModel node }) {
				return node;
			}
			current = ViewHelper.GetParent(current);
		}
		return null;
	}

	/// <summary>
	/// Left-drag pans only on empty chrome (viewport / world / graph host), never on a node card.
	/// </summary>
	private bool IsEmptyViewportHit(object? source) {
		DependencyObject? current = source as DependencyObject;
		while (current != null) {
			if (current is FrameworkElement { DataContext: RelationGraphNodeViewModel }) {
				return false;
			}
			if (ReferenceEquals(current, Viewport)
				|| ReferenceEquals(current, World)
				|| ReferenceEquals(current, GraphHost)) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}

		return false;
	}

	private void ZoomAround(Point viewportAnchor, double factor) {
		CancelSmoothPan();
		double oldScale = WorldScale.ScaleX;
		if (oldScale <= 0) {
			oldScale = 1;
		}
		double newScale = Math.Clamp(oldScale * factor, MinScale, MaxScale);
		if (Math.Abs(newScale - oldScale) < 0.0001) {
			return;
		}

		double worldX = (viewportAnchor.X - WorldTranslate.X) / oldScale;
		double worldY = (viewportAnchor.Y - WorldTranslate.Y) / oldScale;
		SetTransform(newScale, viewportAnchor.X - (worldX * newScale), viewportAnchor.Y - (worldY * newScale));
		RedrawGrid();
	}

	private void FitToView() {
		CancelSmoothPan();
		double graphW = viewModel.GraphWidth;
		double graphH = viewModel.GraphHeight;
		double viewW = Viewport.ActualWidth;
		double viewH = Viewport.ActualHeight;

		if (graphW <= 0 || graphH <= 0 || viewW <= 0 || viewH <= 0) {
			return;
		}

		const double padding = 48;
		double scale = Math.Min((viewW - padding) / graphW, (viewH - padding) / graphH);
		scale = Math.Clamp(scale, MinScale, MaxAutoFitScale);

		double tx = (viewW - (graphW * scale)) / 2;
		double ty = (viewH - (graphH * scale)) / 2;
		SetTransform(scale, tx, ty);
		RedrawGrid();
		pendingFit = false;
	}

	private void EnsureNodeInView(RelationGraphNodeViewModel node) {
		double viewW = Viewport.ActualWidth;
		double viewH = Viewport.ActualHeight;
		double scale = WorldScale.ScaleX;
		if (viewW <= 0 || viewH <= 0 || scale <= 0) {
			return;
		}

		const double edgeMargin = 32;
		double baseTx = smoothPanActive ? smoothTargetX : WorldTranslate.X;
		double baseTy = smoothPanActive ? smoothTargetY : WorldTranslate.Y;
		double left = (node.X * scale) + baseTx;
		double top = (node.Y * scale) + baseTy;
		double right = ((node.X + RelationGraphLayoutEngine.NodeWidth) * scale) + baseTx;
		double bottom = ((node.Y + RelationGraphLayoutEngine.NodeHeight) * scale) + baseTy;

		double dx = 0;
		double dy = 0;

		if (right - left > viewW - (edgeMargin * 2)) {
			dx = (viewW / 2) - ((left + right) / 2);
		} else if (left < edgeMargin) {
			dx = edgeMargin - left;
		} else if (right > viewW - edgeMargin) {
			dx = (viewW - edgeMargin) - right;
		}

		if (bottom - top > viewH - (edgeMargin * 2)) {
			dy = (viewH / 2) - ((top + bottom) / 2);
		} else if (top < edgeMargin) {
			dy = edgeMargin - top;
		} else if (bottom > viewH - edgeMargin) {
			dy = (viewH - edgeMargin) - bottom;
		}

		if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5) {
			SmoothTranslateTo(baseTx + dx, baseTy + dy);
		}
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
	/// Lightweight tiled dot grid reusing a cached frozen <see cref="DrawingGroup"/>; pure panning
	/// only updates <see cref="DrawingBrush.Viewport"/> without reallocating geometries or brushes.
	/// </summary>
	private void RedrawGrid(bool forceRebuildBrush = false) {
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

		bool isDark = themeManager?.IsDarkTheme() ?? true;
		bool needsRebuild = forceRebuildBrush
			|| cachedGridGroup == null
			|| cachedTileBrush == null
			|| cachedIsDarkTheme != isDark
			|| Math.Abs(spacing - cachedGridSpacing) > 0.05;

		if (needsRebuild) {
			Brush dotBrush = TryBrush("BorderBrush", Brushes.Gray).Clone();
			dotBrush.Opacity = 0.25;
			if (dotBrush.CanFreeze) {
				dotBrush.Freeze();
			}

			DrawingGroup group = new();
			group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, spacing, spacing))));
			group.Children.Add(new GeometryDrawing(dotBrush, null, new EllipseGeometry(new Point(GridDotRadius, GridDotRadius), GridDotRadius, GridDotRadius)));
			group.Freeze();

			cachedGridGroup = group;
			cachedGridSpacing = spacing;
			cachedIsDarkTheme = isDark;
			cachedTileBrush = new DrawingBrush(group) {
				TileMode = TileMode.Tile,
				ViewportUnits = BrushMappingMode.Absolute,
				ViewboxUnits = BrushMappingMode.Absolute,
				Viewbox = new Rect(0, 0, spacing, spacing),
				Viewport = new Rect(WorldTranslate.X - GridDotRadius, WorldTranslate.Y - GridDotRadius, spacing, spacing),
			};
			Viewport.Background = cachedTileBrush;
		} else {
			cachedTileBrush!.Viewport = new Rect(WorldTranslate.X - GridDotRadius, WorldTranslate.Y - GridDotRadius, spacing, spacing);
			if (!ReferenceEquals(Viewport.Background, cachedTileBrush)) {
				Viewport.Background = cachedTileBrush;
			}
		}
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

	private FrameworkElement? FindNodeElement(RelationGraphNodeViewModel node) {
		if (NodesItemsControl.ItemContainerGenerator.ContainerFromItem(node) is ContentPresenter presenter) {
			if (VisualTreeHelper.GetChildrenCount(presenter) > 0 && VisualTreeHelper.GetChild(presenter, 0) is FrameworkElement el) {
				return el;
			}
			return presenter;
		}
		return null;
	}

	private void OpenNodeContextMenu(RelationGraphNodeViewModel node, FrameworkElement? anchor, bool fromKeyboard) {
		viewModel.FocusedNode = node;

		ContextMenu menu = new();
		if (Application.Current?.TryFindResource("ContextMenu.Custom") is Style customStyle) {
			menu.Style = customStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		MenuItem openItem = CreateMenuItem(loc.GetString(LocKeys.Common_Open), IconNameEnum.Open_Regular, ShortcutActions.NavConfirm);
		openItem.Click += (_, _) => viewModel.OpenNode(node);
		menu.Items.Add(openItem);

		MenuItem openNewTab = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_OpenInNewTab), IconNameEnum.TabAdd_Regular);
		openNewTab.IsEnabled = !node.Post.HasNoValidURLs();
		openNewTab.Click += (_, _) => viewModel.OpenNodeInNewTab(node.Post, activate: true);
		menu.Items.Add(openNewTab);

		MenuItem openBgTab = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_OpenInBackgroundTab), IconNameEnum.TabAdd_Regular);
		openBgTab.IsEnabled = !node.Post.HasNoValidURLs();
		openBgTab.Click += (_, _) => viewModel.OpenNodeInNewTab(node.Post, activate: false);
		menu.Items.Add(openBgTab);

		MenuItem openBrowser = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_OpenInBrowser), IconNameEnum.Globe_Regular, ShortcutActions.RelationsOpenInBrowser);
		openBrowser.Click += (_, _) => viewModel.OpenPostInBrowser(node.Post);
		menu.Items.Add(openBrowser);

		menu.Items.Add(new Separator());

		MenuItem addToCollection = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_AddToCollection), IconNameEnum.Bookmark_Regular);
		PopulateAddToCollectionSubmenu(addToCollection, node.Post);
		menu.Items.Add(addToCollection);

		menu.Items.Add(new Separator());

		MenuItem downloadItem = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_QuickDownload), IconNameEnum.ArrowDownload_Regular, ShortcutActions.RelationsDownloadFocused);
		downloadItem.IsEnabled = node.CanDownload;
		downloadItem.Click += (_, _) => viewModel.DownloadPost(node.Post);
		menu.Items.Add(downloadItem);

		menu.Items.Add(new Separator());

		MenuItem copyImage = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_CopyImage), IconNameEnum.Image_Regular, ShortcutActions.RelationsCopyImage);
		copyImage.IsEnabled = !node.Post.HasNoValidURLs();
		copyImage.Click += async (_, _) => await viewModel.CopyPostImageAsync(node.Post);
		menu.Items.Add(copyImage);

		MenuItem copyId = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_CopyPostId), IconNameEnum.Copy_Regular);
		copyId.Click += (_, _) => viewModel.CopyPostId(node.Post);
		menu.Items.Add(copyId);

		MenuItem copyLink = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_CopyPostLink), IconNameEnum.Link_Regular, ShortcutActions.RelationsCopyLink);
		copyLink.Click += (_, _) => viewModel.CopyPostLink(node.Post);
		menu.Items.Add(copyLink);

		if (TagListsService.Get(viewModel.ModuleType).Evaluate(node.Post).IsBlacklisted) {
			menu.Items.Add(new Separator());
			bool revealed = node.IsBlacklistedRevealed;
			MenuItem toggleReveal = CreateMenuItem(
				loc.GetString(revealed ? LocKeys.E621_RelationsGraph_HideBlacklistedPreview : LocKeys.E621_RelationsGraph_RevealBlacklistedPreview),
				revealed ? IconNameEnum.Block : IconNameEnum.EyeOpen
			);
			toggleReveal.Click += (_, _) => node.IsBlacklistedRevealed = !node.IsBlacklistedRevealed;
			menu.Items.Add(toggleReveal);
		}

		if (viewModel.TabItem?.ParentViewModel is { } mainVm) {
			menu.Items.Add(new Separator());
			bool immersive = mainVm.IsImmersiveFullScreen;
			MenuItem immersiveItem = CreateMenuItem(
				loc.GetString(immersive ? LocKeys.E621_Main_ExitImmersiveFullscreen : LocKeys.E621_Main_ImmersiveFullscreenMenu),
				immersive ? IconNameEnum.FullScreenMinimize_Regular : IconNameEnum.FullScreenMaximize_Regular,
				ShortcutActions.GlobalToggleImmersiveFullscreen
			);
			immersiveItem.Click += (_, _) => mainVm.ToggleImmersiveFullscreen();
			menu.Items.Add(immersiveItem);
		}

		if (fromKeyboard && anchor != null) {
			menu.PlacementTarget = anchor;
			menu.Placement = PlacementMode.Bottom;
		} else {
			menu.Placement = PlacementMode.MousePoint;
		}
		menu.IsOpen = true;
	}

	private void PopulateAddToCollectionSubmenu(MenuItem addMenu, E621Post post) {
		LocalizationService loc = LocalizationService.Instance;
		addMenu.Items.Clear();
		LocalCollectionService service = LocalCollectionService.Get(viewModel.ModuleType);
		IReadOnlyList<LocalCollection> collections = service.GetAll();

		if (collections.Count == 0) {
			addMenu.Items.Add(new MenuItem {
				Header = loc.GetString(LocKeys.E621_Posts_NoCollectionsYet),
				IsEnabled = false,
			});
		} else {
			foreach (LocalCollection col in collections) {
				bool present = col.PostIds.Contains(post.ID);
				MenuItem item = CreateMenuItem(
					$"{col.Name} ({col.PostCount})",
					present ? IconNameEnum.Checkmark_Regular : IconNameEnum.Bookmark_Regular
				);
				string colId = col.Id;
				item.Click += (_, _) => viewModel.PostsHost?.AddPostsToCollection([post], colId);
				addMenu.Items.Add(item);
			}
		}

		addMenu.Items.Add(new Separator());
		MenuItem createNew = CreateMenuItem(loc.GetString(LocKeys.E621_Posts_NewCollectionEllipsis), IconNameEnum.Add_Regular);
		createNew.Click += (_, _) => {
			string? name = LocalCollectionDialogs.PromptName(Window.GetWindow(this), loc.GetString(LocKeys.E621_Collections_NewCollectionTitle), string.Empty);
			if (!string.IsNullOrWhiteSpace(name)) {
				viewModel.PostsHost?.CreateCollectionWithPosts([post], name);
			}
		};
		addMenu.Items.Add(createNew);
	}

	private static MenuItem CreateMenuItem(string header, IconNameEnum icon, string? actionId = null) {
		MenuItem item = new() { Header = header };
		IconExtension.SetIcon(item, icon);
		if (!string.IsNullOrEmpty(actionId)) {
			ShortcutUI.SetActionId(item, actionId);
		}
		return item;
	}

	internal void FocusCanvas() {
		InputMethod.SetIsInputMethodEnabled(Viewport, false);
		Viewport.Focusable = true;
		Viewport.Focus();
		Keyboard.Focus(Viewport);
	}

	internal bool MoveKeyboardCursor(NavDirection direction) {
		if (viewModel.Nodes.Count == 0) {
			return false;
		}
		viewModel.MoveFocus(direction);
		if (viewModel.FocusedNode is { } focused) {
			EnsureNodeInView(focused);
		}
		FocusCanvas();
		return true;
	}

	internal bool OpenFocusedNode() {
		if (viewModel.Nodes.Count == 0) {
			return false;
		}
		viewModel.OpenFocusedNode();
		return true;
	}

	internal bool OpenFocusedNodeContextMenu() {
		if (viewModel.Nodes.Count == 0) {
			return false;
		}
		if (viewModel.FocusedNode == null) {
			viewModel.FocusedNode = viewModel.Nodes.FirstOrDefault(n => n.IsSeed) ?? viewModel.Nodes[0];
		}
		if (viewModel.FocusedNode is not { } node) {
			return false;
		}
		EnsureNodeInView(node);
		OpenNodeContextMenu(node, FindNodeElement(node), fromKeyboard: true);
		return true;
	}

	internal void PanByKeyboard(double dx, double dy) {
		double baseX = smoothPanActive ? smoothTargetX : WorldTranslate.X;
		double baseY = smoothPanActive ? smoothTargetY : WorldTranslate.Y;
		SmoothTranslateTo(baseX + dx, baseY + dy);
	}

	private void SmoothTranslateTo(double targetX, double targetY) {
		if (!LeftHandNavigationHelper.CanAnimateElement(this)
			|| (Math.Abs(targetX - WorldTranslate.X) <= SmoothPanSnapEpsilon
				&& Math.Abs(targetY - WorldTranslate.Y) <= SmoothPanSnapEpsilon)) {
			CancelSmoothPan();
			SetTranslate(targetX, targetY);
			RedrawGrid();
			return;
		}

		smoothTargetX = targetX;
		smoothTargetY = targetY;
		if (!smoothPanActive) {
			smoothPanActive = true;
			smoothLastTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
			CompositionTarget.Rendering += OnSmoothPanRendering;
		}
	}

	private void OnSmoothPanRendering(object? sender, EventArgs e) {
		if (!smoothPanActive) {
			return;
		}

		if (!LeftHandNavigationHelper.CanAnimateElement(this)) {
			CancelSmoothPan();
			return;
		}

		long now = System.Diagnostics.Stopwatch.GetTimestamp();
		double dt = Math.Clamp((now - smoothLastTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency, 0.001, 0.05);
		smoothLastTimestamp = now;

		double remX = smoothTargetX - WorldTranslate.X;
		double remY = smoothTargetY - WorldTranslate.Y;
		if (Math.Abs(remX) <= SmoothPanSnapEpsilon && Math.Abs(remY) <= SmoothPanSnapEpsilon) {
			SetTranslate(smoothTargetX, smoothTargetY);
			RedrawGrid();
			CancelSmoothPan();
			return;
		}

		double factor = 1.0 - Math.Exp(-SmoothPanDecayRate * dt);
		double nextX = WorldTranslate.X + (remX * factor);
		double nextY = WorldTranslate.Y + (remY * factor);
		if (Math.Abs(smoothTargetX - nextX) <= SmoothPanSnapEpsilon
			&& Math.Abs(smoothTargetY - nextY) <= SmoothPanSnapEpsilon) {
			SetTranslate(smoothTargetX, smoothTargetY);
			RedrawGrid();
			CancelSmoothPan();
		} else {
			SetTranslate(nextX, nextY);
			RedrawGrid();
		}
	}

	private void CancelSmoothPan() {
		if (smoothPanActive) {
			smoothPanActive = false;
			CompositionTarget.Rendering -= OnSmoothPanRendering;
		}
	}

	internal void ZoomFromShortcut(int stepDelta) {
		double factor = stepDelta > 0 ? ZoomStep : 1 / ZoomStep;
		Point center = new(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2);
		ZoomAround(center, factor);
	}

	internal void FitToViewFromShortcut() => FitToView();

	internal void ResetZoomFromShortcut() => ResetZoom_Click(this, new RoutedEventArgs());
}
