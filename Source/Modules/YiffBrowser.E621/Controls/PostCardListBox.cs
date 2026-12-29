using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.E621.Controls;

public class PostCardListBox : VariableSizedWrapGridView {

	public bool AllowSelection {
		get => (bool)GetValue(AllowSelectionProperty);
		set => SetValue(AllowSelectionProperty, value);
	}

	public static readonly DependencyProperty AllowSelectionProperty = DependencyProperty.Register(
		nameof(AllowSelection),
		typeof(bool),
		typeof(PostCardListBox),
		new PropertyMetadata(false)
	);

	private ScrollViewer? scrollViewer;
	private VariableSizedWrapGrid? masonryPanel;
	private int keyboardCursorIndex = -1;
	private PostCardListBoxItem? activeCursorContainer;
	private bool pendingFocusOnContainerGenerated;
	private bool refreshVisibilityScheduled;
	private bool trailingScrollRefreshScheduled;
	private bool postLayoutRefreshArmed;
	private double lastEvaluatedScrollOffset = double.NaN;
	private double lastEvaluatedViewportHeight = double.NaN;

	public ScrollViewer? ScrollViewer => scrollViewer;
	public int KeyboardCursorIndex => keyboardCursorIndex;
	public event EventHandler? NearBottomScrolled;

