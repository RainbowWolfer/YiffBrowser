using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace YiffBrowser.E621.Tests;

internal static class WpfTestApplicationHost {
	private static readonly Lock InitLock = new();
	private static readonly Lock RunLock = new();
	private static Dispatcher? uiDispatcher;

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
