using FlyleafLib.MediaPlayer;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Views.Subs;

public partial class VideoDisplayer {
	private void FlyleafHost_SurfaceOrOverlayCreated(object? sender, EventArgs e) {
		if (!IsLoaded) {
			return;
		}
		AttachSurfaceHooks();
		if (playbackShown && IsVisible && !isBlockedByBlacklist) {
			ShowSurface();
		}
	}

	private void FlyleafHost_Loaded(object sender, RoutedEventArgs e) {
		AttachSurfaceHooks();
		if (playbackShown && IsVisible && !isBlockedByBlacklist) {
			ShowSurface();
		}
	}

	internal static event Action<Window, KeyEventArgs>? ForwardedKeyDown;
	internal static event Action<Window, KeyEventArgs>? ForwardedKeyUp;
	internal static event Action<Window, MouseButtonEventArgs>? ForwardedMouseDown;
	internal static event Action<Window>? ForwardedPointerActivity;
	internal static event Action<Window, Point>? ForwardedTouchActivity;
	internal event EventHandler? ViewportPointerActivity;

	private const int WmMouseMove = 0x0200;
	private const int WmLButtonDown = 0x0201;
	private const int WmRButtonDown = 0x0204;

	private Window? hookedSurfaceWindow;
	private System.Windows.Interop.HwndSource? hookedSurfaceHwndSource;
	private Window? hookedOverlayWindow;
	private bool isCursorAutoHidden;
	private bool autoRevealedFullscreenControls;
	private long suppressAutoRevealControlsUntilTickMs;

	internal bool CanAutoRevealFullscreenControls =>
		IsLoaded
		&& IsVisible
		&& IsFileReady
		&& !isBlockedByBlacklist
		&& VideoControlsParameters is { AlwaysShowControls: false };

	internal void RevealFullscreenAutoControls() {
		if (!CanAutoRevealFullscreenControls) {
			return;
		}
		if (Environment.TickCount64 < suppressAutoRevealControlsUntilTickMs) {
			return;
		}
		if (!ShowControls) {
			autoRevealedFullscreenControls = true;
			ShowControls = true;
		}
	}

	internal void HideFullscreenAutoControls() {
		if (!CanAutoRevealFullscreenControls || IsAnyPlaybackControlScrubbing) {
			return;
		}
		autoRevealedFullscreenControls = false;
		if (ShowControls) {
			ShowControls = false;
		}
	}

	internal void ReleaseFullscreenAutoControlsOnExit() {
		if (!autoRevealedFullscreenControls) {
			return;
		}
		autoRevealedFullscreenControls = false;
		if (VideoControlsParameters is { AlwaysShowControls: false }) {
			ShowControls = false;
		}
	}

	internal void SetAutoHideCursor(bool hidden) {
		if (isCursorAutoHidden == hidden && !hidden) {
			return;
		}
		isCursorAutoHidden = hidden;
		ApplyWindowCursor(this, hidden);
		if (FlyleafHost.Surface is { } surface) {
			ApplyWindowCursor(surface, hidden);
		}
		if (FlyleafHost.Overlay is { } overlay && !ReferenceEquals(overlay, FlyleafHost.Surface)) {
			ApplyWindowCursor(overlay, hidden);
		}
	}

	private static void ApplyWindowCursor(FrameworkElement element, bool hidden) {
		if (hidden) {
			element.ForceCursor = true;
			element.Cursor = Cursors.None;
		} else {
			element.ForceCursor = false;
			element.ClearValue(CursorProperty);
		}
	}

	internal bool IsPointerOverInteractiveOverlay() {
		if (IsAnyPlaybackControlScrubbing) {
			return true;
		}
		if (FlyleafHost.Surface?.ContextMenu?.IsOpen == true) {
			return true;
		}
		if (HasHoveredControlInSubtree(this)) {
			return true;
		}
		if (FlyleafHost.Overlay is { IsVisible: true } overlay && HasHoveredControlInSubtree(overlay)) {
			return true;
		}
		return false;
	}

