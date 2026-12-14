using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Extensions;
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

	public event EventHandler<bool>? FullScreenChanged;

	private WindowState savedWindowState;
	private WindowStyle savedWindowStyle = WindowStyle.SingleBorderWindow;
	private ResizeMode savedResizeMode = ResizeMode.CanResizeWithGrip;
	private Rect savedRestoreBounds;

	public nint WindowHandle { get; private set; }
	public HwndSource? HwndSource { get; private set; }

	public void ToggleFullScreen() => SetFullScreen(!IsFullScreen);

	public void SetFullScreen(bool enable) {
		if (IsFullScreen == enable) {
			return;
		}

		if (enable) {
			savedWindowState = WindowState;
			savedWindowStyle = WindowStyle;
			savedResizeMode = ResizeMode;
			savedRestoreBounds = WindowState == WindowState.Normal
				? new Rect(Left, Top, Width, Height)
				: RestoreBounds;

			Rect monitorDipBounds = GetCurrentMonitorDipBounds();
			WindowStyle = WindowStyle.None;
			ResizeMode = ResizeMode.NoResize;
			WindowState = WindowState.Normal;
			Left = monitorDipBounds.Left;
			Top = monitorDipBounds.Top;
			Width = monitorDipBounds.Width;
			Height = monitorDipBounds.Height;

			SetValue(IsFullScreenPropertyKey, true);
			FullScreenChanged?.Invoke(this, true);
			Activate();
		} else {
			WindowStyle = savedWindowStyle;
			ResizeMode = savedResizeMode;
			if (savedRestoreBounds.Width >= 100 && savedRestoreBounds.Height >= 100
				&& double.IsFinite(savedRestoreBounds.Left) && double.IsFinite(savedRestoreBounds.Top)) {
				Left = savedRestoreBounds.Left;
				Top = savedRestoreBounds.Top;
				Width = savedRestoreBounds.Width;
				Height = savedRestoreBounds.Height;
			}

			WindowState = savedWindowState == WindowState.Minimized ? WindowState.Normal : savedWindowState;

			nint hwnd = WindowHandle != 0 ? WindowHandle : new WindowInteropHelper(this).Handle;
			if (hwnd != 0) {
				WindowFrameTheme.Apply(hwnd, WindowFrameTheme.IsDark());
			}

			SetValue(IsFullScreenPropertyKey, false);
			FullScreenChanged?.Invoke(this, false);
			Activate();
		}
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

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeRect {
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MonitorInfo {
		public int cbSize;
		public NativeRect rcMonitor;
		public NativeRect rcWork;
		public uint dwFlags;
	}

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MonitorInfo lpmi);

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

	protected override void OnMouseDown(MouseButtonEventArgs e) {
		base.OnMouseDown(e);

		if (Content is FrameworkElement frameworkElement) {
			frameworkElement.Focus();
		}
	}

	protected override void OnSourceInitialized(EventArgs e) {
		base.OnSourceInitialized(e);

		HwndSource = PresentationSource.FromVisual(this) as HwndSource;
		WindowHandle = HwndSource?.Handle ?? new WindowInteropHelper(this).EnsureHandle();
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

}
