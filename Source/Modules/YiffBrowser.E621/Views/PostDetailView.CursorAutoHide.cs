using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.WPF.Utilities.Timers;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

public partial class PostDetailView {
	internal const int CursorAutoHideDelayMs = 2000;
	internal const int CursorMoveWakePixelThreshold = 2;
	private const uint GaRoot = 2;

	[StructLayout(LayoutKind.Sequential)]
	private struct Win32Point {
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Win32Point lpPoint);

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(Win32Point point);

	[DllImport("user32.dll")]
	private static extern nint GetAncestor(nint hwnd, uint gaFlags);

	private DispatcherTimerController? cursorIdleTimer;
	private VideoDisplayer? hookedCursorVideoDisplayer;
	private Window? hookedCursorHostWindow;
	private SubscriptionToken? cursorSettingsSubscriptionToken;
	private Win32Point lastCursorScreenPoint;
	private bool hasLastCursorScreenPoint;
	private long lastCursorActivityTickMs;
	private bool isMediaCursorAutoHidden;
	private bool wasFullScreenForCursorAutoHide;

	internal static bool IsCursorAutoHideAllowedForMode(MediaCursorAutoHideMode mode, bool isFullScreen) => mode switch {
		MediaCursorAutoHideMode.Off => false,
		MediaCursorAutoHideMode.FullscreenOnly => isFullScreen,
		_ => true,
	};

	internal static bool ShouldHideCursorAfterIdle(
		long idleElapsedMs,
		bool isWindowActive,
		bool isPointerInViewport,
		bool isAnyMouseButtonPressed,
		bool isCoveredByBlacklist,
		bool hasOpenOverlayOrMenu,
		bool isOverInteractiveControl,
		int thresholdMs = CursorAutoHideDelayMs,
		MediaCursorAutoHideMode mode = MediaCursorAutoHideMode.Always,
		bool isFullScreen = false
	) =>
		IsCursorAutoHideAllowedForMode(mode, isFullScreen)
		&& isWindowActive
		&& isPointerInViewport
		&& !isAnyMouseButtonPressed
		&& !isCoveredByBlacklist
		&& !hasOpenOverlayOrMenu
		&& !isOverInteractiveControl
		&& idleElapsedMs >= thresholdMs;

	private static MediaCursorAutoHideMode CurrentCursorAutoHideMode =>
		AppSettingsService.Instance?.Model.MediaCursorAutoHideMode ?? MediaCursorAutoHideMode.Always;

	private bool IsHostWindowFullScreen(Window? hostWindow) =>
		hostWindow is WindowBase { IsFullScreen: true } || ViewModel?.IsImmersiveFullScreen == true;

	private void SubscribeCursorAutoHideSettings() {
		if (cursorSettingsSubscriptionToken != null || IoC.Container == null) {
			return;
		}
		cursorSettingsSubscriptionToken = IoC.EventAggregator
			.GetEvent<AppSettingsChangedEvent>()
			.Subscribe(OnCursorAutoHideSettingsChanged);
	}

	private void UnsubscribeCursorAutoHideSettings() {
		if (cursorSettingsSubscriptionToken != null && IoC.Container != null) {
			IoC.EventAggregator
				.GetEvent<AppSettingsChangedEvent>()
				.Unsubscribe(cursorSettingsSubscriptionToken);
			cursorSettingsSubscriptionToken = null;
		}
	}

	private void OnCursorAutoHideSettingsChanged(AppSettingsChangedEventArgs args) {
		void Apply() {
			if (!IsLoaded || !IsVisible || ViewModel?.Post == null) {
				return;
			}
			if (args.Model.MediaCursorAutoHideMode == MediaCursorAutoHideMode.Off) {
				StopCursorIdleTimerOnly();
				RestoreMediaCursor();
				return;
			}
			UpdateCursorAutoHideTimerState(wakeCursor: !isMediaCursorAutoHidden);
		}

		if (Dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = Dispatcher.BeginInvoke(Apply);
		}
	}

