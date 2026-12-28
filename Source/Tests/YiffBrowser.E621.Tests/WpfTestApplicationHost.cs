using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;

namespace YiffBrowser.E621.Tests;

internal static class WpfTestApplicationHost {
	private const int GwlExStyle = -20;
	private const long WsExToolWindow = 0x00000080L;
	private const long WsExNoActivate = 0x08000000L;
	private const int DwmwaCloak = 13;
	private const int WmMouseActivate = 0x0021;
	private const int MaNoActivate = 3;
	private const int WmWindowPosChanging = 0x0046;
	private const uint SwpNoActivate = 0x0010;

	private static readonly Lock InitLock = new();
	private static readonly Lock RunLock = new();
	private static Dispatcher? uiDispatcher;

	[StructLayout(LayoutKind.Sequential)]
	private struct WindowPos {
		public nint Hwnd;
		public nint HwndInsertAfter;
		public int X;
		public int Y;
		public int Cx;
		public int Cy;
		public uint Flags;
	}

	/// <summary>
	/// Prevents a WPF test window from flashing visibly on screen, appearing in the taskbar/Alt+Tab,
	/// or stealing OS foreground focus from other running apps (such as fullscreen games).
	/// </summary>
	public static T CloakWindow<T>(T window) where T : Window {
		window.ShowInTaskbar = false;
		window.ShowActivated = false;

		nint existingHwnd = new WindowInteropHelper(window).Handle;
		if (existingHwnd != 0) {
			ApplyCloak(existingHwnd, attachNoActivateHook: true);
		} else {
			window.SourceInitialized += OnCloakedWindowSourceInitialized;
		}

		return window;
	}

	/// <summary>
	/// Cloaks a WPF <see cref="Popup"/> HWND via DWM as soon as it opens so off-screen test popups
	/// clamped back onto the monitor by WPF never flash visibly on screen.
	/// </summary>
	public static Popup CloakPopup(Popup popup) {
		popup.Opened += OnCloakedPopupOpened;
		return popup;
	}

	private static void OnCloakedWindowSourceInitialized(object? sender, EventArgs e) {
		if (sender is not Window window) {
			return;
		}

		window.SourceInitialized -= OnCloakedWindowSourceInitialized;
		nint hwnd = new WindowInteropHelper(window).Handle;
		if (hwnd != 0) {
			ApplyCloak(hwnd, attachNoActivateHook: true);
		}
	}

	private static void OnCloakedPopupOpened(object? sender, EventArgs e) {
		if (sender is not Popup { Child: { } child }) {
			return;
		}

		if (PresentationSource.FromVisual(child) is HwndSource { Handle: not 0 } source) {
			ApplyCloak(source.Handle, attachNoActivateHook: true);
		}
	}

	private static void ApplyCloak(nint hwnd, bool attachNoActivateHook) {
		long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
		long cloakedExStyle = exStyle | WsExToolWindow | WsExNoActivate;
		if (cloakedExStyle != exStyle) {
			SetWindowLongPtr(hwnd, GwlExStyle, new nint(cloakedExStyle));
		}

		int cloak = 1;
		_ = DwmSetWindowAttribute(hwnd, DwmwaCloak, ref cloak, sizeof(int));

		if (attachNoActivateHook && HwndSource.FromHwnd(hwnd) is { IsDisposed: false } source) {
			source.AddHook(SuppressActivationHook);
		}
	}

	private static nint SuppressActivationHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) {
		if (msg == WmMouseActivate) {
			handled = true;
			return MaNoActivate;
		}

		if (msg == WmWindowPosChanging && lParam != 0) {
			WindowPos wp = Marshal.PtrToStructure<WindowPos>(lParam);
			if ((wp.Flags & SwpNoActivate) == 0) {
				wp.Flags |= SwpNoActivate;
				Marshal.StructureToPtr(wp, lParam, false);
			}
		}

		return 0;
	}

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
	private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
	private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

	public static void Run(Action action) {
		Dispatcher dispatcher = EnsureDispatcher();
		if (dispatcher.CheckAccess()) {
			action();
			return;
		}

		Exception? failure = null;
		lock (RunLock) {
			dispatcher.Invoke(() => {
				try {
					action();
				} catch (Exception ex) {
					failure = ex;
				}
			});
		}

		if (failure != null) {
			ExceptionDispatchInfo.Capture(failure).Throw();
		}
	}

	private static Dispatcher EnsureDispatcher() {
		lock (InitLock) {
			if (uiDispatcher != null && !uiDispatcher.HasShutdownStarted && !uiDispatcher.HasShutdownFinished) {
				return uiDispatcher;
			}

			if (Application.Current is { Dispatcher: { HasShutdownStarted: false, HasShutdownFinished: false } existing }) {
				existing.Invoke(EnsureThemeResourcesLoaded);
				uiDispatcher = existing;
				return existing;
			}

			using ManualResetEventSlim ready = new(false);
			Exception? startupError = null;

			Thread thread = new(() => {
				try {
					Application app = Application.Current ?? new Application {
						ShutdownMode = ShutdownMode.OnExplicitShutdown,
					};
					EnsureThemeResourcesLoaded();
					uiDispatcher = Dispatcher.CurrentDispatcher;
					ready.Set();
					Dispatcher.Run();
				} catch (Exception ex) {
					startupError = ex;
					ready.Set();
				}
			}) {
				IsBackground = true,
				Name = "YiffBrowser.WpfTestApplicationHost",
			};

			thread.SetApartmentState(ApartmentState.STA);
			thread.Start();
			ready.Wait();

			if (startupError != null) {
				ExceptionDispatchInfo.Capture(startupError).Throw();
			}

			return uiDispatcher!;
		}
	}

	private static void EnsureThemeResourcesLoaded() {
		Application? app = Application.Current;
		if (app == null) {
			return;
		}

		bool hasFrameworkTheme = app.Resources.MergedDictionaries.Any(d =>
			d.Source != null && d.Source.OriginalString.Contains("FrameworkTheme.xaml", StringComparison.OrdinalIgnoreCase));
		if (hasFrameworkTheme) {
			return;
		}

		app.Resources.MergedDictionaries.Add(new ResourceDictionary {
			Source = new Uri("pack://application:,,,/HandyControl;component/Themes/Theme.xaml", UriKind.Absolute),
		});
		app.Resources.MergedDictionaries.Add(new ResourceDictionary {
			Source = new Uri("pack://application:,,,/HandyControl;component/Themes/Basic/Colors/Dark.xaml", UriKind.Absolute),
		});
		app.Resources.MergedDictionaries.Add(new ResourceDictionary {
			Source = new Uri("pack://application:,,,/YiffBrowser.BaseFramework;component/Resources/FrameworkTheme.xaml", UriKind.Absolute),
		});
		app.Resources.MergedDictionaries.Add(new ResourceDictionary {
			Source = new Uri("pack://application:,,,/YiffBrowser.Resources;component/Dark.xaml", UriKind.Absolute),
		});
	}
}
