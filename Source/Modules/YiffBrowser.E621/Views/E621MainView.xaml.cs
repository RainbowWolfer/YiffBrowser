using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

public partial class E621MainView : UserControl {
	private const double ImmersiveExitHotzoneWidth = 96.0;
	private const double ImmersiveExitHotzoneHeight = 64.0;
	private const double ImmersiveExitPopupRightInset = 52.0;
	private const double ImmersiveExitPopupTopInset = 8.0;

	private const int GwlExStyle = -20;
	private const long WsExNoActivate = 0x08000000L;
	private const int WmMouseActivate = 0x0021;
	private const nint MaNoActivate = 3;

	private readonly E621ShortcutDispatcher shortcutDispatcher;
	private Window? hostWindow;
	private System.Windows.Interop.HwndSource? hookedImmersiveExitSource;
	private DispatcherTimer? immersiveExitHideTimer;
	private DateTime immersiveExitProtectedUntilUtc = DateTime.MinValue;

	[StructLayout(LayoutKind.Sequential)]
	private struct Win32Point {
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Win32Point lpPoint);

	[DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
	private static extern int GetWindowLong32(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
	private static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
	private static extern int SetWindowLong32(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
	private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

	private static nint GetWindowLongAuto(nint hWnd, int nIndex) =>
		IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);

	private static nint SetWindowLongAuto(nint hWnd, int nIndex, nint dwNewLong) =>
		IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, (int)dwNewLong);

	public E621MainView(ViewParameter viewParameter) {
		InitializeComponent();

		shortcutDispatcher = new E621ShortcutDispatcher(this);

		E621MainViewModel viewModel = IoC.Resolve<E621MainViewModel>()!;
		viewModel.Initialize(viewParameter);
		DataContext = viewModel;
		HandyControl.Controls.ConfettiCannon.SetToken(ConfettiContainer, viewModel.ConfettiToken);
		viewModel.PropertyChanged += ViewModel_PropertyChanged;
		viewModel.EditTabTagsRequested += ViewModel_EditTabTagsRequested;
		viewModel.CloseEditTabTagsRequested += ViewModel_CloseEditTabTagsRequested;
		EnsureTabOverview(viewModel);

		MainRoot.SizeChanged += MainRoot_SizeChanged;
		ImmersiveExitPopup.Opened += ImmersiveExitPopup_Opened;
		ImmersiveExitPopup.Closed += ImmersiveExitPopup_Closed;
		Loaded += E621MainView_Loaded;
		Unloaded += E621MainView_Unloaded;
	}

	private void E621MainView_Loaded(object sender, RoutedEventArgs e) {
		DetachHostWindow();
		VideoDisplayer.ForwardedPointerActivity -= OnForwardedVideoPointerActivity;
		VideoDisplayer.ForwardedPointerActivity += OnForwardedVideoPointerActivity;
		if (Window.GetWindow(this) is { } window) {
			hostWindow = window;
			hostWindow.Deactivated += HostWindow_Deactivated;
			hostWindow.LocationChanged += HostWindow_LocationChanged;
			hostWindow.PreviewMouseMove += HostWindow_PreviewMouseMove;
			hostWindow.PreviewMouseDown += HostWindow_PreviewMouseDown;
			hostWindow.PreviewTouchDown += HostWindow_PreviewTouchDown;
			if (hostWindow is WindowBase windowBase) {
				windowBase.FullScreenChanged += HostWindow_FullScreenChanged;
				windowBase.ImmersiveFullScreenChanged += HostWindow_ImmersiveFullScreenChanged;
				if (DataContext is E621MainViewModel vm) {
					vm.SyncFullScreenState(windowBase);
				}
			}
			shortcutDispatcher.Attach(window);
		}
	}

	private void E621MainView_Unloaded(object sender, RoutedEventArgs e) {
		VideoDisplayer.ForwardedPointerActivity -= OnForwardedVideoPointerActivity;
		HideImmersiveExitPopup();
		DetachImmersiveExitNoActivateHook();
		DetachHostWindow();
		EditTabTagsPopup.IsOpen = false;
		shortcutDispatcher.Detach();
	}

	private void ImmersiveExitPopup_Opened(object? sender, EventArgs e) {
		DetachImmersiveExitNoActivateHook();
		if (PresentationSource.FromVisual(ImmersiveExitPopupBorder) is System.Windows.Interop.HwndSource { Handle: not 0, IsDisposed: false } source) {
			hookedImmersiveExitSource = source;
			hookedImmersiveExitSource.AddHook(ImmersiveExitPopupWndProc);
			nint exStyle = GetWindowLongAuto(source.Handle, GwlExStyle);
			if (((long)exStyle & WsExNoActivate) == 0) {
				SetWindowLongAuto(source.Handle, GwlExStyle, (nint)((long)exStyle | WsExNoActivate));
			}
		}
	}

	private void ImmersiveExitPopup_Closed(object? sender, EventArgs e) =>
		DetachImmersiveExitNoActivateHook();

	private void DetachImmersiveExitNoActivateHook() {
		if (hookedImmersiveExitSource != null) {
			hookedImmersiveExitSource.RemoveHook(ImmersiveExitPopupWndProc);
			hookedImmersiveExitSource = null;
		}
	}

	private static nint ImmersiveExitPopupWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) {
		if (msg == WmMouseActivate) {
			handled = true;
			return MaNoActivate;
		}
		return 0;
	}