	private void UpdateCursorAutoHideTimerState(bool wakeCursor = true) {
		if (!IsLoaded || !IsVisible || ViewModel?.Post == null) {
			StopCursorAutoHideTimerAndRestore();
			return;
		}

		SubscribeCursorAutoHideSettings();

		if (CurrentCursorAutoHideMode == MediaCursorAutoHideMode.Off) {
			StopCursorIdleTimerOnly();
			RestoreMediaCursor();
			return;
		}

		if (wakeCursor) {
			RecordCursorActivityAndWake();
		}

		if (cursorIdleTimer == null) {
			cursorIdleTimer = new DispatcherTimerController(
				DispatcherPriority.Background,
				TimeSpan.FromMilliseconds(120),
				OnCursorIdleTimerTick,
				Dispatcher);
		}
		cursorIdleTimer.Start();
	}

	private void OnMediaPostChangedForCursorAutoHide() {
		if (!IsLoaded || !IsVisible || ViewModel?.Post == null) {
			StopCursorAutoHideTimerAndRestore();
			return;
		}

		bool keepHidden = isMediaCursorAutoHidden
			&& IsCursorAutoHideAllowedForMode(CurrentCursorAutoHideMode, IsHostWindowFullScreen(Window.GetWindow(this)))
			&& !DetailBlacklistCover.IsCovered;

		if (keepHidden) {
			UpdateCursorAutoHideTimerState(wakeCursor: false);
			_ = Dispatcher.BeginInvoke(() => {
				if (!IsLoaded || !IsVisible || !isMediaCursorAutoHidden || DetailBlacklistCover.IsCovered) {
					return;
				}
				VideoDisplayer? activeVideo = LeftHandNavigationHelper.FindFirstVisibleDescendant<VideoDisplayer>(CenterMediaHost);
				HookCursorVideoDisplayer(activeVideo);
				activeVideo?.SetAutoHideCursor(true);
				if (IsHostWindowFullScreen(Window.GetWindow(this))) {
					activeVideo?.HideFullscreenAutoControls();
				}
			}, DispatcherPriority.Loaded);
		} else {
			UpdateCursorAutoHideTimerState(wakeCursor: false);
		}
	}

	private void StopCursorIdleTimerOnly() {
		cursorIdleTimer?.Dispose();
		cursorIdleTimer = null;
	}

	private void StopCursorAutoHideTimerAndRestore() {
		StopCursorIdleTimerOnly();
		UnsubscribeCursorAutoHideSettings();
		if (wasFullScreenForCursorAutoHide) {
			hookedCursorVideoDisplayer?.ReleaseFullscreenAutoControlsOnExit();
			wasFullScreenForCursorAutoHide = false;
		}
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
		Window? hostWindow = Window.GetWindow(this);
		if (GetCursorPos(out Win32Point pt) && IsScreenPointInsideMediaViewport(pt, hostWindow)) {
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
		bool moved = dx >= CursorMoveWakePixelThreshold || dy >= CursorMoveWakePixelThreshold;
		bool buttonDown = Mouse.LeftButton == MouseButtonState.Pressed
			|| Mouse.RightButton == MouseButtonState.Pressed
			|| Mouse.MiddleButton == MouseButtonState.Pressed;

		if (!checkScreenDeltaOnly || moved || buttonDown) {
			lastCursorScreenPoint = pt;
			lastCursorActivityTickMs = Environment.TickCount64;
			RestoreMediaCursor();

			if (moved && !buttonDown) {
				Window? hostWindow = Window.GetWindow(this);
				bool isFullScreen = IsHostWindowFullScreen(hostWindow);
				if (isFullScreen
					&& IsCursorAutoHideAllowedForMode(CurrentCursorAutoHideMode, isFullScreen)
					&& IsScreenPointInsideMediaViewport(pt, hostWindow)) {
					VideoDisplayer? activeVideo = hookedCursorVideoDisplayer
						?? LeftHandNavigationHelper.FindFirstVisibleDescendant<VideoDisplayer>(CenterMediaHost);
					activeVideo?.RevealFullscreenAutoControls();
				}
			}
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

		Window? hostWindow = Window.GetWindow(this);
		bool isFullScreen = IsHostWindowFullScreen(hostWindow);
		MediaCursorAutoHideMode mode = CurrentCursorAutoHideMode;

		VideoDisplayer? activeVideo = LeftHandNavigationHelper.FindFirstVisibleDescendant<VideoDisplayer>(CenterMediaHost);
		HookCursorVideoDisplayer(activeVideo);

		if (wasFullScreenForCursorAutoHide && !isFullScreen) {
			activeVideo?.ReleaseFullscreenAutoControlsOnExit();
		}
		wasFullScreenForCursorAutoHide = isFullScreen;

		if (!IsCursorAutoHideAllowedForMode(mode, isFullScreen)) {
			RestoreMediaCursor();
			return;
		}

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
			if (isFullScreen && IsScreenPointInsideMediaViewport(pt, hostWindow)) {
				activeVideo?.RevealFullscreenAutoControls();
			}
			return;
		}

		bool isWindowActive = hostWindow?.IsActive == true || activeVideo?.IsOwnedVideoWindowActive() == true;
		bool isInViewport = IsScreenPointInsideMediaViewport(pt, hostWindow);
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
			isOverInteractiveControl: isOverInteractive,
			thresholdMs: CursorAutoHideDelayMs,
			mode: mode,
			isFullScreen: isFullScreen)) {
			if (!isWindowActive || !isInViewport || isButtonPressed || isCovered || hasOpenMenuOrOverlay || isOverInteractive) {
				lastCursorActivityTickMs = Environment.TickCount64;
				RestoreMediaCursor();
			}
			return;
		}

