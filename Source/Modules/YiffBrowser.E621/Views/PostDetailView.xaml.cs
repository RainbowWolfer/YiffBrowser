using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.ViewModelServices;
using RW.Common.WPF.Helpers;
using RW.Common.WPF.Utilities.Timers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class PostDetailView : UserControl {
	internal const double SlideItemContentSize = 80.0;
	internal const double SlideItemMargin = 2.0;
	internal const double SlideItemStride = SlideItemContentSize + (SlideItemMargin * 2.0);
	internal const double SlideWheelPixelsPerNotch = 180.0;
	internal const int CursorAutoHideDelayMs = 2000;
	internal const int CursorMoveWakePixelThreshold = 2;

	[StructLayout(LayoutKind.Sequential)]
	private struct Win32Point {
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Win32Point lpPoint);

	private bool pendingSlideImmediateCenter = true;
	private bool slideCenterQueued;
	private bool queuedSlideCenterAnimate;
	private bool isSyncingSlideSelection;
	private PostDetailViewModel? subscribedViewModel;
	private ListBoxItem? ctrlClickCandidateItem;
	private ListBoxItem? middleClickCandidateItem;
	private DispatcherTimerController? cursorIdleTimer;
	private VideoDisplayer? hookedCursorVideoDisplayer;
	private Window? hookedCursorHostWindow;
	private Win32Point lastCursorScreenPoint;
	private bool hasLastCursorScreenPoint;
	private long lastCursorActivityTickMs;
	private bool isMediaCursorAutoHidden;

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
			RecordCursorActivityAndWake();
			UpdateCursorAutoHideTimerState();
			bool animate = IsVisible && SlidePanelListBox.IsVisible && !pendingSlideImmediateCenter;
			SyncSlidePanelSelectionFromViewModel(animate);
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

	internal static bool ShouldHideCursorAfterIdle(
		long idleElapsedMs,
		bool isWindowActive,
		bool isPointerInViewport,
		bool isAnyMouseButtonPressed,
		bool isCoveredByBlacklist,
		bool hasOpenOverlayOrMenu,
		bool isOverInteractiveControl,
		int thresholdMs = CursorAutoHideDelayMs
	) =>
		isWindowActive
		&& isPointerInViewport
		&& !isAnyMouseButtonPressed
		&& !isCoveredByBlacklist
		&& !hasOpenOverlayOrMenu
		&& !isOverInteractiveControl
		&& idleElapsedMs >= thresholdMs;

	private void UpdateCursorAutoHideTimerState() {
		if (!IsLoaded || !IsVisible || ViewModel?.Post == null) {
			StopCursorAutoHideTimerAndRestore();
			return;
		}

		RecordCursorActivityAndWake();
		if (cursorIdleTimer == null) {
			cursorIdleTimer = new DispatcherTimerController(
				DispatcherPriority.Background,
				TimeSpan.FromMilliseconds(220),
				OnCursorIdleTimerTick,
				Dispatcher);
		}
		cursorIdleTimer.Start();
	}

	private void StopCursorAutoHideTimerAndRestore() {
		cursorIdleTimer?.Dispose();
		cursorIdleTimer = null;
		UnhookCursorVideoDisplayer();
		RestoreMediaCursor();
		hasLastCursorScreenPoint = false;
	}

	private void HookCursorVideoDisplayer(VideoDisplayer? next) {
		if (ReferenceEquals(hookedCursorVideoDisplayer, next)) {
			return;
		}
		UnhookCursorVideoDisplayer();
		hookedCursorVideoDisplayer = next;
		if (hookedCursorVideoDisplayer != null) {
			hookedCursorVideoDisplayer.ViewportPointerActivity += OnVideoViewportPointerActivity;
		}
	}

	private void UnhookCursorVideoDisplayer() {
		if (hookedCursorVideoDisplayer != null) {
			hookedCursorVideoDisplayer.ViewportPointerActivity -= OnVideoViewportPointerActivity;
			hookedCursorVideoDisplayer.SetAutoHideCursor(false);
			hookedCursorVideoDisplayer = null;
		}
	}

	private void OnVideoViewportPointerActivity(object? sender, EventArgs e) =>
		OnPotentialCursorMoveOrButtonActivity(checkScreenDeltaOnly: true);

	private void CenterMediaHost_PreviewMouseMove(object sender, MouseEventArgs e) =>
		OnPotentialCursorMoveOrButtonActivity(checkScreenDeltaOnly: true);

	private void CenterMediaHost_PreviewMouseActivity(object sender, InputEventArgs e) =>
		RecordCursorActivityAndWake();

	private void CenterMediaHost_MouseLeave(object sender, MouseEventArgs e) {
		// When FlyleafHost's child Surface HWND takes mouse hit-testing inside CenterMediaHost,
		// WPF raises MouseLeave on CenterMediaHost even though the pointer is still inside the video viewport.
		if (GetCursorPos(out Win32Point pt) && IsScreenPointInsideMediaViewport(pt)) {
			return;
		}
		RestoreMediaCursor();
	}

	private void OnPotentialCursorMoveOrButtonActivity(bool checkScreenDeltaOnly) {
		if (!GetCursorPos(out Win32Point pt)) {
			RecordCursorActivityAndWake();
			return;
		}

		if (!hasLastCursorScreenPoint) {
			lastCursorScreenPoint = pt;
			hasLastCursorScreenPoint = true;
			lastCursorActivityTickMs = Environment.TickCount64;
			return;
		}

		int dx = Math.Abs(pt.X - lastCursorScreenPoint.X);
		int dy = Math.Abs(pt.Y - lastCursorScreenPoint.Y);
		bool buttonDown = Mouse.LeftButton == MouseButtonState.Pressed
			|| Mouse.RightButton == MouseButtonState.Pressed
			|| Mouse.MiddleButton == MouseButtonState.Pressed;

		if (!checkScreenDeltaOnly || dx >= CursorMoveWakePixelThreshold || dy >= CursorMoveWakePixelThreshold || buttonDown) {
			lastCursorScreenPoint = pt;
			lastCursorActivityTickMs = Environment.TickCount64;
			RestoreMediaCursor();
		}
	}

	private void RecordCursorActivityAndWake() {
		if (GetCursorPos(out Win32Point pt)) {
			lastCursorScreenPoint = pt;
			hasLastCursorScreenPoint = true;
		}
		lastCursorActivityTickMs = Environment.TickCount64;
		RestoreMediaCursor();
	}

	private void OnCursorIdleTimerTick() {
		if (!IsLoaded || !IsVisible || ViewModel?.Post == null) {
			StopCursorAutoHideTimerAndRestore();
			return;
		}

		VideoDisplayer? activeVideo = LeftHandNavigationHelper.FindFirstVisibleDescendant<VideoDisplayer>(CenterMediaHost);
		HookCursorVideoDisplayer(activeVideo);

		if (!GetCursorPos(out Win32Point pt)) {
			RestoreMediaCursor();
			return;
		}

		if (!hasLastCursorScreenPoint) {
			lastCursorScreenPoint = pt;
			hasLastCursorScreenPoint = true;
			lastCursorActivityTickMs = Environment.TickCount64;
		} else if (Math.Abs(pt.X - lastCursorScreenPoint.X) >= CursorMoveWakePixelThreshold
			|| Math.Abs(pt.Y - lastCursorScreenPoint.Y) >= CursorMoveWakePixelThreshold) {
			lastCursorScreenPoint = pt;
			lastCursorActivityTickMs = Environment.TickCount64;
			RestoreMediaCursor();
			return;
		}

		Window? hostWindow = Window.GetWindow(this);
		bool isWindowActive = hostWindow?.IsActive == true;
		bool isInViewport = IsScreenPointInsideMediaViewport(pt);
		bool isButtonPressed = Mouse.LeftButton == MouseButtonState.Pressed
			|| Mouse.RightButton == MouseButtonState.Pressed
			|| Mouse.MiddleButton == MouseButtonState.Pressed;
		bool isCovered = DetailBlacklistCover.IsCovered;

		ViewModels.E621MainViewModel? mainVm = ViewModel.ParentViewModel?.TabItem.ParentViewModel;
		bool hasOpenMenuOrOverlay = LeftHandNavigationHelper.FindOpenContextMenu() != null
			|| mainVm?.HasWindowModalOverlay == true
			|| mainVm?.IsEditTabTagsPopupOpen == true;

		ImageDisplayer? activeImage = LeftHandNavigationHelper.FindFirstVisibleDescendant<ImageDisplayer>(CenterMediaHost);
		bool isOverInteractive = (activeImage?.IsPointerOverInteractiveOverlay() == true)
			|| (activeVideo?.IsPointerOverInteractiveOverlay() == true);

		long idleMs = Environment.TickCount64 - lastCursorActivityTickMs;
		if (!ShouldHideCursorAfterIdle(
			idleElapsedMs: idleMs,
			isWindowActive: isWindowActive,
			isPointerInViewport: isInViewport,
			isAnyMouseButtonPressed: isButtonPressed,
			isCoveredByBlacklist: isCovered,
			hasOpenOverlayOrMenu: hasOpenMenuOrOverlay,
			isOverInteractiveControl: isOverInteractive)) {
			if (!isWindowActive || !isInViewport || isButtonPressed || isCovered || hasOpenMenuOrOverlay || isOverInteractive) {
				lastCursorActivityTickMs = Environment.TickCount64;
				RestoreMediaCursor();
			}
			return;
		}

		ApplyMediaCursorHidden(activeVideo);
	}

	private bool IsScreenPointInsideMediaViewport(Win32Point pt) {
		if (!CenterMediaHost.IsVisible || CenterMediaHost.ActualWidth < 8.0 || CenterMediaHost.ActualHeight < 8.0) {
			return false;
		}
		if (PresentationSource.FromVisual(CenterMediaHost) == null) {
			return false;
		}

		try {
			Point topLeft = CenterMediaHost.PointToScreen(new Point(4.0, 4.0));
			Point bottomRight = CenterMediaHost.PointToScreen(new Point(
				Math.Max(4.0, CenterMediaHost.ActualWidth - 4.0),
				Math.Max(4.0, CenterMediaHost.ActualHeight - 4.0)));
			return pt.X >= topLeft.X
				&& pt.X <= bottomRight.X
				&& pt.Y >= topLeft.Y
				&& pt.Y <= bottomRight.Y;
		} catch (InvalidOperationException) {
			return false;
		}
	}

	private void ApplyMediaCursorHidden(VideoDisplayer? activeVideo) {
		if (isMediaCursorAutoHidden) {
			activeVideo?.SetAutoHideCursor(true);
			return;
		}

		isMediaCursorAutoHidden = true;
		AttachHostWindowWakeHook(Window.GetWindow(this));
		CenterMediaHost.ForceCursor = true;
		CenterMediaHost.Cursor = Cursors.None;
		activeVideo?.SetAutoHideCursor(true);
		Mouse.UpdateCursor();
	}

	private void RestoreMediaCursor() {
		DetachHostWindowWakeHook();
		if (!isMediaCursorAutoHidden && !CenterMediaHost.ForceCursor) {
			return;
		}

		isMediaCursorAutoHidden = false;
		CenterMediaHost.ForceCursor = false;
		CenterMediaHost.ClearValue(CursorProperty);
		hookedCursorVideoDisplayer?.SetAutoHideCursor(false);
		Mouse.UpdateCursor();
	}

	private void AttachHostWindowWakeHook(Window? window) {
		if (ReferenceEquals(hookedCursorHostWindow, window)) {
			return;
		}
		DetachHostWindowWakeHook();
		hookedCursorHostWindow = window;
		if (hookedCursorHostWindow != null) {
			hookedCursorHostWindow.PreviewMouseMove += HostWindow_CursorWakePreviewMouseMove;
			hookedCursorHostWindow.PreviewMouseDown += HostWindow_CursorWakePreviewMouseActivity;
			hookedCursorHostWindow.Deactivated += HostWindow_CursorWakeDeactivated;
		}
	}

	private void DetachHostWindowWakeHook() {
		if (hookedCursorHostWindow != null) {
			hookedCursorHostWindow.PreviewMouseMove -= HostWindow_CursorWakePreviewMouseMove;
			hookedCursorHostWindow.PreviewMouseDown -= HostWindow_CursorWakePreviewMouseActivity;
			hookedCursorHostWindow.Deactivated -= HostWindow_CursorWakeDeactivated;
			hookedCursorHostWindow = null;
		}
	}

	private void HostWindow_CursorWakePreviewMouseMove(object sender, MouseEventArgs e) =>
		OnPotentialCursorMoveOrButtonActivity(checkScreenDeltaOnly: true);

	private void HostWindow_CursorWakePreviewMouseActivity(object sender, MouseButtonEventArgs e) =>
		RecordCursorActivityAndWake();

	private void HostWindow_CursorWakeDeactivated(object? sender, EventArgs e) =>
		RestoreMediaCursor();

	internal bool IsMediaCursorAutoHidden => isMediaCursorAutoHidden;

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

internal class PostDetailViewModel(
	IVideoControlsService videoControlsService,
	IAppProfileService appProfileService,
	IEventAggregator? eventAggregator = null
) : ViewModelBase, IDisposable {
	private readonly PostDetailPrefetchCoordinator prefetchCoordinator = new();
	private E621UserService? userService;
	private TagListsService? tagListsService;
	private HiddenPostsService? hiddenPostsService;
	private ExemptPostsService? exemptPostsService;
	private ObservableCollection<E621Post>? subscribedVisiblePosts;
	private CancellationTokenSource? reloadDetailCts;
	private bool interactionBusy;
	private bool showNotesSubscribed;
	private bool appSettingsSubscribed;
	private bool isDetailViewActive;
	private bool isRestoringLayout;
	private bool layoutSubscribed;
	private DispatcherTimer? slideshowTimer;
	private readonly Stopwatch slideshowStopwatch = new();
	private DispatcherTimer? pulseResetTimer;

	public PostDetailSessionState? PendingRestoreSession {
		get => GetProperty(() => PendingRestoreSession);
		private set => SetProperty(() => PendingRestoreSession, value);
	}

	public bool IsFavoritePulseActive {
		get => GetProperty(() => IsFavoritePulseActive);
		private set => SetProperty(() => IsFavoritePulseActive, value);
	}

	public bool IsUpvotePulseActive {
		get => GetProperty(() => IsUpvotePulseActive);
		private set => SetProperty(() => IsUpvotePulseActive, value);
	}

	public bool IsDownvotePulseActive {
		get => GetProperty(() => IsDownvotePulseActive);
		private set => SetProperty(() => IsDownvotePulseActive, value);
	}

	private bool isSlideshowRunning;
	public bool IsSlideshowRunning {
		get => isSlideshowRunning;
		set {
			if (isSlideshowRunning == value) {
				return;
			}
			if (value) {
				StartSlideshow();
				if (!isSlideshowRunning) {
					RaisePropertyChanged(() => IsSlideshowRunning);
				}
			} else {
				StopSlideshow();
			}
		}
	}

	public double SlideshowProgress {
		get => GetProperty(() => SlideshowProgress);
		private set => SetProperty(() => SlideshowProgress, value);
	}

	public double SlideshowIntervalSeconds {
		get => GetProperty(() => SlideshowIntervalSeconds);
		set {
			double clamped = Math.Clamp(value, 1, 60);
			if (SetProperty(() => SlideshowIntervalSeconds, clamped)) {
				RaisePropertyChanged(() => SlideshowToolTip);
				RaiseSlideshowIntervalPresets();
				if (IsSlideshowRunning) {
					slideshowStopwatch.Restart();
					SlideshowProgress = 0;
				}
				SaveLayoutPreference();
			}
		}
	}

	public bool IsSlideshowInterval2s => Math.Abs(SlideshowIntervalSeconds - 2) < 0.01;
	public bool IsSlideshowInterval3s => Math.Abs(SlideshowIntervalSeconds - 3) < 0.01;
	public bool IsSlideshowInterval5s => Math.Abs(SlideshowIntervalSeconds - 5) < 0.01;
	public bool IsSlideshowInterval8s => Math.Abs(SlideshowIntervalSeconds - 8) < 0.01;
	public bool IsSlideshowInterval12s => Math.Abs(SlideshowIntervalSeconds - 12) < 0.01;

	private void RaiseSlideshowIntervalPresets() {
		RaisePropertyChanged(() => IsSlideshowInterval2s);
		RaisePropertyChanged(() => IsSlideshowInterval3s);
		RaisePropertyChanged(() => IsSlideshowInterval5s);
		RaisePropertyChanged(() => IsSlideshowInterval8s);
		RaisePropertyChanged(() => IsSlideshowInterval12s);
	}

	public bool SlideshowShuffle {
		get => GetProperty(() => SlideshowShuffle);
		set {
			if (SetProperty(() => SlideshowShuffle, value)) {
				RaisePropertyChanged(() => SlideshowToolTip);
				SaveLayoutPreference();
			}
		}
	}

	public string SlideshowToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			string key = ShortcutUI.FormatPrimary(ShortcutActions.DetailToggleSlideshow);
			string keySuffix = string.IsNullOrEmpty(key) ? string.Empty : $" · {key}";
			string templateKey = IsSlideshowRunning
				? (SlideshowShuffle ? LocKeys.E621_Detail_SlideshowPauseShuffle : LocKeys.E621_Detail_SlideshowPause)
				: (SlideshowShuffle ? LocKeys.E621_Detail_SlideshowStartShuffle : LocKeys.E621_Detail_SlideshowStart);
			return $"{loc.Format(templateKey, SlideshowIntervalSeconds.ToString("0", CultureInfo.InvariantCulture))}{keySuffix}";
		}
	}

	public ObservableCollection<HighlightBadge> MatchedHighlights { get; } = [];
	public ObservableCollection<HighlightBadge> ToolbarPreviewHighlights { get; } = [];

	public int MatchedHighlightCount => MatchedHighlights.Count;
	public bool HasMatchedHighlights => MatchedHighlights.Count > 0;
	public string HighlightButtonToolTip => HasMatchedHighlights
		? LocalizationService.Instance.Format(LocKeys.E621_Detail_HighlightsMatchedToolTip, MatchedHighlightCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_Detail_HighlightsNoneToolTip);

	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();
	public IUIObjectService<UserControl> UserControlService => GetService<ITypedUIObjectService>(nameof(UserControlService)).As<UserControl>();

	public E621Post? Post {
		get => GetProperty(() => Post);
		private set {
			if (PendingRestoreSession != null && (value == null || value.ID != PendingRestoreSession.PostId)) {
				PendingRestoreSession = null;
			}
			CancelReloadDetailCts();
			IsReloadingDetail = false;
			SetProperty(() => Post, value);
			if (value == null) {
				StopSlideshow();
			} else if (IsSlideshowRunning) {
				slideshowStopwatch.Restart();
				SlideshowProgress = 0;
			}
			ClearInteractionPulses();
			IsActiveImageFlippedHorizontal = false;
			IsActiveImageFlippedVertical = false;
			RaisePropertyChanged(() => FileType);
			RaisePropertyChanged(() => DisplayType);
			RaisePropertyChanged(() => IsImageDisplay);
			RaisePropertyChanged(() => HasNotes);
			IsLoadingNotes = false;
			RaisePropertyChanged(() => IsCurrentPostSelected);
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
			RefreshHighlights();
			copyPostUrlCommand?.RaiseCanExecuteChanged();
			openPostInBrowserCommand?.RaiseCanExecuteChanged();
			reverseSearchSauceNaoCommand?.RaiseCanExecuteChanged();
			reverseSearchE621IqdbCommand?.RaiseCanExecuteChanged();
			reverseSearchGoogleLensCommand?.RaiseCanExecuteChanged();
			reverseSearchYandexCommand?.RaiseCanExecuteChanged();
			downloadPostCommand?.RaiseCanExecuteChanged();
			openDownloadedFileCommand?.RaiseCanExecuteChanged();
			revealDownloadedFileCommand?.RaiseCanExecuteChanged();
			reloadPostDetailCommand?.RaiseCanExecuteChanged();
			toggleExemptPostCommand?.RaiseCanExecuteChanged();
			toggleHidePostCommand?.RaiseCanExecuteChanged();
			RaisePropertyChanged(() => IsCurrentPostExempt);
			RaisePropertyChanged(() => ExemptPostMenuHeader);
			RaisePropertyChanged(() => IsCurrentPostHidden);
			RaisePropertyChanged(() => HidePostMenuHeader);
			RaiseInteractionCommands();
			RefreshPrefetch();
		}
	}

	public bool IsCurrentPostSelected {
		get => ParentViewModel?.IsPostSelected(Post) == true;
		set {
			ParentViewModel?.SetPostSelected(Post, value);
			RaisePropertyChanged(() => IsCurrentPostSelected);
		}
	}

	public bool IsCurrentPostDownloaded => ParentViewModel?.IsPostDownloaded(Post) == true;

	public IVideoControlsService VideoControlsService { get; } = videoControlsService;


	public E621FileType FileType => Post?.GetFileType() ?? E621FileType.Unknown;

	public PostDisplayType DisplayType => FileType.GetPostDisplayType();

	public bool IsImageDisplay => DisplayType == PostDisplayType.Image;

	public ImageFitMode ImageFitMode {
		get => GetProperty(() => ImageFitMode);
		set {
			ImageFitMode normalized = Enum.IsDefined(value) ? value : ImageFitMode.FitWindow;
			if (SetProperty(() => ImageFitMode, normalized)) {
				RaiseImageViewModeProperties();
				SaveLayoutPreference();
			}
		}
	}

	public bool IsFitWindowMode => ImageFitMode == ImageFitMode.FitWindow;
	public bool IsFitWidthMode => ImageFitMode == ImageFitMode.FitWidth;
	public bool IsActualSizeMode => ImageFitMode == ImageFitMode.ActualSize;

	public bool IsActiveImageFlippedHorizontal {
		get => GetProperty(() => IsActiveImageFlippedHorizontal);
		private set {
			if (SetProperty(() => IsActiveImageFlippedHorizontal, value)) {
				RaisePropertyChanged(() => IsImageViewModeActive);
			}
		}
	}

	public bool IsActiveImageFlippedVertical {
		get => GetProperty(() => IsActiveImageFlippedVertical);
		private set {
			if (SetProperty(() => IsActiveImageFlippedVertical, value)) {
				RaisePropertyChanged(() => IsImageViewModeActive);
			}
		}
	}

	public bool IsImageViewModeActive =>
		ImageFitMode != ImageFitMode.FitWindow || IsActiveImageFlippedHorizontal || IsActiveImageFlippedVertical;

	public IconNameEnum ImageViewModeIcon =>
		ImageFitMode == ImageFitMode.FitWidth ? IconNameEnum.AutoFitWidth_Regular : IconNameEnum.ZoomFit_Regular;

	public string FitWindowShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageFitToWindow);
	public string FitWidthShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageFitWidth);
	public string ActualSizeShortcutText => ShortcutUI.FormatPrimary(ShortcutActions.ImageActualSize);

	public string ImageViewModeToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			string modeName = loc.GetEnumDisplay(ImageFitMode);
			return $"{loc.GetString(LocKeys.E621_Detail_ImageViewMode)} · {modeName}";
		}
	}

	internal void NotifyActiveImageFlipChanged(bool flippedHorizontal, bool flippedVertical) {
		IsActiveImageFlippedHorizontal = flippedHorizontal;
		IsActiveImageFlippedVertical = flippedVertical;
	}

	private void RaiseImageViewModeProperties() {
		RaisePropertyChanged(() => IsFitWindowMode);
		RaisePropertyChanged(() => IsFitWidthMode);
		RaisePropertyChanged(() => IsActualSizeMode);
		RaisePropertyChanged(() => IsImageViewModeActive);
		RaisePropertyChanged(() => ImageViewModeIcon);
		RaisePropertyChanged(() => ImageViewModeToolTip);
		RaisePropertyChanged(() => FitWindowShortcutText);
		RaisePropertyChanged(() => FitWidthShortcutText);
		RaisePropertyChanged(() => ActualSizeShortcutText);
	}

	private DelegateCommand<string?>? setImageFitModeCommand;
	public IDelegateCommand SetImageFitModeCommand => setImageFitModeCommand ??= new(param => {
		if (Enum.TryParse(param, ignoreCase: true, out ImageFitMode mode)) {
			ImageFitMode = mode;
			if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
				switch (mode) {
					case ImageFitMode.FitWidth:
						displayer.ImageViewer.FitWidth(alignTop: true);
						break;
					case ImageFitMode.ActualSize:
						displayer.ActualSize();
						break;
					default:
						displayer.ImageViewer.FitToWindow();
						break;
				}
			}
		}
	});

	private DelegateCommand? toggleImageFlipHorizontalCommand;
	public IDelegateCommand ToggleImageFlipHorizontalCommand => toggleImageFlipHorizontalCommand ??= new(() => {
		if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
			displayer.ToggleFlipHorizontal();
		}
	});

	private DelegateCommand? toggleImageFlipVerticalCommand;
	public IDelegateCommand ToggleImageFlipVerticalCommand => toggleImageFlipVerticalCommand ??= new(() => {
		if (UserControlService?.Object is { } root && FindVisualChild<ImageDisplayer>(root) is { } displayer) {
			displayer.ToggleFlipVertical();
		}
	});

	public GridDefinitionModel LeftSideGrid { get; } = new(true, 150, new GridLength(220, GridUnitType.Pixel));
	public GridDefinitionModel RightSideGrid { get; } = new(false, 150, new GridLength(300, GridUnitType.Pixel));

	private E621MainViewModel? subscribedMainViewModel;

	internal E621MainViewModel? MainViewModel => subscribedMainViewModel ?? ParentViewModel?.TabItem?.ParentViewModel;

	public bool IsImmersiveFullScreen => MainViewModel?.IsImmersiveFullScreen == true;

	public bool? LeftPanelExpandedOverride => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowLeftPanel : null;

	public bool? RightPanelExpandedOverride => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowRightPanel : null;

	public bool EffectiveLeftPanelExpanded => LeftPanelExpandedOverride ?? LeftSideGrid.IsExpanded;

	public bool EffectiveRightPanelExpanded => RightPanelExpandedOverride ?? RightSideGrid.IsExpanded;

	public bool ShowSlidePanel {
		get => GetProperty(() => ShowSlidePanel);
		set {
			if (SetProperty(() => ShowSlidePanel, value)) {
				RaisePropertyChanged(() => EffectiveShowSlidePanel);
				SaveLayoutPreference();
			}
		}
	}

	public bool EffectiveShowSlidePanel {
		get => MainViewModel is { IsImmersiveFullScreen: true } main ? main.ImmersiveShowSlidePanel : ShowSlidePanel;
		set {
			if (MainViewModel is { IsImmersiveFullScreen: true } main) {
				main.ImmersiveShowSlidePanel = value;
			} else {
				ShowSlidePanel = value;
			}
		}
	}

	public int RightDockTabIndex {
		get => GetProperty(() => RightDockTabIndex);
		set {
			int clamped = Math.Clamp(value, 0, 2);
			if (SetProperty(() => RightDockTabIndex, clamped)) {
				SaveLayoutPreference();
			}
		}
	}

	public bool HasNotes => Post?.HasNotes == true;

	public bool IsLoadingNotes {
		get => GetProperty(() => IsLoadingNotes);
		set {
			if (SetProperty(() => IsLoadingNotes, value)) {
				RaisePropertyChanged(() => NotesToggleToolTip);
			}
		}
	}

	public string NotesToggleToolTip => LocalizationService.Instance.GetString(
		IsLoadingNotes ? LocKeys.E621_Detail_NotesLoading : LocKeys.E621_Detail_NotesToggleShowHide);

	public bool ShowNotes {
		get => AppSettingsService.Instance.Model.ShowImageNotes;
		set {
			if (AppSettingsService.Instance.Model.ShowImageNotes == value) {
				return;
			}

			AppSettingsService.Instance.Model.ShowImageNotes = value;
			AppSettingsService.Instance.SaveSettings();
			RaisePropertyChanged(() => ShowNotes);
			ImageDisplayer.NotifyShowNotesPreferenceChanged();
		}
	}

	public PostsViewModel? ParentViewModel {
		get => GetProperty(() => ParentViewModel);
		private set => SetProperty(() => ParentViewModel, value);
	}

	protected override void OnInitializeInRuntime() {
		base.OnInitializeInRuntime();
		if (appProfileService?.Model != null) {
			ApplyLayoutState(appProfileService.Model.PostDetailLayout);
		}
		AttachLayoutListeners();
		AttachAppSettingsListener();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	internal void SetDetailViewActive(bool isActive) {
		if (isDetailViewActive == isActive) {
			return;
		}
		isDetailViewActive = isActive;
		RefreshPrefetch();
	}

	private void AttachAppSettingsListener() {
		if (!appSettingsSubscribed && eventAggregator != null) {
			appSettingsSubscribed = true;
			eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		}
	}

	private void DetachAppSettingsListener() {
		if (appSettingsSubscribed && eventAggregator != null) {
			appSettingsSubscribed = false;
			eventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(RefreshPrefetchForSettingsChange, DispatcherPriority.Background);
			return;
		}
		RefreshPrefetchForSettingsChange();
	}

	private void RefreshPrefetchForSettingsChange() {
		if (isDetailViewActive && Post != null) {
			RefreshPrefetch();
		} else {
			prefetchCoordinator.RefreshForSettingsChange();
		}
	}

	private void AttachVisiblePostsListener(ObservableCollection<E621Post>? collection) {
		DetachVisiblePostsListener();
		subscribedVisiblePosts = collection;
		if (subscribedVisiblePosts != null) {
			subscribedVisiblePosts.CollectionChanged += OnVisiblePostsCollectionChanged;
		}
	}

	private void DetachVisiblePostsListener() {
		if (subscribedVisiblePosts != null) {
			subscribedVisiblePosts.CollectionChanged -= OnVisiblePostsCollectionChanged;
			subscribedVisiblePosts = null;
		}
	}

	private void OnVisiblePostsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshPrefetch();

	private bool ShouldSkipPrefetch(E621Post candidate) {
		if (tagListsService != null && tagListsService.Evaluate(candidate).IsBlacklisted && !tagListsService.IsRevealed(candidate.ID)) {
			return true;
		}
		return false;
	}

	private void RefreshPrefetch() {
		if (!isDetailViewActive || Post is not { } currentPost || ParentViewModel is not { } postsVm) {
			prefetchCoordinator.Update(Post, null, wrapAround: false, isViewActive: false, shouldSkip: null);
			return;
		}

		IList<E621Post> nav = postsVm.NavigationPosts;
		IReadOnlyList<E621Post> list = nav as IReadOnlyList<E621Post> ?? [.. nav];
		bool wrapAround = !postsVm.IsInfiniteScrollMode;
		prefetchCoordinator.Update(currentPost, list, wrapAround, isViewActive: true, ShouldSkipPrefetch);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RaisePropertyChanged(() => SlideshowToolTip);
		RaisePropertyChanged(() => HighlightButtonToolTip);
		RaisePropertyChanged(() => NotesToggleToolTip);
		RaisePropertyChanged(() => ReloadPostToolTip);
		RaisePropertyChanged(() => ExemptPostMenuHeader);
		RaisePropertyChanged(() => HidePostMenuHeader);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
		RaisePropertyChanged(() => ImageViewModeToolTip);
		RaisePropertyChanged(() => FitWindowShortcutText);
		RaisePropertyChanged(() => FitWidthShortcutText);
		RaisePropertyChanged(() => ActualSizeShortcutText);
	}

	private void AttachLayoutListeners() {
		if (layoutSubscribed) {
			return;
		}
		layoutSubscribed = true;
		LeftSideGrid.PropertyChanged += OnSideGridPropertyChanged;
		RightSideGrid.PropertyChanged += OnSideGridPropertyChanged;
	}

	private void DetachLayoutListeners() {
		if (!layoutSubscribed) {
			return;
		}
		layoutSubscribed = false;
		LeftSideGrid.PropertyChanged -= OnSideGridPropertyChanged;
		RightSideGrid.PropertyChanged -= OnSideGridPropertyChanged;
	}

	private void OnSideGridPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(GridDefinitionModel.IsExpanded)) {
			RaisePropertyChanged(() => EffectiveLeftPanelExpanded);
			RaisePropertyChanged(() => EffectiveRightPanelExpanded);
			SaveLayoutPreference();
		} else if (e.PropertyName == nameof(GridDefinitionModel.LastSize)) {
			SaveLayoutPreference();
		}
	}

	internal void ApplyLayoutState(PostDetailLayoutState? layout) {
		if (layout == null) {
			return;
		}

		isRestoringLayout = true;
		try {
			double leftWidth = Math.Clamp(double.IsFinite(layout.LeftSideWidth) ? layout.LeftSideWidth : 220, 150, 300);
			double rightWidth = Math.Clamp(double.IsFinite(layout.RightSideWidth) ? layout.RightSideWidth : 300, 150, 500);
			LeftSideGrid.LastSize = new GridLength(leftWidth, GridUnitType.Pixel);
			LeftSideGrid.IsExpanded = layout.LeftSideExpanded;
			RightSideGrid.LastSize = new GridLength(rightWidth, GridUnitType.Pixel);
			RightSideGrid.IsExpanded = layout.RightSideExpanded;
			ShowSlidePanel = layout.ShowSlidePanel;
			RightDockTabIndex = Math.Clamp(layout.RightDockTabIndex, 0, 2);
			SlideshowIntervalSeconds = Math.Clamp(double.IsFinite(layout.SlideshowIntervalSeconds) ? layout.SlideshowIntervalSeconds : 5, 1, 60);
			SlideshowShuffle = layout.SlideshowShuffle;
			ImageFitMode = Enum.IsDefined(layout.ImageFitMode) ? layout.ImageFitMode : ImageFitMode.FitWindow;
		} finally {
			isRestoringLayout = false;
		}
	}

	internal PostDetailLayoutState CaptureLayoutState() => new() {
		LeftSideExpanded = LeftSideGrid.IsExpanded,
		LeftSideWidth = LeftSideGrid.LastSize.IsAbsolute ? Math.Clamp(LeftSideGrid.LastSize.Value, 150, 300) : 220,
		RightSideExpanded = RightSideGrid.IsExpanded,
		RightSideWidth = RightSideGrid.LastSize.IsAbsolute ? Math.Clamp(RightSideGrid.LastSize.Value, 150, 500) : 300,
		ShowSlidePanel = ShowSlidePanel,
		RightDockTabIndex = Math.Clamp(RightDockTabIndex, 0, 2),
		SlideshowIntervalSeconds = SlideshowIntervalSeconds,
		SlideshowShuffle = SlideshowShuffle,
		ImageFitMode = ImageFitMode,
	};

	private void SaveLayoutPreference() {
		if (isRestoringLayout) {
			return;
		}

		appProfileService.Model.PostDetailLayout = CaptureLayoutState();
		appProfileService.ScheduleSave();
	}

	internal void SetPendingRestoreSession(PostDetailSessionState? session) {
		PendingRestoreSession = session;
		if (session?.Layout != null) {
			ApplyLayoutState(session.Layout);
		}
	}

	internal PostDetailSessionState? CaptureDetailSessionState() {
		if (Post is not { } post) {
			return null;
		}

		long? videoPosMs = null;
		ImageViewportState? imageViewport = null;

		UserControl? root = UserControlService?.Object;
		if (root != null) {
			if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer) {
				videoPosMs = videoDisplayer.CapturePositionMs(post.ID);
			}
			if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer) {
				imageViewport = imageDisplayer.CaptureViewport(post.ID);
			}
		}

		if (videoPosMs == null && PendingRestoreSession is { } pendingVideo && pendingVideo.PostId == post.ID) {
			videoPosMs = pendingVideo.VideoPositionMs;
		}
		if (imageViewport == null && PendingRestoreSession is { } pendingImage && pendingImage.PostId == post.ID) {
			imageViewport = pendingImage.ImageViewport;
		}

		return new PostDetailSessionState {
			PostId = post.ID,
			VideoPositionMs = videoPosMs,
			ImageViewport = imageViewport,
			Layout = CaptureLayoutState(),
		};
	}

	private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is T match) {
				return match;
			}
			if (FindVisualChild<T>(child) is { } found) {
				return found;
			}
		}
		return null;
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);

		if (ParentViewModel is not null) {
			ParentViewModel.DetachDetailViewModel(this);
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
		}

		DetachUserService();
		DetachTagListsService();
		DetachMainViewModel();
		DetachVisiblePostsListener();

		Post = null;

		if (parentViewModel is not PostsViewModel postsViewModel) {
			ParentViewModel = null;
			return;
		}

		ParentViewModel = postsViewModel;
		AttachMainViewModel(postsViewModel.TabItem?.ParentViewModel);
		AttachUserService();
		AttachTagListsService();
		AttachShowNotesPreference();
		AttachVisiblePostsListener(postsViewModel.VisiblePosts);
		ParentViewModel.AttachDetailViewModel(this);
		ParentViewModel.CurrentPostChanged += PostsViewModel_CurrentPostChanged;
		ParentViewModel.SelectionChanged += PostsViewModel_SelectionChanged;
		ParentViewModel.PropertyChanged += ParentViewModel_PropertyChanged;
		Post = postsViewModel.CurrentPost;
		RefreshHighlights();
		RaiseInteractionCommands();
		RefreshPrefetch();
		if (Post != null) {
			Focus();
		}
	}

	private void AttachShowNotesPreference() {
		if (!showNotesSubscribed) {
			showNotesSubscribed = true;
			ImageDisplayer.ShowNotesPreferenceChanged += OnShowNotesPreferenceChanged;
		}
	}

	private void DetachShowNotesPreference() {
		if (showNotesSubscribed) {
			showNotesSubscribed = false;
			ImageDisplayer.ShowNotesPreferenceChanged -= OnShowNotesPreferenceChanged;
		}
	}

	private void OnShowNotesPreferenceChanged() => RaisePropertyChanged(() => ShowNotes);

	public void Dispose() {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		isDetailViewActive = false;
		prefetchCoordinator.Dispose();
		StopSlideshow();
		CancelReloadDetailCts();
		pulseResetTimer?.Stop();
		DetachVisiblePostsListener();
		if (ParentViewModel is not null) {
			ParentViewModel.DetachDetailViewModel(this);
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
			ParentViewModel = null;
		}
		DetachUserService();
		DetachTagListsService();
		DetachShowNotesPreference();
		DetachAppSettingsListener();
		DetachMainViewModel();
		DetachLayoutListeners();
		Post = null;
	}

	private void AttachMainViewModel(E621MainViewModel? mainViewModel) {
		DetachMainViewModel();
		subscribedMainViewModel = mainViewModel;
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
		}
		RaiseImmersivePanelProperties();
	}

	private void DetachMainViewModel() {
		if (subscribedMainViewModel != null) {
			subscribedMainViewModel.PropertyChanged -= OnMainViewModelPropertyChanged;
			subscribedMainViewModel = null;
		}
	}

	private void OnMainViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(E621MainViewModel.IsImmersiveFullScreen)
			or nameof(E621MainViewModel.ImmersiveShowLeftPanel)
			or nameof(E621MainViewModel.ImmersiveShowRightPanel)
			or nameof(E621MainViewModel.ImmersiveShowSlidePanel)) {
			RaiseImmersivePanelProperties();
		}
	}

	private void RaiseImmersivePanelProperties() {
		RaisePropertyChanged(() => IsImmersiveFullScreen);
		RaisePropertyChanged(() => LeftPanelExpandedOverride);
		RaisePropertyChanged(() => RightPanelExpandedOverride);
		RaisePropertyChanged(() => EffectiveLeftPanelExpanded);
		RaisePropertyChanged(() => EffectiveRightPanelExpanded);
		RaisePropertyChanged(() => EffectiveShowSlidePanel);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuIcon);
		RaisePropertyChanged(() => ImmersiveFullscreenMenuHeader);
	}

	public IconNameEnum ImmersiveFullscreenMenuIcon =>
		IsImmersiveFullScreen ? IconNameEnum.FullScreenMinimize_Regular : IconNameEnum.FullScreenMaximize_Regular;

	public string ImmersiveFullscreenMenuHeader =>
		LocalizationService.Instance.GetString(IsImmersiveFullScreen ? LocKeys.E621_Main_ExitImmersiveFullscreen : LocKeys.E621_Main_ImmersiveFullscreenMenu);

	private DelegateCommand? toggleImmersiveFullscreenCommand;
	public IDelegateCommand ToggleImmersiveFullscreenCommand => toggleImmersiveFullscreenCommand ??= new(() => MainViewModel?.ToggleImmersiveFullscreen());

	private void AttachTagListsService() {
		if (ParentViewModel == null) {
			return;
		}

		tagListsService = TagListsService.TryGet(ParentViewModel.ModuleType);
		if (tagListsService != null) {
			tagListsService.Changed += OnTagListsChanged;
		}
		hiddenPostsService = HiddenPostsService.TryGet(ParentViewModel.ModuleType);
		if (hiddenPostsService != null) {
			hiddenPostsService.Changed += OnHiddenPostsChanged;
		}
		exemptPostsService = ExemptPostsService.TryGet(ParentViewModel.ModuleType);
		if (exemptPostsService != null) {
			exemptPostsService.Changed += OnExemptPostsChanged;
		}
	}

	private void DetachTagListsService() {
		if (tagListsService != null) {
			tagListsService.Changed -= OnTagListsChanged;
			tagListsService = null;
		}
		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
			hiddenPostsService = null;
		}
		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
			exemptPostsService = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) {
		RefreshHighlights();
		RefreshPrefetch();
	}

	private void OnHiddenPostsChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => IsCurrentPostHidden);
		RaisePropertyChanged(() => HidePostMenuHeader);
		RefreshPrefetch();
	}

	private void OnExemptPostsChanged(object? sender, EventArgs e) {
		RaisePropertyChanged(() => IsCurrentPostExempt);
		RaisePropertyChanged(() => ExemptPostMenuHeader);
		RefreshPrefetch();
	}

	public bool IsCurrentPostExempt => Post != null && ParentViewModel != null && ExemptPostsService.TryGet(ParentViewModel.ModuleType)?.IsExempt(Post.ID) == true;
	public string ExemptPostMenuHeader => LocalizationService.Instance.GetString(
		IsCurrentPostExempt ? LocKeys.E621_Posts_UnexemptPost : LocKeys.E621_Posts_ExemptPost);

	private DelegateCommand? toggleExemptPostCommand;
	public IDelegateCommand ToggleExemptPostCommand => toggleExemptPostCommand ??= new(ToggleExemptPost, () => Post != null && ParentViewModel != null);
	private void ToggleExemptPost() {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.ToggleExemptPostFromDetail(Post);
		}
	}

	public bool IsCurrentPostHidden => Post != null && ParentViewModel != null && HiddenPostsService.TryGet(ParentViewModel.ModuleType)?.IsHidden(Post.ID) == true;
	public string HidePostMenuHeader => LocalizationService.Instance.GetString(
		IsCurrentPostHidden ? LocKeys.E621_Posts_UnhidePost : LocKeys.E621_Posts_HidePost);

	private DelegateCommand? toggleHidePostCommand;
	public IDelegateCommand ToggleHidePostCommand => toggleHidePostCommand ??= new(ToggleHidePost, () => Post != null && ParentViewModel != null);
	private void ToggleHidePost() {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.ToggleHidePostFromDetail(Post);
		}
	}

	private void RefreshHighlights() {
		MatchedHighlights.Clear();
		ToolbarPreviewHighlights.Clear();

		if (Post != null && ParentViewModel != null && TagListsService.TryGet(ParentViewModel.ModuleType) is { } lists) {
			PostTagAppearance appearance = lists.Evaluate(Post);
			foreach (HighlightBadge badge in appearance.Highlights) {
				MatchedHighlights.Add(badge);
				if (ToolbarPreviewHighlights.Count < 3) {
					ToolbarPreviewHighlights.Add(badge);
				}
			}
		}

		RaisePropertyChanged(() => MatchedHighlightCount);
		RaisePropertyChanged(() => HasMatchedHighlights);
		RaisePropertyChanged(() => HighlightButtonToolTip);
	}

	private void AttachUserService() {
		if (ParentViewModel == null || RW.Base.WPF.Extensions.IoC.Container == null) {
			return;
		}

		userService = E621UserService.GetUserService(ParentViewModel.ModuleType);
		userService.LoginChanged += OnLoginChanged;
	}

	private void DetachUserService() {
		userService?.LoginChanged -= OnLoginChanged;
		userService = null;
	}

	private void OnLoginChanged(E621User? user, E621Post? avatar) => RaiseInteractionCommands();

	private void PostsViewModel_CurrentPostChanged(PostsViewModel sender, E621Post? args) {
		Post = args;
		Focus();
	}

	private void PostsViewModel_SelectionChanged(PostsViewModel sender, EventArgs args) => RaisePropertyChanged(() => IsCurrentPostSelected);

	private void ParentViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(PostsViewModel.DownloadIndexVersion)) {
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
			openDownloadedFileCommand?.RaiseCanExecuteChanged();
			revealDownloadedFileCommand?.RaiseCanExecuteChanged();
		} else if (e.PropertyName == nameof(PostsViewModel.CommentsTabRequestVersion)) {
			RaisePropertyChanged(() => CommentsTabRequest);
			EnsureRightDockVisible();
		}
	}

	public int CommentsTabRequest => ParentViewModel?.CommentsTabRequestVersion ?? 0;

	public void EnsureRightDockVisible() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowRightPanel = true;
		} else {
			RightSideGrid.IsExpanded = true;
		}
	}

	public void Focus() {
		if (DispatcherService?.Dispatcher is not { } dispatcher) {
			return;
		}

		void ApplyCenterFocus(bool guardExistingInput) {
			if (UserControlService?.Object is not { IsVisible: true } root || Post == null) {
				return;
			}
			if (guardExistingInput
				&& (ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
					|| LeftHandNavigationHelper.FindOpenContextMenu() != null)) {
				return;
			}

			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(root),
				reclaimFromOwnedWindow: true);

			if (root is PostDetailView detailView) {
				detailView.CenterRegionHost.Focusable = true;
				detailView.CenterRegionHost.Focus();
				Keyboard.Focus(detailView.CenterRegionHost);
			} else {
				root.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}
		}

		_ = dispatcher.BeginInvoke(() => ApplyCenterFocus(guardExistingInput: false), DispatcherPriority.Loaded);
		_ = dispatcher.BeginInvoke(() => ApplyCenterFocus(guardExistingInput: true), DispatcherPriority.Input);
	}


	// Keyboard shortcuts are dispatched centrally by E621ShortcutDispatcher.

	private DelegateCommand? toggleSlideshowCommand;
	public ICommand ToggleSlideshowCommand => toggleSlideshowCommand ??= new DelegateCommand(ToggleSlideshow);
	private void ToggleSlideshow() {
		if (IsSlideshowRunning) {
			StopSlideshow();
		} else {
			StartSlideshow();
		}
	}

	private DelegateCommand<string?>? setSlideshowIntervalCommand;
	public ICommand SetSlideshowIntervalCommand => setSlideshowIntervalCommand ??= new DelegateCommand<string?>(param => {
		if (double.TryParse(param, NumberStyles.Any, CultureInfo.InvariantCulture, out double seconds)) {
			SlideshowIntervalSeconds = seconds;
		}
	});

	private void StartSlideshow() {
		if (Post == null || ParentViewModel == null) {
			return;
		}
		if (SlideshowIntervalSeconds < 1) {
			SlideshowIntervalSeconds = 5;
		}

		slideshowTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
		slideshowTimer.Tick -= OnSlideshowTimerTick;
		slideshowTimer.Tick += OnSlideshowTimerTick;
		slideshowStopwatch.Restart();
		SlideshowProgress = 0;
		isSlideshowRunning = true;
		RaisePropertyChanged(() => IsSlideshowRunning);
		RaisePropertyChanged(() => SlideshowToolTip);
		slideshowTimer.Start();
	}

	private void StopSlideshow() {
		slideshowTimer?.Stop();
		slideshowStopwatch.Stop();
		if (isSlideshowRunning) {
			isSlideshowRunning = false;
			RaisePropertyChanged(() => IsSlideshowRunning);
			RaisePropertyChanged(() => SlideshowToolTip);
		}
		SlideshowProgress = 0;
	}

	private void OnSlideshowTimerTick(object? sender, EventArgs e) {
		if (!IsSlideshowRunning || Post == null || ParentViewModel == null) {
			StopSlideshow();
			return;
		}

		double intervalMs = Math.Max(1000, SlideshowIntervalSeconds * 1000.0);
		double progress = slideshowStopwatch.Elapsed.TotalMilliseconds / intervalMs;
		if (progress < 1.0) {
			SlideshowProgress = progress;
			return;
		}

		SlideshowProgress = 0;
		slideshowStopwatch.Restart();
		AdvanceSlideshow();
	}

	private void AdvanceSlideshow() {
		if (ParentViewModel == null) {
			return;
		}

		if (SlideshowShuffle) {
			IList<E621Post> pool = ParentViewModel.VisiblePosts.Count > 0 ? ParentViewModel.VisiblePosts : ParentViewModel.TabItem.Posts;
			if (pool.Count > 1) {
				E621Post? candidate = null;
				for (int i = 0; i < 6; i++) {
					E621Post pick = pool[Random.Shared.Next(pool.Count)];
					if (Post == null || pick.ID != Post.ID) {
						candidate = pick;
						break;
					}
				}
				candidate ??= pool[Random.Shared.Next(pool.Count)];
				ParentViewModel.ViewPostDetailCommandDirect.Execute(candidate);
				return;
			}
		}

		ParentViewModel.NextPost();
	}

	private void TriggerInteractionPulse(bool favorite = false, bool upvote = false, bool downvote = false) {
		ClearInteractionPulses();
		IsFavoritePulseActive = favorite;
		IsUpvotePulseActive = upvote;
		IsDownvotePulseActive = downvote;

		pulseResetTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
		pulseResetTimer.Tick -= OnPulseResetTick;
		pulseResetTimer.Tick += OnPulseResetTick;
		pulseResetTimer.Stop();
		pulseResetTimer.Start();
	}

	private void OnPulseResetTick(object? sender, EventArgs e) {
		pulseResetTimer?.Stop();
		ClearInteractionPulses();
	}

	private void ClearInteractionPulses() {
		IsFavoritePulseActive = false;
		IsUpvotePulseActive = false;
		IsDownvotePulseActive = false;
	}

	private DelegateCommand? copyPostUrlCommand;
	public IDelegateCommand CopyPostUrlCommand => copyPostUrlCommand ??= new(CopyPostUrl, CanCopyPostUrl);
	private void CopyPostUrl() {
		if (CanCopyPostUrl()) {
			Post!.GetPostLink(ParentViewModel!.ModuleType).CopyToClipboard();
		}
	}
	private bool CanCopyPostUrl() => Post != null && ParentViewModel != null;

	private DelegateCommand? openPostInBrowserCommand;
	public IDelegateCommand OpenPostInBrowserCommand => openPostInBrowserCommand ??= new(OpenPostInBrowser, CanOpenPostInBrowser);
	private void OpenPostInBrowser() {
		if (CanOpenPostInBrowser()) {
			Post!.GetPostLink(ParentViewModel!.ModuleType).OpenInBrowser();
		}
	}
	private bool CanOpenPostInBrowser() => Post != null && ParentViewModel != null;

	private DelegateCommand? reverseSearchSauceNaoCommand;
	public IDelegateCommand ReverseSearchSauceNaoCommand => reverseSearchSauceNaoCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.SauceNao), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchE621IqdbCommand;
	public IDelegateCommand ReverseSearchE621IqdbCommand => reverseSearchE621IqdbCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.E621Iqdb), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchGoogleLensCommand;
	public IDelegateCommand ReverseSearchGoogleLensCommand => reverseSearchGoogleLensCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.GoogleLens), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchYandexCommand;
	public IDelegateCommand ReverseSearchYandexCommand => reverseSearchYandexCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.Yandex), CanReverseSearchCurrentPost);

	private void ExecuteReverseSearch(ReverseImageSearchEngine engine) =>
		ReverseImageSearchHelper.OpenInBrowser(engine, Post, msg => ParentViewModel?.TabItem.ParentViewModel.ShowToast(msg));

	private bool CanReverseSearchCurrentPost() => ReverseImageSearchHelper.HasSearchableImageUrl(Post);

	private DelegateCommand? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost() {
		if (CanDownloadPost()) {
			ParentViewModel!.DownloadPostCommand.Execute(Post);
		}
	}
	private bool CanDownloadPost() => Post != null && ParentViewModel?.DownloadPostCommand.CanExecute(Post) == true;

	private DelegateCommand? openDownloadedFileCommand;
	public IDelegateCommand OpenDownloadedFileCommand => openDownloadedFileCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.OpenDownloadedFileCommand.Execute(Post);
		}
	}, () => IsCurrentPostDownloaded);

	private DelegateCommand? revealDownloadedFileCommand;
	public IDelegateCommand RevealDownloadedFileCommand => revealDownloadedFileCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.RevealDownloadedFileCommand.Execute(Post);
		}
	}, () => IsCurrentPostDownloaded);

	public bool IsReloadingDetail {
		get => GetProperty(() => IsReloadingDetail);
		private set {
			if (SetProperty(() => IsReloadingDetail, value)) {
				RaisePropertyChanged(() => ReloadPostToolTip);
				reloadPostDetailCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public string ReloadPostToolTip => LocalizationService.Instance.GetString(
		IsReloadingDetail ? LocKeys.E621_Detail_ReloadingPost : LocKeys.E621_Detail_ReloadPost);

	private AsyncCommand? reloadPostDetailCommand;
	public IDelegateCommand ReloadPostDetailCommand => reloadPostDetailCommand ??= new AsyncCommand(ReloadPostDetailAsync, CanReloadPostDetail);
	private bool CanReloadPostDetail() => !IsReloadingDetail && Post is { ID: > 0 } && ParentViewModel != null;

	private void CancelReloadDetailCts() {
		if (reloadDetailCts is { } oldCts) {
			reloadDetailCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	internal async Task ReloadPostDetailAsync() {
		if (!CanReloadPostDetail() || Post is not { ID: > 0 } targetPost || ParentViewModel is not { } postsVm) {
			return;
		}

		CancelReloadDetailCts();
		CancellationTokenSource cts = new();
		reloadDetailCts = cts;
		IsReloadingDetail = true;

		try {
			E621Post? fresh = await E621API.GetAPI(postsVm.ModuleType).GetPostAsync(targetPost.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, targetPost)) {
				return;
			}

			if (fresh != null) {
				ApplyFreshPostMetadata(targetPost, fresh, reloadDockTabs: true, reloadMedia: true);
				postsVm.TabItem.ParentViewModel.ShowToast(
					LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadedPostToast, targetPost.ID));
			} else {
				ReloadActiveMediaAndDockFallback();
			}
		} catch (OperationCanceledException) {
		} catch {
			if (!cts.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				ReloadActiveMediaAndDockFallback();
				postsVm.TabItem.ParentViewModel.ShowToast(
					LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadPostFailedToast, targetPost.ID));
			}
		} finally {
			if (ReferenceEquals(reloadDetailCts, cts)) {
				reloadDetailCts = null;
				IsReloadingDetail = false;
			}
			cts.Dispose();
		}
	}

	internal void ApplyFreshPostMetadata(E621Post targetPost, E621Post fresh, bool reloadDockTabs, bool reloadMedia) {
		targetPost.ApplyRefreshedFrom(fresh);
		RaisePropertyChanged(() => FileType);
		RaisePropertyChanged(() => DisplayType);
		RaisePropertyChanged(() => IsImageDisplay);
		RaisePropertyChanged(() => HasNotes);
		RefreshHighlights();
		RaiseInteractionCommands();
		ParentViewModel?.SyncCardsWithTagLists();

		UserControl? root = UserControlService?.Object;
		if (root != null) {
			if (reloadMedia) {
				if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer && imageDisplayer.ReloadCommand.CanExecute(null)) {
					imageDisplayer.ReloadCommand.Execute(null);
				}
				if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer && videoDisplayer.ReloadCommand.CanExecute(null)) {
					videoDisplayer.ReloadCommand.Execute(null);
				}
			}
			if (FindVisualChild<PostDetailDockView>(root) is { } dockView) {
				dockView.RefreshFromCurrentPostMetadata(reloadDockTabs);
			}
		}
	}

	private void ReloadActiveMediaAndDockFallback() {
		UserControl? root = UserControlService?.Object;
		if (root == null) {
			return;
		}
		if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer && imageDisplayer.ReloadCommand.CanExecute(null)) {
			imageDisplayer.ReloadCommand.Execute(null);
		}
		if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer && videoDisplayer.ReloadCommand.CanExecute(null)) {
			videoDisplayer.ReloadCommand.Execute(null);
		}
		if (FindVisualChild<PostDetailDockView>(root) is { } dockView) {
			dockView.RefreshFromCurrentPostMetadata(reloadRelationsAndComments: true);
		}
	}

	private DelegateCommand? toggleLeftPanelCommand;
	public IDelegateCommand ToggleLeftPanelCommand => toggleLeftPanelCommand ??= new(ToggleLeftPanel);
	private void ToggleLeftPanel() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowLeftPanel = !main.ImmersiveShowLeftPanel;
		} else {
			LeftSideGrid.IsExpanded = !LeftSideGrid.IsExpanded;
		}
	}

	private DelegateCommand? toggleRightPanelCommand;
	public IDelegateCommand ToggleRightPanelCommand => toggleRightPanelCommand ??= new(ToggleRightPanel);
	private void ToggleRightPanel() {
		if (MainViewModel is { IsImmersiveFullScreen: true } main) {
			main.ImmersiveShowRightPanel = !main.ImmersiveShowRightPanel;
		} else {
			RightSideGrid.IsExpanded = !RightSideGrid.IsExpanded;
		}
	}

	public void ToggleSlidePanel() => EffectiveShowSlidePanel = !EffectiveShowSlidePanel;

	private DelegateCommand<HighlightBadge?>? searchHighlightRuleCommand;
	public IDelegateCommand SearchHighlightRuleCommand => searchHighlightRuleCommand ??= new(SearchHighlightRule, b => b is { HasSearchableTags: true });
	private void SearchHighlightRule(HighlightBadge? badge) {
		if (badge is { Tags.Count: > 0 }) {
			string[] searchTokens = TagMatcher.ToE621SearchTokens(badge.Tags);
			if (searchTokens.Length > 0) {
				ParentViewModel?.TabItem.ParentViewModel.SearchSubmit(searchTokens);
			}
		}
	}

	private DelegateCommand<HighlightBadge?>? editHighlightRuleCommand;
	public IDelegateCommand EditHighlightRuleCommand => editHighlightRuleCommand ??= new(EditHighlightRule, b => b != null);
	private void EditHighlightRule(HighlightBadge? badge) {
		if (badge != null) {
			ParentViewModel?.TabItem.ParentViewModel.ShowTagsManagementHighlight(badge.GroupId, badge.RuleId);
		}
	}

	private DelegateCommand? openHighlightManagementCommand;
	public IDelegateCommand OpenHighlightManagementCommand => openHighlightManagementCommand ??= new(OpenHighlightManagement);
	private void OpenHighlightManagement() => ParentViewModel?.TabItem.ParentViewModel.ShowTagsManagementHighlight();

	private AsyncCommand? toggleFavoriteCommand;
	public IDelegateCommand ToggleFavoriteCommand => toggleFavoriteCommand ??= new AsyncCommand(ToggleFavoriteAsync, CanInteract);

	private AsyncCommand? voteUpCommand;
	public IDelegateCommand VoteUpCommand => voteUpCommand ??= new AsyncCommand(() => VoteAsync(1), CanInteract);

	private AsyncCommand? voteDownCommand;
	public IDelegateCommand VoteDownCommand => voteDownCommand ??= new AsyncCommand(() => VoteAsync(-1), CanInteract);

	private bool CanInteract() => !interactionBusy && Post != null && ParentViewModel != null && PostInteractionService.IsLoggedIn(ParentViewModel.ModuleType);

	private async Task ToggleFavoriteAsync() {
		if (!CanInteract()) {
			return;
		}

		bool willFavorite = !Post!.IsFavorited;
		if (willFavorite) {
			TriggerInteractionPulse(favorite: true);
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.ToggleFavoriteAsync(Post!, ParentViewModel!.ModuleType)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_FavoriteFailedToast));
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private async Task VoteAsync(int score) {
		if (!CanInteract()) {
			return;
		}

		if (score > 0 && !Post!.HasVotedUp) {
			TriggerInteractionPulse(upvote: true);
		} else if (score < 0 && !Post!.HasVotedDown) {
			TriggerInteractionPulse(downvote: true);
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.VotePostAsync(Post!, ParentViewModel!.ModuleType, score)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_VoteFailedToast));
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private void RaiseInteractionCommands() {
		toggleFavoriteCommand?.RaiseCanExecuteChanged();
		voteUpCommand?.RaiseCanExecuteChanged();
		voteDownCommand?.RaiseCanExecuteChanged();
	}

}