	public PostCardListBox() {
		InputMethod.SetIsInputMethodEnabled(this, false);
		IsTextSearchEnabled = false;
		SizeChanged += (_, _) => {
			ArmPostLayoutViewportRefresh();
			ScheduleRefreshDownloadVisibility();
		};
		Loaded += (_, _) => {
			ArmPostLayoutViewportRefresh();
			ScheduleRefreshDownloadVisibility();
		};
		Unloaded += (_, _) => {
			DisarmPostLayoutViewportRefresh();
			LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
		};
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				ArmPostLayoutViewportRefresh();
				ScheduleRefreshDownloadVisibility();
			} else {
				DisarmPostLayoutViewportRefresh();
				LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
			}
		};
		ItemContainerGenerator.StatusChanged += (_, _) => {
			if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) {
				TrySyncDeferredCursorContainer();
				ArmPostLayoutViewportRefresh();
				ScheduleRefreshDownloadVisibility();
			}
		};
	}

	private void ArmPostLayoutViewportRefresh() {
		if (postLayoutRefreshArmed) {
			return;
		}
		postLayoutRefreshArmed = true;
		LayoutUpdated += OnPostLayoutViewportRefresh;
	}

	private void DisarmPostLayoutViewportRefresh() {
		if (!postLayoutRefreshArmed) {
			return;
		}
		postLayoutRefreshArmed = false;
		LayoutUpdated -= OnPostLayoutViewportRefresh;
	}

	private void OnPostLayoutViewportRefresh(object? sender, EventArgs e) {
		DisarmPostLayoutViewportRefresh();
		RefreshDownloadVisibility();
	}

	internal bool ShouldSuppressItemBringIntoView() => true;

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		if (scrollViewer != null) {
			LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
			scrollViewer.ScrollChanged -= ScrollViewer_ScrollChanged;
		}

		masonryPanel = null;
		scrollViewer = GetTemplateChild("PART_ScrollViewer") as ScrollViewer;
		scrollViewer?.ScrollChanged += ScrollViewer_ScrollChanged;
		ArmPostLayoutViewportRefresh();
		ScheduleRefreshDownloadVisibility();
	}

	protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
		base.OnItemsChanged(e);
		lastEvaluatedScrollOffset = double.NaN;
		if (Items.Count == 0) {
			ClearKeyboardCursor();
		} else if (keyboardCursorIndex >= Items.Count) {
			SetKeyboardCursorIndex(Items.Count - 1, bringIntoView: false, focusContainer: false);
		}
		ArmPostLayoutViewportRefresh();
		ScheduleRefreshDownloadVisibility();
	}

	private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		bool geometryChanged = e.ViewportHeightChange != 0
			|| e.ViewportWidthChange != 0
			|| e.ExtentHeightChange != 0
			|| double.IsNaN(lastEvaluatedScrollOffset)
			|| double.IsNaN(lastEvaluatedViewportHeight);
		double deltaY = double.IsNaN(lastEvaluatedScrollOffset)
			? double.MaxValue
			: Math.Abs(e.VerticalOffset - lastEvaluatedScrollOffset);

		if (geometryChanged || deltaY >= 36.0) {
			RefreshDownloadVisibility();
		} else if (!trailingScrollRefreshScheduled) {
			trailingScrollRefreshScheduled = true;
			_ = Dispatcher.BeginInvoke(() => {
				trailingScrollRefreshScheduled = false;
				RefreshDownloadVisibility();
			}, DispatcherPriority.Background);
		}

		if (e.VerticalChange > 0 && e.ExtentHeight > 0) {
			const double threshold = 320.0;
			if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - threshold) {
				NearBottomScrolled?.Invoke(this, EventArgs.Empty);
			}
		}
	}

	internal void ScheduleRefreshDownloadVisibility() {
		if (refreshVisibilityScheduled) {
			return;
		}
		refreshVisibilityScheduled = true;
		_ = Dispatcher.BeginInvoke(() => {
			refreshVisibilityScheduled = false;
			RefreshDownloadVisibility();
		}, DispatcherPriority.Loaded);
	}

	public void ClearKeyboardCursor() {
		pendingFocusOnContainerGenerated = false;
		if (activeCursorContainer != null) {
			activeCursorContainer.IsKeyboardCursor = false;
			activeCursorContainer = null;
		}
		keyboardCursorIndex = -1;
	}

	public bool EnsureKeyboardCursor(bool bringIntoView = true, bool focusContainer = true, bool smoothScroll = true) {
		if (Items.Count == 0) {
			ClearKeyboardCursor();
			return false;
		}

		if (keyboardCursorIndex >= 0 && keyboardCursorIndex < Items.Count) {
			SetKeyboardCursorIndex(keyboardCursorIndex, bringIntoView, focusContainer, smoothScroll);
			return true;
		}

		int firstVisible = FindFirstVisibleItemIndex();
		SetKeyboardCursorIndex(firstVisible >= 0 ? firstVisible : 0, bringIntoView, focusContainer, smoothScroll);
		return true;
	}

	public bool MoveKeyboardCursor(NavDirection direction) {
		if (Items.Count == 0) {
			return false;
		}

		if (keyboardCursorIndex < 0 || keyboardCursorIndex >= Items.Count) {
			int firstVisible = FindFirstVisibleItemIndex();
			SetKeyboardCursorIndex(firstVisible >= 0 ? firstVisible : 0, bringIntoView: true, focusContainer: true);
			return true;
		}

		if (TryGetMasonryRects(out _, out IReadOnlyList<Rect> panelRects, out _)) {
			if (keyboardCursorIndex >= 0 && keyboardCursorIndex < panelRects.Count) {
				int nextIndex = LeftHandNavigationHelper.FindSpatialNeighbor(panelRects, keyboardCursorIndex, direction);
				if (nextIndex >= 0 && nextIndex < Items.Count) {
					SetKeyboardCursorIndex(nextIndex, bringIntoView: true, focusContainer: true);
					return true;
				}
				return false;
			}
		}

		List<Rect> bounds = [];
		List<int> indexMap = [];
		int currentMapped = -1;

		for (int i = 0; i < Items.Count; i++) {
			if (ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container
				|| !container.IsVisible
				|| container.ActualWidth < 1
				|| container.ActualHeight < 1) {
				continue;
			}

			try {
				Visual reference = (Visual?)scrollViewer ?? this;
				GeneralTransform transform = container.TransformToAncestor(reference);
				Rect rect = transform.TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
				if (scrollViewer != null) {
					rect.Offset(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);
				}
				if (i == keyboardCursorIndex) {
					currentMapped = bounds.Count;
				}
				bounds.Add(rect);
				indexMap.Add(i);
			} catch (InvalidOperationException) {
				// Container not yet connected to visual tree.
			}
		}

		if (bounds.Count == 0) {
			return false;
		}

		int nextMapped = LeftHandNavigationHelper.FindSpatialNeighbor(bounds, currentMapped, direction);
		if (nextMapped < 0 || nextMapped >= indexMap.Count) {
			return false;
		}

		SetKeyboardCursorIndex(indexMap[nextMapped], bringIntoView: true, focusContainer: true);
		return true;
	}

	public void SetKeyboardCursorToItem(object? item, bool bringIntoView = true, bool focusContainer = true, bool smoothScroll = true) {
		if (item == null) {
			return;
		}
		int idx = Items.IndexOf(item);
		if (idx >= 0) {
			SetKeyboardCursorIndex(idx, bringIntoView, focusContainer, smoothScroll);
		}
	}

	public void SetKeyboardCursorIndex(int index, bool bringIntoView = true, bool focusContainer = true, bool smoothScroll = true) {
		if (index < 0 || index >= Items.Count) {
			ClearKeyboardCursor();
			return;
		}

		if (activeCursorContainer != null) {
			activeCursorContainer.IsKeyboardCursor = false;
			activeCursorContainer = null;
		}

		keyboardCursorIndex = index;
		if (Items[index] is PostCardControl cursorCard && !cursorCard.IsVisualRealized) {
			cursorCard.SetViewportState(inActive: true, inRealize: true, inRetention: true, forceRealize: true);
		}

		if (ItemContainerGenerator.ContainerFromIndex(index) is PostCardListBoxItem container) {
			pendingFocusOnContainerGenerated = false;
			container.IsKeyboardCursor = true;
			activeCursorContainer = container;
			if (bringIntoView) {
				LeftHandNavigationHelper.BringElementIntoView(container, scrollViewer, padding: 48.0, smooth: smoothScroll);
			}
			if (focusContainer) {
				container.Focus();
				Keyboard.Focus(container);
			}
		} else {
			pendingFocusOnContainerGenerated = focusContainer;
		}
	}

	private void TrySyncDeferredCursorContainer() {
		if (keyboardCursorIndex < 0 || keyboardCursorIndex >= Items.Count) {
			pendingFocusOnContainerGenerated = false;
			return;
		}
		if (ItemContainerGenerator.ContainerFromIndex(keyboardCursorIndex) is PostCardListBoxItem container) {
			bool shouldFocus = pendingFocusOnContainerGenerated;
			pendingFocusOnContainerGenerated = false;
			if (activeCursorContainer != null && !ReferenceEquals(activeCursorContainer, container)) {
				activeCursorContainer.IsKeyboardCursor = false;
			}
			container.IsKeyboardCursor = true;
			activeCursorContainer = container;
			if (shouldFocus) {
				container.Focus();
				Keyboard.Focus(container);
			}
		}
	}

	public object? GetKeyboardCursorItem() =>
		keyboardCursorIndex >= 0 && keyboardCursorIndex < Items.Count
			? Items[keyboardCursorIndex]
			: null;

	public bool OpenCursorContextMenu() {
		if (!EnsureKeyboardCursor(bringIntoView: true, focusContainer: true)) {
			return false;
		}

		if (ItemContainerGenerator.ContainerFromIndex(keyboardCursorIndex) is PostCardListBoxItem container) {
			return LeftHandNavigationHelper.TryOpenContextMenu(container, PlacementMode.Right);
		}
		return false;
	}

	private int FindFirstVisibleItemIndex() {
		if (scrollViewer == null) {
			return Items.Count > 0 ? 0 : -1;
		}

		int bestIndex = -1;
		double bestY = double.MaxValue;
		double bestX = double.MaxValue;

		if (TryGetMasonryRects(out VariableSizedWrapGrid? panel, out IReadOnlyList<Rect> panelRects, out Point originInViewer) && panel != null) {
			double offsetX = originInViewer.X - panel.HorizontalOffset;
			double offsetY = originInViewer.Y - panel.VerticalOffset;
			double vw = scrollViewer.ViewportWidth;
			double vh = scrollViewer.ViewportHeight;

			for (int i = 0; i < panelRects.Count; i++) {
				Rect r = panelRects[i];
				if (r.Width < 1 || r.Height < 1) {
					continue;
				}
				double left = r.X + offsetX;
				double top = r.Y + offsetY;
				double right = left + r.Width;
				double bottom = top + r.Height;
				if (right > 0 && left < vw && bottom > 24 && top < vh) {
					double y = Math.Max(0, top);
					if (y < bestY - 12 || (Math.Abs(y - bestY) <= 12 && left < bestX)) {
						bestY = y;
						bestX = left;
						bestIndex = i;
					}
				}
			}
			return bestIndex;
		}

		Rect viewport = new(0, 0, scrollViewer.ViewportWidth, scrollViewer.ViewportHeight);

		for (int i = 0; i < Items.Count; i++) {
			if (ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container
				|| !container.IsVisible
				|| container.ActualWidth < 1
				|| container.ActualHeight < 1) {
				continue;
			}

			try {
				Rect bounds = container.TransformToAncestor(scrollViewer)
					.TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
				if (viewport.IntersectsWith(bounds) && bounds.Bottom > 24) {
					double y = Math.Max(0, bounds.Top);
					if (y < bestY - 12 || (Math.Abs(y - bestY) <= 12 && bounds.Left < bestX)) {
						bestY = y;
						bestX = bounds.Left;
						bestIndex = i;
					}
				}
			} catch (InvalidOperationException) {
				// Ignore disconnected items.
			}
		}

		return bestIndex;
	}

	internal PostCardControl? GetFirstVisibleCard() {
		int idx = FindFirstVisibleItemIndex();
		return idx >= 0 && idx < Items.Count ? Items[idx] as PostCardControl : null;
	}

	private bool TryGetMasonryRects(out VariableSizedWrapGrid? panel, out IReadOnlyList<Rect> rects, out Point originInViewer) {
		panel = null;
		rects = [];
		originInViewer = default;

		if (scrollViewer == null || Items.Count == 0) {
			return false;
		}

		if (masonryPanel == null || !masonryPanel.IsVisible || !ReferenceEquals(ItemsControl.GetItemsOwner(masonryPanel), this)) {
			masonryPanel = LeftHandNavigationHelper.FindFirstVisibleDescendant<VariableSizedWrapGrid>(this);
			if (masonryPanel != null && !ReferenceEquals(ItemsControl.GetItemsOwner(masonryPanel), this)) {
				masonryPanel = null;
			}
		}

		if (masonryPanel == null || masonryPanel.ItemRects.Count != Items.Count) {
			return false;
		}

		try {
			originInViewer = masonryPanel.TransformToAncestor(scrollViewer).Transform(new Point(0, 0));
			panel = masonryPanel;
			rects = masonryPanel.ItemRects;
			return true;
		} catch (InvalidOperationException) {
			return false;
		}
	}

	public void RefreshDownloadVisibility() {
		scrollViewer ??= GetTemplateChild("PART_ScrollViewer") as ScrollViewer
			?? LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(this);
		if (scrollViewer == null || !IsVisible || scrollViewer.ViewportHeight <= 0) {
			return;
		}

		lastEvaluatedScrollOffset = scrollViewer.VerticalOffset;
		lastEvaluatedViewportHeight = scrollViewer.ViewportHeight;

		double vh = scrollViewer.ViewportHeight;
		double realizeMargin = Math.Max(900.0, vh * 1.25);
		double retentionMargin = Math.Max(1600.0, vh * 2.2);
		int count = Items.Count;

		if (TryGetMasonryRects(out VariableSizedWrapGrid? panel, out IReadOnlyList<Rect> rects, out Point originInViewer) && panel != null) {
			double offsetY = originInViewer.Y - panel.VerticalOffset;
			double activeTop = -400.0;
			double activeBottom = vh + 400.0;
			double realizeTop = -realizeMargin;
			double realizeBottom = vh + realizeMargin;
			double retentionTop = -retentionMargin;
			double retentionBottom = vh + retentionMargin;

			for (int i = 0; i < count; i++) {
				if (Items[i] is not PostCardControl card) {
					continue;
				}

				Rect r = rects[i];
				if (r.Width < 1 || r.Height < 1) {
					card.SetViewportState(inActive: false, inRealize: false, inRetention: false, forceRealize: i == keyboardCursorIndex);
					continue;
				}

				double top = r.Y + offsetY;
				double bottom = top + r.Height;
				bool inRetention = bottom >= retentionTop && top <= retentionBottom;
				bool inRealize = inRetention && bottom >= realizeTop && top <= realizeBottom;
				bool inActive = inRealize && bottom >= activeTop && top <= activeBottom;
				card.SetViewportState(inActive, inRealize, inRetention, forceRealize: i == keyboardCursorIndex);
			}
			return;
		}

		for (int i = 0; i < count; i++) {
			if (Items[i] is not PostCardControl card) {
				continue;
			}

			if (ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container) {
				card.SetViewportState(inActive: false, inRealize: false, inRetention: false, forceRealize: i == keyboardCursorIndex);
				continue;
			}

			(bool inActive, bool inRealize, bool inRetention) = ClassifyViewportBand(container, scrollViewer, realizeMargin, retentionMargin);
			card.SetViewportState(inActive, inRealize, inRetention, forceRealize: i == keyboardCursorIndex);
		}
	}

	private static (bool InActive, bool InRealize, bool InRetention) ClassifyViewportBand(
		FrameworkElement element,
		ScrollViewer viewer,
		double realizeMargin,
		double retentionMargin
	) {
		if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1) {
			return (false, false, false);
		}

		try {
			GeneralTransform transform = element.TransformToAncestor(viewer);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
			Rect activeViewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			activeViewport.Inflate(0, 400);
			if (activeViewport.IntersectsWith(bounds)) {
				return (true, true, true);
			}

			Rect realizeViewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			realizeViewport.Inflate(0, realizeMargin);
			if (realizeViewport.IntersectsWith(bounds)) {
				return (false, true, true);
			}

			Rect retentionViewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			retentionViewport.Inflate(0, retentionMargin);
			return (false, false, retentionViewport.IntersectsWith(bounds));
		} catch (InvalidOperationException) {
			return (false, false, false);
		}
	}

	protected override void PrepareContainerForItemOverride(DependencyObject element, object item) {
		base.PrepareContainerForItemOverride(element, item);
		if (element is PostCardListBoxItem container) {
			container.IsDropBefore = false;
			container.IsDropAfter = false;
			int idx = ItemContainerGenerator.IndexFromContainer(container);
			bool isCursor = idx >= 0 && idx == keyboardCursorIndex;
			container.IsKeyboardCursor = isCursor;
			if (isCursor) {
				activeCursorContainer = container;
			}
		}
	}

	protected override DependencyObject GetContainerForItemOverride() => new PostCardListBoxItem(this);

	protected override bool IsItemItsOwnContainerOverride(object item) => item is PostCardListBoxItem;
}