		ApplyMediaCursorHidden(activeVideo, isFullScreen);
	}

	private bool IsScreenPointInsideMediaViewport(Win32Point pt, Window? hostWindow) {
		if (!CenterMediaHost.IsVisible || CenterMediaHost.ActualWidth < 8.0 || CenterMediaHost.ActualHeight < 8.0) {
			return false;
		}
		if (PresentationSource.FromVisual(CenterMediaHost) == null) {
			return false;
		}

		try {
			double topInset = ViewModel?.IsImmersiveFullScreen == true
				? E621MainView.ImmersiveTopMouseTriggerHeight
				: 4.0;
			Point topLeft = CenterMediaHost.PointToScreen(new Point(4.0, Math.Min(topInset, Math.Max(4.0, CenterMediaHost.ActualHeight - 4.0))));
			Point bottomRight = CenterMediaHost.PointToScreen(new Point(
				Math.Max(4.0, CenterMediaHost.ActualWidth - 4.0),
				Math.Max(4.0, CenterMediaHost.ActualHeight - 4.0)));
			if (pt.X < topLeft.X || pt.X > bottomRight.X || pt.Y < topLeft.Y || pt.Y > bottomRight.Y) {
				return false;
			}
		} catch (InvalidOperationException) {
			return false;
		}

		if (hostWindow != null) {
			nint ownerHwnd = hostWindow is WindowBase { WindowHandle: not 0 } wb
				? wb.WindowHandle
				: new WindowInteropHelper(hostWindow).Handle;
			if (ownerHwnd != 0) {
				nint hitHwnd = WindowFromPoint(pt);
				if (hitHwnd != 0 && hitHwnd != ownerHwnd) {
					nint rootHitHwnd = GetAncestor(hitHwnd, GaRoot);
					bool belongsToHost = WindowBase.IsOwnedByOrChildOf(ownerHwnd, hitHwnd)
						|| (rootHitHwnd != 0 && (rootHitHwnd == ownerHwnd || WindowBase.IsOwnedByOrChildOf(ownerHwnd, rootHitHwnd)));
					if (!belongsToHost) {
						return false;
					}
				}
			}
		}

		return true;
	}

	private void ApplyMediaCursorHidden(VideoDisplayer? activeVideo, bool isFullScreen) {
		if (isFullScreen) {
			activeVideo?.HideFullscreenAutoControls();
		}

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
