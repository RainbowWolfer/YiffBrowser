using RW.Common.WPF.Helpers;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Views;

public partial class PostDetailView : UserControl {
	internal const double SlideItemContentSize = 80.0;
	internal const double SlideItemMargin = 2.0;
	internal const double SlideItemStride = SlideItemContentSize + (SlideItemMargin * 2.0);
	internal const double SlideWheelPixelsPerNotch = 180.0;

	private bool pendingSlideImmediateCenter = true;
	private bool slideCenterQueued;
	private bool queuedSlideCenterAnimate;
	private bool isSyncingSlideSelection;
	private PostDetailViewModel? subscribedViewModel;
	private ListBoxItem? ctrlClickCandidateItem;
	private ListBoxItem? middleClickCandidateItem;

	internal Border LeftRegionHost => LeftSidePanelHost;
	internal Border CenterRegionHost => CenterMediaHost;
	internal Border RightRegionHost => RightSidePanelHost;
	internal YiffBrowser.BaseFramework.Controls.ListBoxEx SlideListBox => SlidePanelListBox;

	public PostDetailView() {
		InitializeComponent();
		DataContextChanged += PostDetailView_DataContextChanged;
		IsVisibleChanged += PostDetailView_IsVisibleChanged;
		Loaded += PostDetailView_Loaded;
		Unloaded += PostDetailView_Unloaded;
		((INotifyCollectionChanged)SlidePanelListBox.Items).CollectionChanged += SlidePanelItems_CollectionChanged;
		CenterMediaHost.PreviewMouseMove += CenterMediaHost_PreviewMouseMove;
		CenterMediaHost.PreviewMouseDown += CenterMediaHost_PreviewMouseActivity;
		CenterMediaHost.PreviewMouseUp += CenterMediaHost_PreviewMouseActivity;
		CenterMediaHost.PreviewMouseWheel += CenterMediaHost_PreviewMouseActivity;
		CenterMediaHost.MouseLeave += CenterMediaHost_MouseLeave;
	}

	internal PostDetailViewModel? ViewModel => DataContext as PostDetailViewModel;

	private void PostDetailView_Loaded(object sender, RoutedEventArgs e) {
		AttachViewModelListener(ViewModel);
		ViewModel?.SetDetailViewActive(IsVisible);
		SyncSlidePanelSelectionFromViewModel(animate: false);
		UpdateCursorAutoHideTimerState();
	}

	private void PostDetailView_Unloaded(object sender, RoutedEventArgs e) {
		ViewModel?.SetDetailViewActive(false);
		StopCursorAutoHideTimerAndRestore();
		AttachViewModelListener(null);
	}

