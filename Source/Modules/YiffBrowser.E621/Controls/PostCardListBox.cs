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
	private int keyboardCursorIndex = -1;
	private PostCardListBoxItem? activeCursorContainer;
	private bool pendingFocusOnContainerGenerated;
	private bool refreshVisibilityScheduled;

	public ScrollViewer? ScrollViewer => scrollViewer;
	public int KeyboardCursorIndex => keyboardCursorIndex;
	public event EventHandler? NearBottomScrolled;

	public PostCardListBox() {
		SizeChanged += (_, _) => ScheduleRefreshDownloadVisibility();
		Loaded += (_, _) => ScheduleRefreshDownloadVisibility();
		Unloaded += (_, _) => LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				ScheduleRefreshDownloadVisibility();
			} else {
				LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
			}
		};
		ItemContainerGenerator.StatusChanged += (_, _) => {
			if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) {
				TrySyncDeferredCursorContainer();
				ScheduleRefreshDownloadVisibility();
			}
		};
	}

	internal bool ShouldSuppressItemBringIntoView() => true;

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		if (scrollViewer != null) {
			LeftHandNavigationHelper.CancelSmoothVerticalScroll(scrollViewer);
			scrollViewer.ScrollChanged -= ScrollViewer_ScrollChanged;
		}

		scrollViewer = GetTemplateChild("PART_ScrollViewer") as ScrollViewer;
		scrollViewer?.ScrollChanged += ScrollViewer_ScrollChanged;
		ScheduleRefreshDownloadVisibility();
	}

	protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
		base.OnItemsChanged(e);
		if (Items.Count == 0) {
			ClearKeyboardCursor();
		} else if (keyboardCursorIndex >= Items.Count) {
			SetKeyboardCursorIndex(Items.Count - 1, bringIntoView: false, focusContainer: false);
		}
		ScheduleRefreshDownloadVisibility();
	}

	private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		RefreshDownloadVisibility();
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
		Dispatcher.BeginInvoke(() => {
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

	public void RefreshDownloadVisibility() {
		scrollViewer ??= GetTemplateChild("PART_ScrollViewer") as ScrollViewer
			?? LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(this);
		if (scrollViewer == null || !IsVisible) {
			return;
		}

		double retentionMargin = Math.Max(1400.0, scrollViewer.ViewportHeight * 2.0);
		foreach (object? item in Items) {
			if (item is not PostCardControl card) {
				continue;
			}

			if (ItemContainerGenerator.ContainerFromItem(card) is not FrameworkElement container) {
				card.SetViewportBand(visible: false, inRetention: false);
				continue;
			}

			(bool inActive, bool inRetention) = ClassifyViewportBand(container, scrollViewer, retentionMargin);
			card.SetViewportBand(inActive, inRetention);
		}
	}

	private static (bool InActive, bool InRetention) ClassifyViewportBand(FrameworkElement element, ScrollViewer viewer, double retentionMargin) {
		if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1) {
			return (false, false);
		}

		try {
			GeneralTransform transform = element.TransformToAncestor(viewer);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
			Rect activeViewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			activeViewport.Inflate(0, 400);
			if (activeViewport.IntersectsWith(bounds)) {
				return (true, true);
			}

			Rect retentionViewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			retentionViewport.Inflate(0, retentionMargin);
			return (false, retentionViewport.IntersectsWith(bounds));
		} catch (InvalidOperationException) {
			return (false, false);
		}
	}

	protected override void PrepareContainerForItemOverride(DependencyObject element, object item) {
		base.PrepareContainerForItemOverride(element, item);
		if (element is PostCardListBoxItem container) {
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

	public PostCardListBoxItem(PostCardListBox parentListBox) {
		ParentListBox = parentListBox;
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