	private void DetachHostWindow() {
		if (hostWindow != null) {
			hostWindow.Deactivated -= HostWindow_Deactivated;
			hostWindow.LocationChanged -= HostWindow_LocationChanged;
			hostWindow.PreviewMouseMove -= HostWindow_PreviewMouseMove;
			hostWindow.PreviewMouseDown -= HostWindow_PreviewMouseDown;
			hostWindow.PreviewTouchDown -= HostWindow_PreviewTouchDown;
			if (hostWindow is WindowBase windowBase) {
				windowBase.FullScreenChanged -= HostWindow_FullScreenChanged;
				windowBase.ImmersiveFullScreenChanged -= HostWindow_ImmersiveFullScreenChanged;
			}
			hostWindow = null;
		}
	}

	private void HostWindow_FullScreenChanged(object? sender, bool isFullScreen) {
		if (DataContext is E621MainViewModel vm && sender is WindowBase windowBase) {
			vm.SyncFullScreenState(windowBase);
		} else if (DataContext is E621MainViewModel fallbackVm) {
			fallbackVm.IsFullScreen = isFullScreen;
			if (!isFullScreen) {
				fallbackVm.IsImmersiveFullScreen = false;
			}
		}
	}

	private void HostWindow_ImmersiveFullScreenChanged(object? sender, bool isImmersive) {
		if (DataContext is E621MainViewModel vm && sender is WindowBase windowBase) {
			vm.SyncFullScreenState(windowBase);
		} else if (DataContext is E621MainViewModel fallbackVm) {
			fallbackVm.IsImmersiveFullScreen = isImmersive;
		}
		if (!isImmersive) {
			HideImmersiveExitPopup();
		}
	}

	private void HostWindow_Deactivated(object? sender, EventArgs e) {
		HideImmersiveExitPopup();
		HostWindow_DismissEditTabPopup(sender, e);
	}

	private void HostWindow_LocationChanged(object? sender, EventArgs e) {
		if (ImmersiveExitPopup.IsOpen) {
			UpdateImmersiveExitPopupOffset();
		}
		HostWindow_DismissEditTabPopup(sender, e);
	}

	private void HostWindow_DismissEditTabPopup(object? sender, EventArgs e) {
		if (EditTabTagsPopup.IsOpen) {
			EditTabTagsPopup.IsOpen = false;
		}
	}

