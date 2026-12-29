using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;

namespace YiffBrowser.BaseFramework.Controls;

public class WindowBase : Window {

	private static readonly DependencyPropertyKey IsFullScreenPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsFullScreen),
		typeof(bool),
		typeof(WindowBase),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsFullScreenProperty = IsFullScreenPropertyKey.DependencyProperty;

	public bool IsFullScreen => (bool)GetValue(IsFullScreenProperty);

	private static readonly DependencyPropertyKey IsImmersiveFullScreenPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsImmersiveFullScreen),
		typeof(bool),
		typeof(WindowBase),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsImmersiveFullScreenProperty = IsImmersiveFullScreenPropertyKey.DependencyProperty;

	public bool IsImmersiveFullScreen => (bool)GetValue(IsImmersiveFullScreenProperty);

	public event EventHandler<bool>? FullScreenChanged;
	public event EventHandler<bool>? ImmersiveFullScreenChanged;

	private WindowState savedWindowState;
	private WindowStyle savedWindowStyle = WindowStyle.SingleBorderWindow;
	private Rect savedRestoreBounds;
	private WindowPlacement savedPlacement;
	private bool savedHasPlacement;
	private nint savedHwndStyle;
	private nint savedHwndExStyle;
	private bool usedNativeFullScreen;
	private bool isTransitioningFullScreen;
	private WindowState lastNonMinimizedState = WindowState.Normal;
	private Rect lastNormalBounds = Rect.Empty;
	private WindowState preFullScreenWindowState = WindowState.Normal;
	private Rect preFullScreenNormalBounds = Rect.Empty;

	public bool IsTransitioningFullScreen => isTransitioningFullScreen;
	public nint WindowHandle { get; private set; }
	public HwndSource? HwndSource { get; private set; }

	public void SeedPersistedGeometry(Rect normalBounds, WindowState nonMinimizedState) {
		if (IsValidBounds(normalBounds)) {
			lastNormalBounds = normalBounds;
		}
		lastNonMinimizedState = nonMinimizedState == WindowState.Maximized
			? WindowState.Maximized
			: WindowState.Normal;
	}

	public WindowState GetPersistedWindowState() {
		if (IsFullScreen) {
			return preFullScreenWindowState == WindowState.Maximized
				? WindowState.Maximized
				: WindowState.Normal;
		}
		if (WindowState == WindowState.Minimized) {
			return lastNonMinimizedState == WindowState.Maximized
				? WindowState.Maximized
				: WindowState.Normal;
		}
		return WindowState == WindowState.Maximized
			? WindowState.Maximized
			: WindowState.Normal;
	}

	public Rect GetPersistedNormalBounds() {
		if (IsFullScreen && IsValidBounds(preFullScreenNormalBounds)) {
			return preFullScreenNormalBounds;
		}
		return CaptureCurrentNormalBounds();
	}

	private Rect CaptureCurrentNormalBounds() {
		if (WindowState == WindowState.Normal) {
			Rect current = new(Left, Top, Width, Height);
			if (IsValidBounds(current)) {
				return current;
			}
		} else {
			if (IsValidBounds(lastNormalBounds)) {
				return lastNormalBounds;
			}
			Rect restore = RestoreBounds;
			if (IsValidBounds(restore)) {
				return restore;
			}
		}

		if (IsValidBounds(lastNormalBounds)) {
			return lastNormalBounds;
		}

		Rect fallback = RestoreBounds;
		if (IsValidBounds(fallback)) {
			return fallback;
		}

		return new Rect(
			double.IsFinite(Left) ? Left : 0,
			double.IsFinite(Top) ? Top : 0,
			double.IsFinite(Width) && Width > 0 ? Width : 1270,
			double.IsFinite(Height) && Height > 0 ? Height : 800);
	}

	private static bool IsValidBounds(Rect rect) =>
		!rect.IsEmpty
		&& double.IsFinite(rect.Left)
		&& double.IsFinite(rect.Top)
		&& double.IsFinite(rect.Width)
		&& double.IsFinite(rect.Height)
		&& rect.Width >= 100
		&& rect.Height >= 100;

	public void ToggleFullScreen() {
		if (!IsFullScreen) {
			SetFullScreenMode(fullScreen: true, immersive: false);
		} else if (IsImmersiveFullScreen) {
			SetFullScreenMode(fullScreen: true, immersive: false);
		} else {
			SetFullScreenMode(fullScreen: false, immersive: false);
		}
	}

	public void ToggleImmersiveFullScreen() {
		if (!IsImmersiveFullScreen) {
			SetFullScreenMode(fullScreen: true, immersive: true);
		} else {
			SetFullScreenMode(fullScreen: false, immersive: false);
		}
	}

	public void SetFullScreen(bool enable) => SetFullScreenMode(enable, immersive: false);

	public void SetImmersiveFullScreen(bool enable) => SetFullScreenMode(enable, immersive: enable);

	public void SetFullScreenMode(bool fullScreen, bool immersive = false) {
		bool targetFull = fullScreen;
		bool targetImmersive = fullScreen && immersive;
		if ((IsFullScreen == targetFull && IsImmersiveFullScreen == targetImmersive) || isTransitioningFullScreen) {
			return;
		}

		bool wasFull = IsFullScreen;
		bool wasImmersive = IsImmersiveFullScreen;
		bool fullChanged = wasFull != targetFull;
		bool immersiveChanged = wasImmersive != targetImmersive;

		if (!fullChanged) {
			SetValue(IsImmersiveFullScreenPropertyKey, targetImmersive);
			if (immersiveChanged) {
				ImmersiveFullScreenChanged?.Invoke(this, targetImmersive);
			}
			_ = Dispatcher.BeginInvoke(() => EnsureValidKeyboardFocus(reclaimFromOwnedWindow: true), DispatcherPriority.Input);
			return;
		}

		bool transitioned = false;
		isTransitioningFullScreen = true;
		try {
			nint hwnd = WindowHandle != 0 ? WindowHandle : new WindowInteropHelper(this).Handle;

			if (targetFull) {
				preFullScreenWindowState = WindowState == WindowState.Minimized
					? lastNonMinimizedState
					: (WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal);
				preFullScreenNormalBounds = CaptureCurrentNormalBounds();

				if (hwnd != 0) {
					WindowPlacement placement = new() { Length = Marshal.SizeOf<WindowPlacement>() };
					savedHasPlacement = GetWindowPlacement(hwnd, ref placement);
					savedPlacement = placement;
					savedHwndStyle = GetWindowLongAuto(hwnd, GwlStyle);
					savedHwndExStyle = GetWindowLongAuto(hwnd, GwlExStyle);
					usedNativeFullScreen = true;

					NativeRect monitorRect = GetCurrentMonitorPixelBounds(hwnd);
					SetValue(IsFullScreenPropertyKey, true);
					SetValue(IsImmersiveFullScreenPropertyKey, targetImmersive);

					SetWindowLongAuto(hwnd, GwlStyle, (nint)((long)savedHwndStyle & ~FullScreenStripStyle));
					SetWindowLongAuto(hwnd, GwlExStyle, (nint)((long)savedHwndExStyle & ~FullScreenStripExStyle));
					SetWindowPos(
						hwnd,
						0,
						monitorRect.Left,
						monitorRect.Top,
						Math.Max(100, monitorRect.Right - monitorRect.Left),
						Math.Max(100, monitorRect.Bottom - monitorRect.Top),
						(ShowActivated ? 0u : SwpNoActivate | SwpNoZOrder) | SwpNoOwnerZOrder | SwpFrameChanged);
				} else {
					usedNativeFullScreen = false;
					savedWindowState = WindowState;
					savedWindowStyle = WindowStyle;
					savedRestoreBounds = WindowState == WindowState.Normal
						? new Rect(Left, Top, Width, Height)
						: RestoreBounds;

					Rect monitorDipBounds = GetCurrentMonitorDipBounds();
					SetValue(IsFullScreenPropertyKey, true);
					SetValue(IsImmersiveFullScreenPropertyKey, targetImmersive);
					WindowStyle = WindowStyle.None;
					WindowState = WindowState.Normal;
					Left = monitorDipBounds.Left;
					Top = monitorDipBounds.Top;
					Width = monitorDipBounds.Width;
					Height = monitorDipBounds.Height;
				}

				if (IsVisible && ShowActivated) {
					Activate();
				}
				transitioned = true;
			} else {
				SetValue(IsImmersiveFullScreenPropertyKey, false);
				SetValue(IsFullScreenPropertyKey, false);

				if (usedNativeFullScreen && hwnd != 0) {
					usedNativeFullScreen = false;
					SetWindowLongAuto(hwnd, GwlStyle, (nint)((long)savedHwndStyle & ~(WsMaximize | WsMinimize)));
					SetWindowLongAuto(hwnd, GwlExStyle, savedHwndExStyle);

					if (savedHasPlacement) {
						WindowPlacement restore = savedPlacement;
						restore.Length = Marshal.SizeOf<WindowPlacement>();
						if (restore.ShowCmd == SwShowMinimized) {
							restore.ShowCmd = ShowActivated ? SwShowNormal : SwShowNoActivate;
						} else if (!ShowActivated && restore.ShowCmd == SwShowNormal) {
							restore.ShowCmd = SwShowNoActivate;
						}
						SetWindowPlacement(hwnd, ref restore);
					}

					SetWindowPos(
						hwnd,
						0,
						0,
						0,
						0,
						0,
						(ShowActivated ? 0u : SwpNoActivate) | SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoOwnerZOrder | SwpFrameChanged);
					WindowFrameTheme.Apply(hwnd, WindowFrameTheme.IsDark());
				} else {
					usedNativeFullScreen = false;
					WindowStyle = savedWindowStyle;
					if (savedRestoreBounds.Width >= 100 && savedRestoreBounds.Height >= 100
						&& double.IsFinite(savedRestoreBounds.Left) && double.IsFinite(savedRestoreBounds.Top)) {
						Left = savedRestoreBounds.Left;
						Top = savedRestoreBounds.Top;
						Width = savedRestoreBounds.Width;
						Height = savedRestoreBounds.Height;
					}

					WindowState = savedWindowState == WindowState.Minimized ? WindowState.Normal : savedWindowState;
					if (hwnd != 0) {
						WindowFrameTheme.Apply(hwnd, WindowFrameTheme.IsDark());
					}
				}

				lastNonMinimizedState = preFullScreenWindowState;
				if (IsValidBounds(preFullScreenNormalBounds)) {
					lastNormalBounds = preFullScreenNormalBounds;
				}

				if (IsVisible && ShowActivated) {
					Activate();
				}
				transitioned = true;
			}
		} finally {
			isTransitioningFullScreen = false;
		}

		if (transitioned) {
			if (targetFull && usedNativeFullScreen) {
				_ = Dispatcher.BeginInvoke(ReassertFullScreenBounds, DispatcherPriority.ApplicationIdle);
			}
			if (fullChanged) {
				FullScreenChanged?.Invoke(this, targetFull);
			}
			if (immersiveChanged) {
				ImmersiveFullScreenChanged?.Invoke(this, targetImmersive);
			}
			_ = Dispatcher.BeginInvoke(() => EnsureValidKeyboardFocus(reclaimFromOwnedWindow: true), DispatcherPriority.Input);
		}
	}

	public void ReassertFullScreenBounds() {
		if (!IsFullScreen || isTransitioningFullScreen || !usedNativeFullScreen || !IsVisible || WindowState == WindowState.Minimized) {
			return;
		}

		nint hwnd = WindowHandle != 0 ? WindowHandle : new WindowInteropHelper(this).Handle;
		if (hwnd == 0 || IsIconic(hwnd)) {
			return;
		}

		isTransitioningFullScreen = true;
		try {
			bool styleChanged = false;
			nint currentStyle = GetWindowLongAuto(hwnd, GwlStyle);
			if (((long)currentStyle & FullScreenStripStyle) != 0) {
				SetWindowLongAuto(hwnd, GwlStyle, (nint)((long)currentStyle & ~FullScreenStripStyle));
				styleChanged = true;
			}
			nint currentExStyle = GetWindowLongAuto(hwnd, GwlExStyle);
			if (((long)currentExStyle & FullScreenStripExStyle) != 0) {
				SetWindowLongAuto(hwnd, GwlExStyle, (nint)((long)currentExStyle & ~FullScreenStripExStyle));
				styleChanged = true;
			}

			NativeRect monitorRect = GetCurrentMonitorPixelBounds(hwnd);
			int targetWidth = Math.Max(100, monitorRect.Right - monitorRect.Left);
			int targetHeight = Math.Max(100, monitorRect.Bottom - monitorRect.Top);
			bool boundsMatch = GetWindowRect(hwnd, out NativeRect actualRect)
				&& actualRect.Left == monitorRect.Left
				&& actualRect.Top == monitorRect.Top
				&& (actualRect.Right - actualRect.Left) == targetWidth
				&& (actualRect.Bottom - actualRect.Top) == targetHeight;

			uint flags = SwpNoOwnerZOrder | (ShowActivated ? 0u : SwpNoActivate);
			if (boundsMatch) {
				flags |= SwpNoMove | SwpNoSize;
			}
			if (styleChanged) {
				flags |= SwpFrameChanged;
			}

			SetWindowPos(
				hwnd,
				0,
				monitorRect.Left,
				monitorRect.Top,
				targetWidth,
				targetHeight,
				flags);
		} finally {
			isTransitioningFullScreen = false;
		}
	}

	private static NativeRect GetCurrentMonitorPixelBounds(nint hwnd) {
		if (hwnd != 0) {
			nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
			if (monitor != 0) {
				MonitorInfo info = new() { cbSize = Marshal.SizeOf<MonitorInfo>() };
				if (GetMonitorInfo(monitor, ref info)
					&& (info.rcMonitor.Right - info.rcMonitor.Left) >= 100
					&& (info.rcMonitor.Bottom - info.rcMonitor.Top) >= 100) {
					return info.rcMonitor;
				}
			}
		}

		return new NativeRect {
			Left = 0,
			Top = 0,
			Right = Math.Max(800, (int)Math.Round(SystemParameters.PrimaryScreenWidth)),
			Bottom = Math.Max(600, (int)Math.Round(SystemParameters.PrimaryScreenHeight)),
		};
	}

	private Rect GetCurrentMonitorDipBounds() {
		nint hwnd = WindowHandle != 0 ? WindowHandle : new WindowInteropHelper(this).Handle;
		if (hwnd != 0) {
			nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
			if (monitor != 0) {
				MonitorInfo info = new() { cbSize = Marshal.SizeOf<MonitorInfo>() };
				if (GetMonitorInfo(monitor, ref info)) {
					PresentationSource? source = PresentationSource.FromVisual(this);
					if (source?.CompositionTarget != null) {
						Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
						Point topLeft = fromDevice.Transform(new Point(info.rcMonitor.Left, info.rcMonitor.Top));
						Point bottomRight = fromDevice.Transform(new Point(info.rcMonitor.Right, info.rcMonitor.Bottom));
						double w = bottomRight.X - topLeft.X;
						double h = bottomRight.Y - topLeft.Y;
						if (w >= 100 && h >= 100) {
							return new Rect(topLeft, bottomRight);
						}
					}

					DpiScale dpi = VisualTreeHelper.GetDpi(this);
					double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1d;
					double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1d;
					return new Rect(
						info.rcMonitor.Left / scaleX,
						info.rcMonitor.Top / scaleY,
						(info.rcMonitor.Right - info.rcMonitor.Left) / scaleX,
						(info.rcMonitor.Bottom - info.rcMonitor.Top) / scaleY);
				}
			}
		}

		return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
	}

	private const uint MonitorDefaultToNearest = 0x00000002;
	private const int GwlStyle = -16;
	private const int GwlExStyle = -20;
	private const int SwShowNormal = 1;
	private const int SwShowMinimized = 2;

	private const long WsCaption = 0x00C00000L;
	private const long WsThickFrame = 0x00040000L;
	private const long WsMinimizeBox = 0x00020000L;
	private const long WsMaximizeBox = 0x00010000L;
	private const long WsSysMenu = 0x00080000L;
	private const long WsMaximize = 0x01000000L;
	private const long WsMinimize = 0x20000000L;
	private const long FullScreenStripStyle = WsCaption | WsThickFrame | WsMinimizeBox | WsMaximizeBox | WsSysMenu | WsMaximize;

	private const long WsExDlgModalFrame = 0x00000001L;
	private const long WsExWindowEdge = 0x00000100L;
	private const long WsExClientEdge = 0x00000200L;
	private const long WsExStaticEdge = 0x00020000L;
	private const long FullScreenStripExStyle = WsExDlgModalFrame | WsExWindowEdge | WsExClientEdge | WsExStaticEdge;

	private const uint SwpNoSize = 0x0001;
	private const uint SwpNoMove = 0x0002;
	private const uint SwpNoZOrder = 0x0004;
	private const uint SwpNoActivate = 0x0010;
	private const uint SwpFrameChanged = 0x0020;
	private const uint SwpNoOwnerZOrder = 0x0200;
	private const int SwShowNoActivate = 4;

	private const int WmKeyDown = 0x0100;
	private const int WmSysKeyDown = 0x0104;
	private const int WmLButtonDown = 0x0201;
	private const int WmRButtonDown = 0x0204;
	private const int WmMButtonDown = 0x0207;
	private const int WmXButtonDown = 0x020B;
	private const int WmParentNotify = 0x0210;
	private const int WmDestroy = 0x0002;

	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint {
		public int X;
		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeRect {
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct WindowPlacement {
		public int Length;
		public int Flags;
		public int ShowCmd;
		public NativePoint PtMinPosition;
		public NativePoint PtMaxPosition;
		public NativeRect RcNormalPosition;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MonitorInfo {
		public int cbSize;
		public NativeRect rcMonitor;
		public NativeRect rcWork;
		public uint dwFlags;
	}

	private static nint GetWindowLongAuto(nint hWnd, int nIndex) =>
		IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);

	private static nint SetWindowLongAuto(nint hWnd, int nIndex, nint dwNewLong) =>
		IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, (int)dwNewLong);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MonitorInfo lpmi);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetWindowPlacement(nint hWnd, ref WindowPlacement lpwndpl);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPlacement(nint hWnd, ref WindowPlacement lpwndpl);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
	private static extern int GetWindowLong32(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
	private static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
	private static extern int SetWindowLong32(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
	private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

	[DllImport("user32.dll")]
	private static extern nint GetFocus();

	[DllImport("user32.dll")]
	private static extern nint SetFocus(nint hWnd);

	[DllImport("user32.dll")]
	private static extern nint GetActiveWindow();

	[DllImport("user32.dll")]
	private static extern nint SetActiveWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern nint GetWindow(nint hWnd, uint uCmd);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetWindowRect(nint hWnd, out NativeRect lpRect);

	[DllImport("user32.dll")]
	private static extern bool IsChild(nint hWndParent, nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hWnd);

	private const uint GwOwner = 4;

	public static bool IsOwnedByOrChildOf(nint ownerHwnd, nint targetHwnd) {
		if (ownerHwnd == 0 || targetHwnd == 0 || ownerHwnd == targetHwnd) {
			return false;
		}
		if (IsChild(ownerHwnd, targetHwnd)) {
			return true;
		}
		nint current = targetHwnd;
		for (int depth = 0; depth < 16 && current != 0; depth++) {
			nint owner = GetWindow(current, GwOwner);
			if (owner == ownerHwnd) {
				return true;
			}
			if (owner != 0 && IsChild(ownerHwnd, owner)) {
				return true;
			}
			current = owner;
		}
		return false;
	}

	public static void RestoreWindowKeyboardFocus(Window? window, bool reclaimFromOwnedWindow = false) {
		if (window is WindowBase windowBase) {
			windowBase.EnsureValidKeyboardFocus(reclaimFromOwnedWindow);
		} else if (window is { IsVisible: true }) {
			if (reclaimFromOwnedWindow) {
				window.Activate();
			}
			window.Focus();
		}
	}

	public void EnsureValidKeyboardFocus() => EnsureValidKeyboardFocus(reclaimFromOwnedWindow: false);

	internal readonly record struct FocusRecoveryDecision(
		bool HasStrandedOwnedOrChildFocus,
		bool WindowIsActiveOnThread,
		bool ShouldActivateOwner,
		bool ShouldReclaimWin32Focus,
		bool ShouldRestoreWpfFocus
	);

	internal static FocusRecoveryDecision EvaluateFocusRecovery(
		nint hwnd,
		nint win32Focus,
		nint activeHwnd,
		nint foregroundHwnd,
		bool isActive,
		bool focusIsOwnedOrChild,
		bool focusWindowVisible,
		bool activeIsOwnedOrChild,
		bool activeWindowVisible,
		bool foregroundIsOwnedOrChild,
		bool hasLiveWpfFocus,
		bool reclaimFromOwnedWindow) {
		bool anotherWindowOnOurThreadIsActive = activeHwnd != 0 && activeHwnd != hwnd && !activeIsOwnedOrChild;
		bool otherWindowHasForeground = foregroundHwnd != 0 && foregroundHwnd != hwnd && !foregroundIsOwnedOrChild;

		bool hasStrandedOwnedOrChildFocus = !anotherWindowOnOurThreadIsActive
			&& ((focusIsOwnedOrChild && (!focusWindowVisible || reclaimFromOwnedWindow))
				|| (activeIsOwnedOrChild && (!activeWindowVisible || reclaimFromOwnedWindow)));

		bool windowIsActiveOnThread = !anotherWindowOnOurThreadIsActive
			&& (isActive
				|| activeHwnd == hwnd
				|| activeIsOwnedOrChild
				|| foregroundHwnd == hwnd
				|| foregroundIsOwnedOrChild
				|| (reclaimFromOwnedWindow && !otherWindowHasForeground && activeHwnd == 0));

		bool shouldReclaimWin32Focus = hasStrandedOwnedOrChildFocus || (win32Focus == 0 && windowIsActiveOnThread);
		bool shouldActivateOwner = shouldReclaimWin32Focus
			&& activeHwnd != hwnd
			&& (activeIsOwnedOrChild || (!otherWindowHasForeground && windowIsActiveOnThread));

		bool win32FocusWillMatchOwner = win32Focus == hwnd || shouldReclaimWin32Focus;
		bool shouldRestoreWpfFocus = !(hasLiveWpfFocus && !hasStrandedOwnedOrChildFocus && win32Focus == hwnd)
			&& (windowIsActiveOnThread || win32FocusWillMatchOwner);

		return new FocusRecoveryDecision(
			hasStrandedOwnedOrChildFocus,
			windowIsActiveOnThread,
			shouldActivateOwner,
			shouldReclaimWin32Focus,
			shouldRestoreWpfFocus
		);
	}

	public void EnsureValidKeyboardFocus(bool reclaimFromOwnedWindow) {
		if (!IsVisible || PresentationSource.FromVisual(this) is not HwndSource { IsDisposed: false } source) {
			return;
		}
		nint hwnd = source.Handle;
		if (hwnd == 0) {
			return;
		}

		nint win32Focus = GetFocus();
		nint activeHwnd = GetActiveWindow();
		nint foregroundHwnd = GetForegroundWindow();

		bool focusIsOwnedOrChild = win32Focus != 0 && win32Focus != hwnd && IsOwnedByOrChildOf(hwnd, win32Focus);
		bool activeIsOwnedOrChild = activeHwnd != 0 && activeHwnd != hwnd && IsOwnedByOrChildOf(hwnd, activeHwnd);
		bool foregroundIsOwnedOrChild = foregroundHwnd != 0 && foregroundHwnd != hwnd && IsOwnedByOrChildOf(hwnd, foregroundHwnd);
		bool hasLiveWpfFocus = ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject);

		FocusRecoveryDecision decision = EvaluateFocusRecovery(
			hwnd,
			win32Focus,
			activeHwnd,
			foregroundHwnd,
			IsActive,
			focusIsOwnedOrChild,
			focusIsOwnedOrChild && IsWindowVisible(win32Focus),
			activeIsOwnedOrChild,
			activeIsOwnedOrChild && IsWindowVisible(activeHwnd),
			foregroundIsOwnedOrChild,
			hasLiveWpfFocus,
			reclaimFromOwnedWindow);

		if (decision.ShouldReclaimWin32Focus) {
			if (decision.ShouldActivateOwner) {
				SetActiveWindow(hwnd);
			}
			SetFocus(hwnd);
			win32Focus = GetFocus();
		}

		if (hasLiveWpfFocus && !decision.HasStrandedOwnedOrChildFocus && win32Focus == hwnd) {
			return;
		}

		if (decision.WindowIsActiveOnThread || win32Focus == hwnd) {
			DependencyObject? logical = FocusManager.GetFocusedElement(this) as DependencyObject;
			if (logical is IInputElement logicalInput
				&& !ReferenceEquals(logical, this)
				&& ShortcutInputGuard.IsLiveInputElement(logical)
				&& !ShortcutInputGuard.IsTextInputElement(logical)) {
				logicalInput.Focus();
				Keyboard.Focus(logicalInput);
			}
			if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
				if (Content is FrameworkElement { Focusable: true } contentElement && ShortcutInputGuard.IsLiveInputElement(contentElement)) {
					contentElement.Focus();
					Keyboard.Focus(contentElement);
				}
				if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
					Focus();
					Keyboard.Focus(this);
				}
			}
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) {
		switch (msg) {
			case WmKeyDown:
			case WmSysKeyDown:
				if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
					EnsureValidKeyboardFocus();
				}
				break;
			case WmLButtonDown:
			case WmRButtonDown:
			case WmMButtonDown:
			case WmXButtonDown:
				RestoreIfWin32FocusStranded();
				break;
			case WmParentNotify:
				if (((int)wParam & 0xFFFF) == WmDestroy) {
					RestoreIfWin32FocusStranded();
				}
				break;
		}
		return 0;
	}

	private void RestoreIfWin32FocusStranded() {
		if (WindowHandle == 0) {
			return;
		}
		nint win32Focus = GetFocus();
		if (win32Focus == 0 || (win32Focus != WindowHandle && IsOwnedByOrChildOf(WindowHandle, win32Focus) && !IsWindowVisible(win32Focus))) {
			EnsureValidKeyboardFocus();
		}
	}

	public Window? CenterToOwner {
		get => (Window?)GetValue(CenterToOwnerProperty);
		set => SetValue(CenterToOwnerProperty, value);
	}

	public static readonly DependencyProperty CenterToOwnerProperty = DependencyProperty.Register(
		nameof(CenterToOwner),
		typeof(Window),
		typeof(WindowBase),
		new PropertyMetadata(null)
	);

	public ResizeMode? MyResizeMode { get; set; }

	public DialogCaptionButtons CaptionButtons { get; set; }

	protected override void OnKeyDown(KeyEventArgs e) {
		base.OnKeyDown(e);

		// Window-level safety net so fullscreen can always be exited even if a child dispatcher missed the key.
		if (!e.Handled && IsFullScreen) {
			Key key = ShortcutGesture.ResolveEventKey(e);
			ModifierKeys mods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
			bool matchesImmersive = ShortcutService.Instance?.MatchesKey(ShortcutActions.GlobalToggleImmersiveFullscreen, key, mods, e.IsRepeat)
				?? (key == Key.F12 && mods == ModifierKeys.None);
			if (matchesImmersive) {
				ToggleImmersiveFullScreen();
				e.Handled = true;
				return;
			}
			bool matchesToggle = ShortcutService.Instance?.MatchesKey(ShortcutActions.GlobalToggleFullscreen, key, mods, e.IsRepeat)
				?? (key == Key.F11 && mods == ModifierKeys.None);
			if (matchesToggle) {
				ToggleFullScreen();
				e.Handled = true;
			}
		}
	}

	protected override void OnMouseDown(MouseButtonEventArgs e) {
		base.OnMouseDown(e);

		if (Content is FrameworkElement frameworkElement) {
			frameworkElement.Focus();
		}

		if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)
			|| (WindowHandle != 0 && GetFocus() is nint f && (f == 0 || (f != WindowHandle && IsOwnedByOrChildOf(WindowHandle, f) && !IsWindowVisible(f))))) {
			EnsureValidKeyboardFocus();
		}
	}

	protected override void OnActivated(EventArgs e) {
		base.OnActivated(e);

		if (IsFullScreen && !isTransitioningFullScreen && usedNativeFullScreen) {
			ReassertFullScreenBounds();
			_ = Dispatcher.BeginInvoke(ReassertFullScreenBounds, DispatcherPriority.Input);
		}
	}

	protected override void OnStateChanged(EventArgs e) {
		base.OnStateChanged(e);

		if (IsFullScreen || isTransitioningFullScreen) {
			return;
		}

		if (WindowState != WindowState.Minimized) {
			lastNonMinimizedState = WindowState;
		}

		if (WindowState == WindowState.Normal) {
			Rect current = new(Left, Top, Width, Height);
			if (IsValidBounds(current)) {
				lastNormalBounds = current;
			}
		} else if (!IsValidBounds(lastNormalBounds) && IsValidBounds(RestoreBounds)) {
			lastNormalBounds = RestoreBounds;
		}
	}

	protected override void OnLocationChanged(EventArgs e) {
		base.OnLocationChanged(e);

		if (IsFullScreen || isTransitioningFullScreen || WindowState != WindowState.Normal) {
			return;
		}

		Rect current = new(Left, Top, Width, Height);
		if (IsValidBounds(current)) {
			lastNormalBounds = current;
		}
	}

	protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) {
		base.OnRenderSizeChanged(sizeInfo);

		if (IsFullScreen || isTransitioningFullScreen || WindowState != WindowState.Normal) {
			return;
		}

		Rect current = new(Left, Top, Width, Height);
		if (IsValidBounds(current)) {
			lastNormalBounds = current;
		}
	}

	protected override void OnSourceInitialized(EventArgs e) {
		base.OnSourceInitialized(e);

		HwndSource = PresentationSource.FromVisual(this) as HwndSource;
		HwndSource?.AddHook(WndProc);
		WindowHandle = HwndSource?.Handle ?? new WindowInteropHelper(this).EnsureHandle();
		Language = LocalizationService.Instance.CurrentXmlLanguage;
		WindowFrameTheme.Apply(WindowHandle, WindowFrameTheme.IsDark());

		if (CenterToOwner != null) {
			double ownerLeft = CenterToOwner.Left;
			double ownerTop = CenterToOwner.Top;
			double ownerWidth = CenterToOwner.ActualWidth;
			double ownerHeight = CenterToOwner.ActualHeight;

			Left = ownerLeft + ((ownerWidth - ActualWidth) / 2);
			Top = ownerTop + ((ownerHeight - ActualHeight) / 2);
		}

		if (MyResizeMode != null) {
			ResizeMode = MyResizeMode.Value;
		}

		// Setting ResizeMode puts the minimize and maximize buttons back.
		switch (CaptionButtons) {
			case DialogCaptionButtons.HideMinimize:
				this.HideMinimizeButton();
				break;
			case DialogCaptionButtons.HideMinimizeAndMaximize:
				this.HideMinimizeAndMaximizeButtons();
				break;
		}
	}

	protected override void OnClosed(EventArgs e) {
		HwndSource?.RemoveHook(WndProc);
		base.OnClosed(e);
	}

}