	private static bool HasHoveredControlInSubtree(DependencyObject root) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is PlaybackControl { IsVisible: true, IsMouseOver: true }
				or LoadingProgresControl { IsVisible: true, IsMouseOver: true }) {
				return true;
			}
			if (HasHoveredControlInSubtree(child)) {
				return true;
			}
		}
		return false;
	}

	[DllImport("user32.dll")]
	private static extern nint GetFocus();

	[DllImport("user32.dll")]
	private static extern nint GetActiveWindow();

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	private Window? ResolveHostWindow() =>
		Window.GetWindow(this) ?? subscribedHostWindow ?? lastKnownHostWindow ?? FlyleafHost.Owner;

	internal bool IsOwnedVideoWindowActive() => DoesFlyleafOwnFocusOrActivation();

	private bool DoesFlyleafOwnFocusOrActivation() {
		nint surfaceHwnd = FlyleafHost.SurfaceHandle;
		nint overlayHwnd = FlyleafHost.OverlayHandle;
		bool MatchesFlyleaf(nint target) =>
			target != 0
			&& ((surfaceHwnd != 0 && (target == surfaceHwnd || WindowBase.IsOwnedByOrChildOf(surfaceHwnd, target)))
				|| (overlayHwnd != 0 && (target == overlayHwnd || WindowBase.IsOwnedByOrChildOf(overlayHwnd, target))));

		if (MatchesFlyleaf(GetFocus()) || MatchesFlyleaf(GetActiveWindow()) || MatchesFlyleaf(GetForegroundWindow())) {
			return true;
		}
		return FlyleafHost.Surface?.IsActive == true
			|| FlyleafHost.Overlay?.IsActive == true
			|| FlyleafHost.Surface?.IsKeyboardFocusWithin == true
			|| FlyleafHost.Overlay?.IsKeyboardFocusWithin == true;
	}

	private void ReclaimFocusFromFlyleafIfNeeded(Window? hostOverride = null, bool forceIfNullFocus = false) {
		Window? hostWindow = hostOverride ?? ResolveHostWindow();
		if (hostWindow == null) {
			return;
		}
		nint focusedHwnd = GetFocus();
		bool flyleafOwnsFocus = DoesFlyleafOwnFocusOrActivation();
		bool nullFocus = focusedHwnd == 0 && (forceIfNullFocus || hostWindow.IsActive);
		if (flyleafOwnsFocus || nullFocus) {
			WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
		}
	}

	private void FlyleafWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (sender is Window { IsVisible: false }) {
			ReclaimFocusFromFlyleafIfNeeded(forceIfNullFocus: true);
		}
	}

	private void AttachSurfaceHooks() {
		if ((Window.GetWindow(this) ?? FlyleafHost.Owner) is { } detectedHost) {
			lastKnownHostWindow = detectedHost;
		}

		Window? currentSurface = FlyleafHost.Surface;
		if (!ReferenceEquals(hookedSurfaceWindow, currentSurface)) {
			DetachSurfaceHwndHook();
			if (hookedSurfaceWindow != null) {
				ApplyWindowCursor(hookedSurfaceWindow, hidden: false);
				hookedSurfaceWindow.MouseDown -= Surface_MouseDown;
				hookedSurfaceWindow.MouseDoubleClick -= Surface_MouseDoubleClick;
				hookedSurfaceWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
				hookedSurfaceWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
				hookedSurfaceWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
				hookedSurfaceWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
				hookedSurfaceWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
				hookedSurfaceWindow.PreviewStylusDown -= FlyleafWindow_PreviewStylusDown;
				hookedSurfaceWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
				hookedSurfaceWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
				hookedSurfaceWindow.ContextMenu = null;
				hookedSurfaceWindow = null;
			}
			if (currentSurface != null) {
				hookedSurfaceWindow = currentSurface;
				hookedSurfaceWindow.MouseDown += Surface_MouseDown;
				hookedSurfaceWindow.MouseDoubleClick += Surface_MouseDoubleClick;
				hookedSurfaceWindow.PreviewKeyDown += FlyleafWindow_PreviewKeyDown;
				hookedSurfaceWindow.PreviewKeyUp += FlyleafWindow_PreviewKeyUp;
				hookedSurfaceWindow.PreviewMouseDown += FlyleafWindow_PreviewMouseDown;
				hookedSurfaceWindow.PreviewMouseMove += FlyleafWindow_PreviewMouseMove;
				hookedSurfaceWindow.PreviewMouseWheel += FlyleafWindow_PreviewMouseWheel;
				hookedSurfaceWindow.PreviewStylusDown += FlyleafWindow_PreviewStylusDown;
				hookedSurfaceWindow.PreviewTouchDown += FlyleafWindow_PreviewTouchDown;
				hookedSurfaceWindow.IsVisibleChanged += FlyleafWindow_IsVisibleChanged;
				hookedSurfaceWindow.ContextMenu = CreateContextMenu();
				AttachSurfaceHwndHook(hookedSurfaceWindow);
				if (isCursorAutoHidden) {
					ApplyWindowCursor(hookedSurfaceWindow, hidden: true);
				}
			}
		} else if (hookedSurfaceWindow != null && hookedSurfaceHwndSource == null) {
			AttachSurfaceHwndHook(hookedSurfaceWindow);
		}

		Window? currentOverlay = FlyleafHost.Overlay;
		if (ReferenceEquals(currentOverlay, currentSurface)) {
			currentOverlay = null;
		}
		if (!ReferenceEquals(hookedOverlayWindow, currentOverlay)) {
			if (hookedOverlayWindow != null) {
				ApplyWindowCursor(hookedOverlayWindow, hidden: false);
				hookedOverlayWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
				hookedOverlayWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
				hookedOverlayWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
				hookedOverlayWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
				hookedOverlayWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
				hookedOverlayWindow.PreviewStylusDown -= FlyleafWindow_PreviewStylusDown;
				hookedOverlayWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
				hookedOverlayWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
				hookedOverlayWindow = null;
			}
			if (currentOverlay != null) {
				hookedOverlayWindow = currentOverlay;
				hookedOverlayWindow.PreviewKeyDown += FlyleafWindow_PreviewKeyDown;
				hookedOverlayWindow.PreviewKeyUp += FlyleafWindow_PreviewKeyUp;
				hookedOverlayWindow.PreviewMouseDown += FlyleafWindow_PreviewMouseDown;
				hookedOverlayWindow.PreviewMouseMove += FlyleafWindow_PreviewMouseMove;
				hookedOverlayWindow.PreviewMouseWheel += FlyleafWindow_PreviewMouseWheel;
				hookedOverlayWindow.PreviewStylusDown += FlyleafWindow_PreviewStylusDown;
				hookedOverlayWindow.PreviewTouchDown += FlyleafWindow_PreviewTouchDown;
				hookedOverlayWindow.IsVisibleChanged += FlyleafWindow_IsVisibleChanged;
				if (isCursorAutoHidden) {
					ApplyWindowCursor(hookedOverlayWindow, hidden: true);
				}
			}
		}
	}

	private void AttachSurfaceHwndHook(Window surfaceWindow) {
		DetachSurfaceHwndHook();
		if (PresentationSource.FromVisual(surfaceWindow) is System.Windows.Interop.HwndSource { Handle: not 0, IsDisposed: false } source) {
			hookedSurfaceHwndSource = source;
			hookedSurfaceHwndSource.AddHook(SurfaceHwndWndProc);
		}
	}

	private void DetachSurfaceHwndHook() {
		if (hookedSurfaceHwndSource != null) {
			hookedSurfaceHwndSource.RemoveHook(SurfaceHwndWndProc);
			hookedSurfaceHwndSource = null;
		}
	}

	private nint SurfaceHwndWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) {
		if (msg is WmMouseMove or WmLButtonDown or WmRButtonDown) {
			NotifyHostPointerActivity();
		}
		return 0;
	}

	private void DetachSurfaceHooks() {
		DetachSurfaceHwndHook();
		if (hookedSurfaceWindow != null) {
			ApplyWindowCursor(hookedSurfaceWindow, hidden: false);
			hookedSurfaceWindow.MouseDown -= Surface_MouseDown;
			hookedSurfaceWindow.MouseDoubleClick -= Surface_MouseDoubleClick;
			hookedSurfaceWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
			hookedSurfaceWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
			hookedSurfaceWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
			hookedSurfaceWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
			hookedSurfaceWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
			hookedSurfaceWindow.PreviewStylusDown -= FlyleafWindow_PreviewStylusDown;
			hookedSurfaceWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
			hookedSurfaceWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
			hookedSurfaceWindow.ContextMenu = null;
			hookedSurfaceWindow = null;
		}
		if (hookedOverlayWindow != null) {
			ApplyWindowCursor(hookedOverlayWindow, hidden: false);
			hookedOverlayWindow.PreviewKeyDown -= FlyleafWindow_PreviewKeyDown;
			hookedOverlayWindow.PreviewKeyUp -= FlyleafWindow_PreviewKeyUp;
			hookedOverlayWindow.PreviewMouseDown -= FlyleafWindow_PreviewMouseDown;
			hookedOverlayWindow.PreviewMouseMove -= FlyleafWindow_PreviewMouseMove;
			hookedOverlayWindow.PreviewMouseWheel -= FlyleafWindow_PreviewMouseWheel;
			hookedOverlayWindow.PreviewStylusDown -= FlyleafWindow_PreviewStylusDown;
			hookedOverlayWindow.PreviewTouchDown -= FlyleafWindow_PreviewTouchDown;
			hookedOverlayWindow.IsVisibleChanged -= FlyleafWindow_IsVisibleChanged;
			hookedOverlayWindow = null;
		}
	}

	private void FlyleafWindow_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (ResolveHostWindow() is { } hostWindow) {
			ForwardedKeyDown?.Invoke(hostWindow, e);
		}
	}

	private void FlyleafWindow_PreviewKeyUp(object sender, KeyEventArgs e) {
		if (ResolveHostWindow() is { } hostWindow) {
			ForwardedKeyUp?.Invoke(hostWindow, e);
		}
	}

	private void NotifyHostPointerActivity(Point? touchScreenPoint = null) {
		ViewportPointerActivity?.Invoke(this, EventArgs.Empty);
		if (ResolveHostWindow() is { } hostWindow) {
			if (touchScreenPoint is { } screenPt) {
				ForwardedTouchActivity?.Invoke(hostWindow, screenPt);
			} else {
				ForwardedPointerActivity?.Invoke(hostWindow);
			}
		}
	}

	private Point? videoFileDragOrigin;
	private IInputElement? videoFileDragReference;

	private static bool IsInsideInteractiveVideoOverlay(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = RW.Common.WPF.Helpers.ViewHelper.GetParent(current)) {
			if (current is BaseFramework.Controls.PlaybackControl
				or System.Windows.Controls.Primitives.ButtonBase
				or System.Windows.Controls.Primitives.RangeBase
				or System.Windows.Controls.Primitives.Thumb
				or System.Windows.Controls.Primitives.MenuBase
				or Controls.LoadingProgresControl
				or Controls.BlacklistCover) {
				return true;
			}
		}
		return false;
	}

	private void BeginTrackVideoFileDrag(IInputElement reference, MouseButtonEventArgs e) {
		videoFileDragOrigin = null;
		videoFileDragReference = null;

		if (e.ChangedButton != MouseButton.Left
			|| e.StylusDevice != null
			|| e.ClickCount > 1
			|| isBlockedByBlacklist
			|| Post == null
			|| IsInsideInteractiveVideoOverlay(e.OriginalSource as DependencyObject)) {
			return;
		}

		videoFileDragOrigin = e.GetPosition(reference);
		videoFileDragReference = reference;
	}

	private void ContinueTrackVideoFileDrag(IInputElement reference, DependencyObject dragSource, MouseEventArgs e) {
		if (videoFileDragOrigin is not { } origin || !ReferenceEquals(reference, videoFileDragReference)) {
			return;
		}

		if (e.LeftButton != MouseButtonState.Pressed
			|| e.StylusDevice != null
			|| isBlockedByBlacklist
			|| Post is not { } post) {
			videoFileDragOrigin = null;
			videoFileDragReference = null;
			return;
		}

		if ((e.GetPosition(reference) - origin).Length <= PostFileDragHelper.DragThresholdDip) {
			return;
		}

		videoFileDragOrigin = null;
		videoFileDragReference = null;
		PostFileDragHelper.TryBeginDrag(dragSource, [post], ModuleType ?? Enums.ModuleType.E621, ShowDetailToast);
	}

	private void PosterBorder_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (sender is IInputElement reference) {
			BeginTrackVideoFileDrag(reference, e);
		}
	}

	private void PosterBorder_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (sender is IInputElement reference && sender is DependencyObject dragSource) {
			ContinueTrackVideoFileDrag(reference, dragSource, e);
		}
	}

	private void PosterBorder_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		videoFileDragOrigin = null;
		videoFileDragReference = null;
	}

	private void FlyleafWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		Point? touchScreenPt = e.StylusDevice != null && sender is Visual v && PresentationSource.FromVisual(v) != null
			? v.PointToScreen(e.GetPosition(sender as IInputElement))
			: null;
		NotifyHostPointerActivity(touchScreenPt);
		if (sender is IInputElement reference) {
			BeginTrackVideoFileDrag(reference, e);
		}
		if (ShortcutGesture.ToShortcutMouseButton(e.ChangedButton) != ShortcutMouseButton.None
			&& ResolveHostWindow() is { } hostWindow) {
			ForwardedMouseDown?.Invoke(hostWindow, e);
		}
	}

	private void FlyleafWindow_PreviewMouseMove(object sender, MouseEventArgs e) {
		NotifyHostPointerActivity();
		if (sender is IInputElement reference && sender is DependencyObject dragSource) {
			ContinueTrackVideoFileDrag(reference, dragSource, e);
		}
	}

	private void FlyleafWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e) =>
		NotifyHostPointerActivity();

	private void FlyleafWindow_PreviewStylusDown(object? sender, StylusDownEventArgs e) {
		Point? touchScreenPt = sender is Visual v && PresentationSource.FromVisual(v) != null
			? v.PointToScreen(e.GetPosition(sender as IInputElement))
			: null;
		NotifyHostPointerActivity(touchScreenPt);
	}

	private void FlyleafWindow_PreviewTouchDown(object? sender, TouchEventArgs e) {
		Point? touchScreenPt = sender is Visual v && PresentationSource.FromVisual(v) != null
			? v.PointToScreen(e.GetTouchPoint(sender as IInputElement).Position)
			: null;
		NotifyHostPointerActivity(touchScreenPt);
	}

	private void ShowSurface() {
		if ((Window.GetWindow(this) ?? FlyleafHost.Owner) is { } detectedHost) {
			lastKnownHostWindow = detectedHost;
		}
		if (!IsLoaded || !IsVisible || isBlockedByBlacklist || isOccludedByOverlay || AppConfig.SafeMode) {
			return;
		}
		try {
			if (FlyleafHost.Surface is { IsVisible: false } surface) {
				surface.Show();
			}
			if (FlyleafHost.Overlay is { IsVisible: false } overlay && !ReferenceEquals(overlay, FlyleafHost.Surface)) {
				overlay.Show();
			}
			FlyleafHost.InvalidateMeasure();
			FlyleafHost.InvalidateVisual();
			if (Player != null && IsFileReady && !IsPlayerPlaying(Player)) {
				Player.RequestRender();
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
	}

	private void HideSurface(Window? hostOverride = null) {
		try {
			Window? hostWindow = hostOverride ?? ResolveHostWindow();
			bool hadFlyleafFocus = DoesFlyleafOwnFocusOrActivation();
			if (hadFlyleafFocus && hostWindow != null) {
				WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
			}
			FlyleafHost.Overlay?.Hide();
			FlyleafHost.Surface?.Hide();
			if (hostWindow != null && (hadFlyleafFocus || DoesFlyleafOwnFocusOrActivation() || GetFocus() == 0)) {
				WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
				_ = hostWindow.Dispatcher.BeginInvoke(() => {
					WindowBase.RestoreWindowKeyboardFocus(hostWindow, reclaimFromOwnedWindow: true);
				}, DispatcherPriority.Input);
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex.Message);
		}
	}

	private void Surface_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (Player is null || isBlockedByBlacklist) {
			return;
		}

		pendingLoopPlay = false;
		Player.TogglePlayPauseEx();
		if (IsPlayerPlaying(Player)) {
			PauseOthers();
			resumeWhenVisible = true;
		} else {
			resumeWhenVisible = false;
		}
		WindowsMediaSession.Update(this, claim: true);

		Dispatcher.BeginInvoke(() => {
			if (Player is null) {
				return;
			}
			if (Player.Status is Status.Playing) {
				ShowControls = false;
			} else {
				ShowControls = true;
			}
		}, DispatcherPriority.Normal);
	}

	private void Surface_MouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is MouseButton.Left) {
			bool nextShow = !ShowControls;
			autoRevealedFullscreenControls = false;
			suppressAutoRevealControlsUntilTickMs = nextShow ? 0 : Environment.TickCount64 + 650;
			ShowControls = nextShow;
			if (Player != null && !isBlockedByBlacklist) {
				WindowsMediaSession.Update(this, claim: true);
			}
		}
	}
}