	private void ViewModel_EditTabTagsRequested(PostTabItem tab) {
		if (DataContext is not E621MainViewModel viewModel) {
			return;
		}

		EditTabTagsPopup.IsOpen = false;

		(UIElement anchor, PlacementMode placement, double hOffset, double vOffset) = ResolveEditTabAnchor(viewModel, tab);
		EditTabTagsPopup.PlacementTarget = anchor;
		EditTabTagsPopup.Placement = placement;
		EditTabTagsPopup.HorizontalOffset = hOffset;
		EditTabTagsPopup.VerticalOffset = vOffset;

		Dispatcher.BeginInvoke(() => {
			if (!viewModel.Tabs.Contains(tab)) {
				return;
			}

			EditTabTagsPopup.StaysOpen = true;
			EditTabTagsPopup.IsOpen = true;

			void Fill() {
				if (EditTabTagsPopup.IsOpen && EditTabTagsSearchView.DataContext is SearchViewModel searchVm) {
					searchVm.BeginEditTab(tab);
				}
			}

			Fill();
			Dispatcher.BeginInvoke(Fill, DispatcherPriority.Loaded);
			Dispatcher.BeginInvoke(() => {
				if (EditTabTagsPopup.IsOpen) {
					EditTabTagsPopup.StaysOpen = false;
				}
			}, DispatcherPriority.Input);
		}, DispatcherPriority.Input);
	}

	private void ViewModel_CloseEditTabTagsRequested() {
		EditTabTagsPopup.StaysOpen = false;
		EditTabTagsPopup.IsOpen = false;
	}