public class PostCardListBoxItem : ListBoxItemEx {
	static PostCardListBoxItem() =>
		// Use a dedicated default style key so construction does not pick up the theme
		// ListBoxItem style (RelativeSource FindAncestor ItemsControl → Error 4 off-tree).
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(PostCardListBoxItem),
			new FrameworkPropertyMetadata(typeof(PostCardListBoxItem)));

	public static readonly DependencyProperty IsKeyboardCursorProperty = DependencyProperty.Register(
		nameof(IsKeyboardCursor),
		typeof(bool),
		typeof(PostCardListBoxItem),
		new PropertyMetadata(false));

	public bool IsKeyboardCursor {
		get => (bool)GetValue(IsKeyboardCursorProperty);
		set => SetValue(IsKeyboardCursorProperty, value);
	}

	public static readonly DependencyProperty IsDropBeforeProperty = DependencyProperty.Register(
		nameof(IsDropBefore),
		typeof(bool),
		typeof(PostCardListBoxItem),
		new PropertyMetadata(false));

	public bool IsDropBefore {
		get => (bool)GetValue(IsDropBeforeProperty);
		set => SetValue(IsDropBeforeProperty, value);
	}

	public static readonly DependencyProperty IsDropAfterProperty = DependencyProperty.Register(
		nameof(IsDropAfter),
		typeof(bool),
		typeof(PostCardListBoxItem),
		new PropertyMetadata(false));

	public bool IsDropAfter {
		get => (bool)GetValue(IsDropAfterProperty);
		set => SetValue(IsDropAfterProperty, value);
	}

	public PostCardListBoxItem(PostCardListBox parentListBox) {
		ParentListBox = parentListBox;
		InputMethod.SetIsInputMethodEnabled(this, false);
		RequestBringIntoView += OnPostCardItemRequestBringIntoView;
	}

	public PostCardListBox ParentListBox { get; }

	private void OnPostCardItemRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e) {
		if (ParentListBox.ShouldSuppressItemBringIntoView()) {
			e.Handled = true;
		}
	}

	protected override void OnSelected(RoutedEventArgs e) => base.OnSelected(e);

	protected override void OnUnselected(RoutedEventArgs e) => base.OnUnselected(e);

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
		int idx = ParentListBox.ItemContainerGenerator.IndexFromContainer(this);
		if (idx >= 0) {
			ParentListBox.SetKeyboardCursorIndex(idx, bringIntoView: false, focusContainer: false);
		}
		base.OnMouseLeftButtonDown(e);
	}

	protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) {
		int idx = ParentListBox.ItemContainerGenerator.IndexFromContainer(this);
		if (idx >= 0) {
			ParentListBox.SetKeyboardCursorIndex(idx, bringIntoView: false, focusContainer: false);
		}
		base.OnMouseRightButtonDown(e);
	}
}