	private void PostDetailView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (e.OldValue is PostDetailViewModel oldViewModel) {
			oldViewModel.SetDetailViewActive(false);
		}
		AttachViewModelListener(e.NewValue as PostDetailViewModel);
		ViewModel?.SetDetailViewActive(IsLoaded && IsVisible);
		pendingSlideImmediateCenter = true;
		SyncSlidePanelSelectionFromViewModel(animate: false);
	}

	private void AttachViewModelListener(PostDetailViewModel? next) {
		if (ReferenceEquals(subscribedViewModel, next)) {
			return;
		}
		if (subscribedViewModel != null) {
			subscribedViewModel.PropertyChanged -= ViewModel_PropertyChanged;
		}
		subscribedViewModel = next;
		if (subscribedViewModel != null) {
			subscribedViewModel.PropertyChanged += ViewModel_PropertyChanged;
		}
	}

	private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(PostDetailViewModel.Post)) {
			OnMediaPostChangedForCursorAutoHide();
			bool animate = IsVisible && SlidePanelListBox.IsVisible && !pendingSlideImmediateCenter;
			SyncSlidePanelSelectionFromViewModel(animate);
		} else if (e.PropertyName == nameof(PostDetailViewModel.IsImmersiveFullScreen)) {
			if (!IsHostWindowFullScreen(Window.GetWindow(this))) {
				hookedCursorVideoDisplayer?.ReleaseFullscreenAutoControlsOnExit();
				if (!IsCursorAutoHideAllowedForMode(CurrentCursorAutoHideMode, isFullScreen: false)) {
					RestoreMediaCursor();
				}
			}
		} else if (e.PropertyName == nameof(PostDetailViewModel.ParentViewModel)) {
			pendingSlideImmediateCenter = true;
			SyncSlidePanelSelectionFromViewModel(animate: false);
		}
	}

	private void SlidePanelItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		if (ViewModel?.Post != null) {
			bool animate = false;
			SyncSlidePanelSelectionFromViewModel(animate);
		}
	}

	internal static bool SyncListBoxSelectionById(ListBox listBox, int? targetPostId, ref bool syncingFlag) {
		if (targetPostId is not int id || id <= 0 || listBox.Items.Count == 0) {
			return false;
		}
		if (listBox.SelectedItem is E621Post currentSelected
			&& currentSelected.ID == id
			&& listBox.SelectedIndex >= 0) {
			return true;
		}

		E621Post? matched = null;
		for (int i = 0; i < listBox.Items.Count; i++) {
			if (listBox.Items[i] is E621Post candidate && candidate.ID == id) {
				matched = candidate;
				break;
			}
		}
		if (matched == null) {
			return false;
		}

		bool previous = syncingFlag;
		syncingFlag = true;
		try {
			listBox.SelectedItem = matched;
		} finally {
			syncingFlag = previous;
		}
		return true;
	}

	private void SyncSlidePanelSelectionFromViewModel(bool animate) {
		if (SlidePanelListBox == null) {
			return;
		}
		int? targetId = ViewModel?.Post?.ID ?? ViewModel?.ParentViewModel?.CurrentPost?.ID;
		if (!SyncListBoxSelectionById(SlidePanelListBox, targetId, ref isSyncingSlideSelection)) {
			return;
		}
		CenterSlidePanelSelection(animate);
		QueueSlidePanelCenter(animate);
	}

	internal static double ComputeCenteredHorizontalOffset(
		double currentHorizontalOffset,
		double itemViewportLeft,
		double itemWidth,
		double viewportWidth,
		double scrollableWidth) {
		if (viewportWidth <= 0.0 || scrollableWidth <= 0.0) {
			return 0.0;
		}
		double deltaFromCenter = (itemViewportLeft + (itemWidth * 0.5)) - (viewportWidth * 0.5);
		return Math.Clamp(currentHorizontalOffset + deltaFromCenter, 0.0, scrollableWidth);
	}

	internal static double EstimateCenteredHorizontalOffsetByIndex(
		int index,
		int totalCount,
		double viewportWidth,
		double itemStride = SlideItemStride,
		double leadingPadding = 2.0) {
		if (index < 0 || totalCount <= 0 || viewportWidth <= 0.0) {
			return 0.0;
		}
		double estimatedExtent = (totalCount * itemStride) + (leadingPadding * 2.0);
		double maxScroll = Math.Max(0.0, estimatedExtent - viewportWidth);
		double itemCenter = leadingPadding + (index * itemStride) + (itemStride * 0.5);
		return Math.Clamp(itemCenter - (viewportWidth * 0.5), 0.0, maxScroll);
	}

	internal static double ComputeWheelDeltaPixels(int mouseWheelDelta, double pixelsPerNotch = SlideWheelPixelsPerNotch) {
		if (mouseWheelDelta == 0) {
			return 0.0;
		}
		return -(mouseWheelDelta / 120.0) * pixelsPerNotch;
	}

	private void PostDetailView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		ViewModel?.SetDetailViewActive(IsLoaded && IsVisible);
		if (IsVisible) {
			pendingSlideImmediateCenter = true;
			SyncSlidePanelSelectionFromViewModel(animate: false);
			UpdateCursorAutoHideTimerState();
		} else {
			StopCursorAutoHideTimerAndRestore();
		}
	}

	private void SlidePanelListBox_Loaded(object sender, RoutedEventArgs e) {
		pendingSlideImmediateCenter = true;
		SyncSlidePanelSelectionFromViewModel(animate: false);
	}

	private void SlidePanelListBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (SlidePanelListBox.IsVisible) {
			pendingSlideImmediateCenter = true;
			SyncSlidePanelSelectionFromViewModel(animate: false);
		}
	}

	private void SlidePanelListBox_SizeChanged(object sender, SizeChangedEventArgs e) {
		if (e.WidthChanged && SlidePanelListBox.IsVisible && !SlidePanelListBox.IsRightButtonScrolling) {
			CenterSlidePanelSelection(animate: false);
		}
	}

	private void SlidePanelListBox_SelectionChanged(object sender, SelectionChangedEventArgs e) {
		if (SlidePanelListBox.SelectedItem is not E621Post picked) {
			return;
		}
		if (!isSyncingSlideSelection
			&& ViewModel?.ParentViewModel is { } postsVm
			&& postsVm.CurrentPost?.ID != picked.ID
			&& postsVm.ViewPostDetailCommandDirect.CanExecute(picked)) {
			postsVm.ViewPostDetailCommandDirect.Execute(picked);
		}
		bool animate = IsVisible && SlidePanelListBox.IsVisible && !pendingSlideImmediateCenter;
		CenterSlidePanelSelection(animate);
		QueueSlidePanelCenter(animate);
	}

	private void QueueSlidePanelCenter(bool animate) {
		if (!animate) {
			queuedSlideCenterAnimate = false;
		} else if (!slideCenterQueued) {
			queuedSlideCenterAnimate = true;
		}
		if (slideCenterQueued) {
			return;
		}
		slideCenterQueued = true;
		_ = Dispatcher.BeginInvoke(() => {
			slideCenterQueued = false;
			bool shouldAnimate = queuedSlideCenterAnimate && !pendingSlideImmediateCenter;
			queuedSlideCenterAnimate = false;
			CenterSlidePanelSelection(shouldAnimate);
			if (!shouldAnimate) {
				_ = Dispatcher.BeginInvoke(() => {
					if (SlidePanelListBox is { IsVisible: true, IsRightButtonScrolling: false }
						&& SlidePanelListBox.TemplateScrollViewer is { } sv
						&& !LeftHandNavigationHelper.TryGetSmoothHorizontalTarget(sv, out _)) {
						CenterSlidePanelSelection(animate: false);
					}
				}, DispatcherPriority.ContextIdle);
			}
		}, DispatcherPriority.Loaded);
	}

	internal bool CenterSlidePanelSelection(bool animate) =>
		CenterListBoxSelection(SlidePanelListBox, ResolveSelectedSlideIndex(), animate, ref pendingSlideImmediateCenter);

	internal static bool CenterListBoxSelection(
		YiffBrowser.BaseFramework.Controls.ListBoxEx? listBox,
		int index,
		bool animate,
		ref bool pendingImmediateCenter) {
		if (listBox == null || listBox.IsRightButtonScrolling) {
			return false;
		}

		int totalCount = listBox.Items.Count;
		if (totalCount == 0 || index < 0 || index >= totalCount) {
			return false;
		}

		ScrollViewer? sv = listBox.TemplateScrollViewer;
		if (!listBox.IsVisible) {
			pendingImmediateCenter = true;
			return false;
		}
		if (sv == null || sv.ViewportWidth <= 1.0) {
			listBox.UpdateLayout();
			sv = listBox.TemplateScrollViewer;
		}
		if (sv == null || sv.ViewportWidth <= 1.0) {
			pendingImmediateCenter = true;
			return false;
		}

		bool shouldAnimate = animate && !pendingImmediateCenter && LeftHandNavigationHelper.CanAnimateElement(sv);
		double originalOffset = sv.HorizontalOffset;
		FrameworkElement? container = listBox.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;

		if (container == null || container.ActualWidth <= 0.0) {
			listBox.UpdateLayout();
			container = listBox.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;
			object? targetItem = listBox.Items[index];
			if ((container == null || container.ActualWidth <= 0.0)
				&& targetItem != null
				&& listBox.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) {
				LeftHandNavigationHelper.CancelSmoothHorizontalScroll(sv);
				listBox.ScrollIntoView(targetItem);
				listBox.UpdateLayout();
				container = listBox.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;
			}
		}

		if (container == null || container.ActualWidth <= 0.0) {
			double fallbackOffset = EstimateCenteredHorizontalOffsetByIndex(index, totalCount, sv.ViewportWidth);
			LeftHandNavigationHelper.SetHorizontalOffset(sv, fallbackOffset);
			listBox.UpdateLayout();
			pendingImmediateCenter = false;
			return true;
		}

		Rect bounds = container.TransformToAncestor(sv).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
		double exactTarget = ComputeCenteredHorizontalOffset(
			sv.HorizontalOffset,
			bounds.Left,
			bounds.Width,
			sv.ViewportWidth,
			sv.ScrollableWidth);

		if (shouldAnimate) {
			double distance = Math.Abs(exactTarget - originalOffset);
			double startFrom = distance <= sv.ViewportWidth * 2.0
				? originalOffset
				: Math.Clamp(
					exactTarget - (Math.Sign(exactTarget - originalOffset) * Math.Min(SlideItemStride * 2.0, sv.ViewportWidth * 0.25)),
					0.0,
					sv.ScrollableWidth);
			if (Math.Abs(sv.HorizontalOffset - startFrom) > 0.5) {
				LeftHandNavigationHelper.SetHorizontalOffset(sv, startFrom);
				listBox.UpdateLayout();
			}
			LeftHandNavigationHelper.SmoothScrollToHorizontalOffset(sv, exactTarget);
		} else {
			LeftHandNavigationHelper.SetHorizontalOffset(sv, exactTarget);
			listBox.UpdateLayout();
		}

		pendingImmediateCenter = false;
		return true;
	}

	private int ResolveSelectedSlideIndex() {
		int? targetId = ViewModel?.Post?.ID ?? ViewModel?.ParentViewModel?.CurrentPost?.ID;
		if (targetId is int expectedId && expectedId > 0) {
			SyncListBoxSelectionById(SlidePanelListBox, expectedId, ref isSyncingSlideSelection);
		}

		int selectedIndex = SlidePanelListBox.SelectedIndex;
		if (selectedIndex >= 0 && selectedIndex < SlidePanelListBox.Items.Count) {
			return selectedIndex;
		}

		E621Post? target = SlidePanelListBox.SelectedItem as E621Post ?? ViewModel?.Post ?? ViewModel?.ParentViewModel?.CurrentPost;
		if (target == null) {
			return -1;
		}

		for (int i = 0; i < SlidePanelListBox.Items.Count; i++) {
			if (SlidePanelListBox.Items[i] is E621Post candidate && candidate.ID == target.ID) {
				return i;
			}
		}
		return -1;
	}

	private void SlidePanelListBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		if (e.Delta == 0 || SlidePanelListBox.TemplateScrollViewer is not { } sv) {
			return;
		}

		double deltaPixels = ComputeWheelDeltaPixels(e.Delta);
		double baseOffset = LeftHandNavigationHelper.GetEffectiveHorizontalOffset(sv);
		double targetOffset = Math.Clamp(baseOffset + deltaPixels, 0.0, sv.ScrollableWidth);
		LeftHandNavigationHelper.SmoothScrollToHorizontalOffset(sv, targetOffset);
		e.Handled = true;
	}

	private void SlidePanelListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		ctrlClickCandidateItem = null;
		if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) {
			return;
		}

		ListBoxItem? item = (e.OriginalSource as DependencyObject)?.FindVisualParent<ListBoxItem>();
		if (item != null && ItemsControl.ItemsControlFromItemContainer(item) == SlidePanelListBox) {
			ctrlClickCandidateItem = item;
			item.CaptureMouse();
			e.Handled = true;
		}
	}

	private void SlidePanelListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (ctrlClickCandidateItem is not { } candidate) {
			return;
		}

		ctrlClickCandidateItem = null;
		if (candidate.IsMouseCaptured) {
			candidate.ReleaseMouseCapture();
		}
		e.Handled = true;

		ListBoxItem? releasedOn = (e.OriginalSource as DependencyObject)?.FindVisualParent<ListBoxItem>();
		if (ReferenceEquals(releasedOn, candidate)
			&& candidate.IsMouseOver
			&& candidate.DataContext is E621Post post
			&& ViewModel?.ParentViewModel is { } postsVm) {
			postsVm.SetPostSelected(post, !postsVm.IsPostSelected(post));
		}
	}

	private void SlidePanelListBox_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle) {
			return;
		}

		middleClickCandidateItem = null;
		ListBoxItem? item = (e.OriginalSource as DependencyObject)?.FindVisualParent<ListBoxItem>();
		if (item != null && ItemsControl.ItemsControlFromItemContainer(item) == SlidePanelListBox) {
			middleClickCandidateItem = item;
			item.CaptureMouse();
			e.Handled = true;
		}
	}

	private void SlidePanelListBox_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle || middleClickCandidateItem is not { } candidate) {
			return;
		}

		middleClickCandidateItem = null;
		if (candidate.IsMouseCaptured) {
			candidate.ReleaseMouseCapture();
		}
		e.Handled = true;

		ListBoxItem? releasedOn = (e.OriginalSource as DependencyObject)?.FindVisualParent<ListBoxItem>();
		if (ReferenceEquals(releasedOn, candidate)
			&& candidate.IsMouseOver
			&& candidate.DataContext is E621Post post
			&& ViewModel?.ParentViewModel is { } postsVm
			&& postsVm.OpenPostInBackgroundTabCommand.CanExecute(post)) {
			postsVm.OpenPostInBackgroundTabCommand.Execute(post);
		}
	}

	internal static PostDetailViewModel? FindViewModelIn(DependencyObject root) {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is PostDetailView detailView && detailView.DataContext is PostDetailViewModel vm) {
				return vm;
			}
			if (FindViewModelIn(child) is { } found) {
				return found;
			}
		}
		return null;
	}

	internal static void DisposeIn(DependencyObject root) {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is PostDetailView detailView && detailView.DataContext is PostDetailViewModel vm) {
				vm.Dispose();
			}
			DisposeIn(child);
		}
	}
}

public enum PostDisplayType {
	Unknown,
	NotSupported,
	Image,
	Video,
}