	private void EditTabTagsPopup_Opened(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel viewModel) {
			viewModel.IsEditTabTagsPopupOpen = true;
		}
	}

	private void EditTabTagsPopup_Closed(object? sender, EventArgs e) {
		EditTabTagsPopup.StaysOpen = false;
		if (EditTabTagsSearchView.DataContext is SearchViewModel searchVm) {
			searchVm.ClearEditTab();
		}
		if (DataContext is E621MainViewModel viewModel) {
			viewModel.IsEditTabTagsPopupOpen = false;
		}
		_ = Dispatcher.BeginInvoke(() => {
			WindowBase.RestoreWindowKeyboardFocus(hostWindow ?? Window.GetWindow(this), reclaimFromOwnedWindow: true);
			if (DataContext is E621MainViewModel currentVm) {
				shortcutDispatcher.EnsureMainContentFocusWhenStranded(currentVm);
			}
		}, DispatcherPriority.Input);
	}

	private (UIElement Target, PlacementMode Placement, double HorizontalOffset, double VerticalOffset) ResolveEditTabAnchor(
		E621MainViewModel viewModel,
		PostTabItem tab) {
		if (!viewModel.IsTabOverviewVisible) {
			FrameworkElement? header = PostTabControlView.GetTabHeaderElement(tab);
			if (header is { IsVisible: true }) {
				return viewModel.ViewConfigService.TabDock switch {
					Dock.Bottom => (header, PlacementMode.Top, 0, -4),
					Dock.Left => (header, PlacementMode.Right, 4, 0),
					Dock.Right => (header, PlacementMode.Left, -4, 0),
					_ => (header, PlacementMode.Bottom, 0, 4),
				};
			}
		} else if (TabOverviewHost.Content is DependencyObject overviewRoot) {
			FrameworkElement? card = FindVisibleCardForTab(overviewRoot, tab);
			if (card != null) {
				return (card, PlacementMode.Bottom, 0, 4);
			}
		}

		if (viewModel.IsImmersiveFullScreen) {
			double centeredX = Math.Max(16, (MainRoot.ActualWidth - 400) * 0.5);
			return (MainRoot, PlacementMode.Relative, centeredX, 24);
		}

		if (PostTabControlView is { IsVisible: true }) {
			return viewModel.ViewConfigService.TabDock switch {
				Dock.Bottom => (PostTabControlView, PlacementMode.Bottom, 16, -40),
				Dock.Left => (PostTabControlView, PlacementMode.Relative, 180, 12),
				Dock.Right => (PostTabControlView, PlacementMode.Right, -420, 12),
				_ => (PostTabControlView, PlacementMode.Relative, 16, 36),
			};
		}

		return (MainRoot, PlacementMode.Relative, 24, 36);
	}

	private static FrameworkElement? FindVisibleCardForTab(DependencyObject root, PostTabItem tab) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is Button { IsVisible: true } btn && ReferenceEquals(btn.DataContext, tab)) {
				return btn;
			}

			FrameworkElement? nested = FindVisibleCardForTab(child, tab);
			if (nested != null) {
				return nested;
			}
		}

		return null;
	}

	private void ShortcutCheatSheetOverlay_CloseRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.IsShortcutCheatSheetVisible = false;
		}
	}

	private void ShortcutCheatSheetOverlay_OpenSettingsRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.OpenShortcutsSettings();
		}
	}

	private void PanicOverlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (DataContext is E621MainViewModel vm && vm.IsPanicBlurActive) {
			vm.IsPanicBlurActive = false;
			e.Handled = true;
		}
	}

	private const int TabSwitcherWheelStepThreshold = 120;
	private TabSwitcherEntry? leftPressedSwitcherEntry;
	private TabSwitcherEntry? middlePressedSwitcherEntry;
	private int tabSwitcherWheelDeltaAccumulator;

	private void TabSwitcherBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (DataContext is E621MainViewModel vm && vm.IsTabSwitcherVisible) {
			vm.CancelTabSwitcher();
			e.Handled = true;
		}
	}

	private void TabSwitcherCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		e.Handled = true;
	}

	private void TabSwitcherOverlay_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		if (DataContext is not E621MainViewModel { IsTabSwitcherVisible: true } vm || e.Delta == 0) {
			return;
		}

		if ((tabSwitcherWheelDeltaAccumulator > 0 && e.Delta < 0)
			|| (tabSwitcherWheelDeltaAccumulator < 0 && e.Delta > 0)) {
			tabSwitcherWheelDeltaAccumulator = 0;
		}

		tabSwitcherWheelDeltaAccumulator += e.Delta;
		while (Math.Abs(tabSwitcherWheelDeltaAccumulator) >= TabSwitcherWheelStepThreshold) {
			int step = tabSwitcherWheelDeltaAccumulator < 0 ? +1 : -1;
			tabSwitcherWheelDeltaAccumulator += step * TabSwitcherWheelStepThreshold;
			vm.StepTabSwitcher(step);
		}

		e.Handled = true;
	}

	private static bool IsClickInsideRowActionButton(object? originalSource) =>
		(originalSource as DependencyObject)?.FindVisualParent<Button>() != null;

	private void TabSwitcherItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (IsClickInsideRowActionButton(e.OriginalSource)) {
			leftPressedSwitcherEntry = null;
			return;
		}
		leftPressedSwitcherEntry = (sender as ListBoxItem)?.DataContext as TabSwitcherEntry;
	}

	private void TabSwitcherItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		TabSwitcherEntry? pressed = leftPressedSwitcherEntry;
		leftPressedSwitcherEntry = null;
		if (IsClickInsideRowActionButton(e.OriginalSource)) {
			return;
		}
		if (sender is ListBoxItem { DataContext: TabSwitcherEntry entry }
			&& ReferenceEquals(pressed, entry)
			&& DataContext is E621MainViewModel vm
			&& vm.IsTabSwitcherVisible) {
			vm.CommitTabSwitcher(entry);
			e.Handled = true;
		}
	}

	private void TabSwitcherItem_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && sender is ListBoxItem { DataContext: TabSwitcherEntry entry }) {
			middlePressedSwitcherEntry = entry;
			e.Handled = true;
		}
	}

	private void TabSwitcherItem_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle) {
			return;
		}
		TabSwitcherEntry? pressed = middlePressedSwitcherEntry;
		middlePressedSwitcherEntry = null;
		if (sender is ListBoxItem { DataContext: TabSwitcherEntry entry }
			&& ReferenceEquals(pressed, entry)
			&& DataContext is E621MainViewModel { IsTabSwitcherVisible: true } vm) {
			vm.CloseTabSwitcherEntry(entry);
			e.Handled = true;
		}
	}

	private void TabSwitcherItemCloseButton_Click(object sender, RoutedEventArgs e) {
		if (sender is Button { DataContext: TabSwitcherEntry entry }
			&& DataContext is E621MainViewModel { IsTabSwitcherVisible: true } vm) {
			vm.CloseTabSwitcherEntry(entry);
			e.Handled = true;
		}
	}

	private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (DataContext is not E621MainViewModel viewModel) {
			return;
		}

		if (e.PropertyName == nameof(E621MainViewModel.IsTabOverviewVisible)) {
			EnsureTabOverview(viewModel);
		} else if (e.PropertyName == nameof(E621MainViewModel.SelectedTabSwitcherItem)
			&& viewModel.SelectedTabSwitcherItem is { } selectedEntry) {
			TabSwitcherListBox.ScrollIntoView(selectedEntry);
		}

		if (e.PropertyName == nameof(E621MainViewModel.IsTabSwitcherVisible)) {
			tabSwitcherWheelDeltaAccumulator = 0;
			leftPressedSwitcherEntry = null;
			middlePressedSwitcherEntry = null;
		}

		if (e.PropertyName is nameof(E621MainViewModel.IsImmersiveFullScreen)
			or nameof(E621MainViewModel.HasWindowModalOverlay)) {
			if (!CanShowImmersiveExitPopup()) {
				HideImmersiveExitPopup();
			}
		}

		if (e.PropertyName is nameof(E621MainViewModel.TabSelectedIndex)
			or nameof(E621MainViewModel.IsTabOverviewVisible)
			or nameof(E621MainViewModel.IsDockPanelCollapsed)
			or nameof(E621MainViewModel.IsImmersiveFullScreen)
			or nameof(E621MainViewModel.IsShortcutCheatSheetVisible)
			or nameof(E621MainViewModel.IsTabSwitcherVisible)) {
			_ = Dispatcher.BeginInvoke(() => {
				if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
					WindowBase.RestoreWindowKeyboardFocus(hostWindow ?? Window.GetWindow(this), reclaimFromOwnedWindow: true);
				}
				shortcutDispatcher.EnsureMainContentFocusWhenStranded(viewModel);
			}, DispatcherPriority.Input);
		}
	}

	private void MainRoot_SizeChanged(object sender, SizeChangedEventArgs e) {
		if (ImmersiveExitPopup.IsOpen) {
			UpdateImmersiveExitPopupOffset();
		}
	}

	private bool CanShowImmersiveExitPopup() =>
		DataContext is E621MainViewModel { IsImmersiveFullScreen: true, HasWindowModalOverlay: false }
		&& MainRoot.IsVisible
		&& MainRoot.ActualWidth >= 100
		&& (hostWindow == null || (hostWindow.IsVisible && hostWindow.IsActive));

	internal static bool IsPointInImmersiveExitHotzone(Point point, double containerWidth) =>
		containerWidth >= 100
		&& point.X >= Math.Max(0, containerWidth - ImmersiveExitHotzoneWidth)
		&& point.X <= containerWidth + 8
		&& point.Y >= -8
		&& point.Y <= ImmersiveExitHotzoneHeight;

	private void HostWindow_PreviewMouseMove(object sender, MouseEventArgs e) =>
		EvaluateScreenPointerForImmersiveExit(extendedDuration: false);

	private void HostWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e) =>
		EvaluateScreenPointerForImmersiveExit(extendedDuration: false);

	private void HostWindow_PreviewTouchDown(object? sender, TouchEventArgs e) {
		if (!CanShowImmersiveExitPopup()) {
			return;
		}
		Point pt = e.GetTouchPoint(MainRoot).Position;
		if (IsPointInImmersiveExitHotzone(pt, MainRoot.ActualWidth)) {
			immersiveExitProtectedUntilUtc = DateTime.UtcNow.AddSeconds(3.5);
			ShowImmersiveExitPopup(TimeSpan.FromSeconds(3.5));
		}
	}

	private void OnForwardedVideoPointerActivity(Window targetWindow) {
		if (ReferenceEquals(targetWindow, hostWindow)) {
			EvaluateScreenPointerForImmersiveExit(extendedDuration: false);
		}
	}

	private void EvaluateScreenPointerForImmersiveExit(bool extendedDuration) {
		if (!CanShowImmersiveExitPopup()) {
			HideImmersiveExitPopup();
			return;
		}
		if (PresentationSource.FromVisual(MainRoot) == null || !GetCursorPos(out Win32Point screenPt)) {
			return;
		}

		Point localPt = MainRoot.PointFromScreen(new Point(screenPt.X, screenPt.Y));
		if (IsPointInImmersiveExitHotzone(localPt, MainRoot.ActualWidth)) {
			TimeSpan duration = extendedDuration ? TimeSpan.FromSeconds(3.5) : TimeSpan.FromMilliseconds(1800);
			TimeSpan remainingProtected = immersiveExitProtectedUntilUtc - DateTime.UtcNow;
			if (remainingProtected > duration) {
				duration = remainingProtected;
			}
			ShowImmersiveExitPopup(duration);
		} else if (ImmersiveExitPopup.IsOpen && !ImmersiveExitPopupBorder.IsMouseOver && DateTime.UtcNow >= immersiveExitProtectedUntilUtc) {
			StartImmersiveExitHideTimer(TimeSpan.FromMilliseconds(650));
		}
	}

	internal void ShowImmersiveExitPopup(TimeSpan hideAfter) {
		if (!CanShowImmersiveExitPopup()) {
			return;
		}
		UpdateImmersiveExitPopupOffset();
		ImmersiveExitPopup.IsOpen = true;
		if (!ImmersiveExitPopupBorder.IsMouseOver) {
			StartImmersiveExitHideTimer(hideAfter);
		} else {
			immersiveExitHideTimer?.Stop();
		}
	}

	private void UpdateImmersiveExitPopupOffset() {
		ImmersiveExitPopup.HorizontalOffset = Math.Max(0, MainRoot.ActualWidth - ImmersiveExitPopupRightInset);
		ImmersiveExitPopup.VerticalOffset = ImmersiveExitPopupTopInset;
	}

	private void StartImmersiveExitHideTimer(TimeSpan delay) {
		immersiveExitHideTimer ??= new DispatcherTimer();
		immersiveExitHideTimer.Tick -= ImmersiveExitHideTimer_Tick;
		immersiveExitHideTimer.Tick += ImmersiveExitHideTimer_Tick;
		immersiveExitHideTimer.Interval = delay;
		immersiveExitHideTimer.Stop();
		immersiveExitHideTimer.Start();
	}

	private void ImmersiveExitHideTimer_Tick(object? sender, EventArgs e) {
		immersiveExitHideTimer?.Stop();
		if (ImmersiveExitPopupBorder.IsMouseOver && CanShowImmersiveExitPopup()) {
			return;
		}
		ImmersiveExitPopup.IsOpen = false;
	}

	internal void HideImmersiveExitPopup() {
		immersiveExitProtectedUntilUtc = DateTime.MinValue;
		immersiveExitHideTimer?.Stop();
		if (ImmersiveExitPopup.IsOpen) {
			ImmersiveExitPopup.IsOpen = false;
		}
	}

	private void ImmersiveExitPopupBorder_MouseEnter(object sender, MouseEventArgs e) =>
		immersiveExitHideTimer?.Stop();

	private void ImmersiveExitPopupBorder_MouseLeave(object sender, MouseEventArgs e) {
		if (ImmersiveExitPopup.IsOpen) {
			StartImmersiveExitHideTimer(TimeSpan.FromMilliseconds(600));
		}
	}

	private void EnsureTabOverview(E621MainViewModel viewModel) {
		if (!viewModel.IsTabOverviewVisible || TabOverviewHost.Content != null) {
			return;
		}

		TabOverviewHost.Content = new TabOverviewView();
	}
}
