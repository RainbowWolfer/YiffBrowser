using RW.Common.WPF.Utilities.Timers;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

public partial class PostDetailView {
	internal const int CursorAutoHideDelayMs = 2000;
	internal const int CursorMoveWakePixelThreshold = 2;

	[StructLayout(LayoutKind.Sequential)]
	private struct Win32Point {
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Win32Point lpPoint);

	private DispatcherTimerController? cursorIdleTimer;
	private VideoDisplayer? hookedCursorVideoDisplayer;
	private Window? hookedCursorHostWindow;
	private Win32Point lastCursorScreenPoint;
	private bool hasLastCursorScreenPoint;
	private long lastCursorActivityTickMs;
	private bool isMediaCursorAutoHidden;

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
			|| mainVm?.IsEditTabTagsPopupOpen == true
			|| mainVm?.IsImmersiveTitleBarOpen == true;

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
}
