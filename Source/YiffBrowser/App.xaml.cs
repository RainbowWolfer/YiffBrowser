using Autofac;
using RW.Base.WPF;
using RW.Base.WPF.Configs;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.Interfaces;
using RW.Base.WPF.ViewModels;
using RW.Common.Helpers;
using RW.Common.WPF;
using RW.Common.WPF.Helpers;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModelServices;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Views;
using YiffBrowser.Services;
#if WPF_INSPECTOR
using WpfVisualTreeMcp.Inspector;
#endif
#if DEBUG
using MAX.MCP.WpfProbe;
#endif

namespace YiffBrowser;

public partial class App : ApplicationBase {
	public static App Instance { get => field!; private set; }

	private static Window[] MainWindows { get; set; } = [];

	private static readonly Stopwatch startupStopWatch = Stopwatch.StartNew();

	private ModuleNavigationActions? moduleNavigationActions;
#if DEBUG
	private ProbeHost? wpfBuddyProbe;
#endif

	static App() {
		DebugConfig.Print = o => Debug.WriteLine(o);
		//DebugConfig.DebuggerBreak = Debugger.Break;

		ControlConfig.DefaultDirectParameter = false;

		ToolTipServiceFix.Apply();
		FileActionHelper.OnException = ex => Debug.WriteLine(ex);
	}

	protected override bool EnablePipeServerStream => false;

	public E621MainWindow? Window_E621 { get; private set; }
	public E621MainWindow? Window_E926 { get; private set; }
	public E621MainWindow? Window_E6AI { get; private set; }

	private AppLogService AppLog { get; }
	private AppSettingsService AppSettingsService { get; }
	private AppProfileService AppProfileService { get; }

	private SystemTrayIconService SystemTrayIconService { get; }

	private bool isRestoringWindows;

	public App() {
		Instance = this;

		string appDirectory = AppDomain.CurrentDomain.BaseDirectory;
		string _ = Directory.GetCurrentDirectory();
		Directory.SetCurrentDirectory(appDirectory);

		ShutdownMode = ShutdownMode.OnExplicitShutdown;

		AppFolderConfig folderConfig = (AppFolderConfig)FolderConfig;

		AppLog = new AppLogService(folderConfig);
		AppLog.For<App>().Info(
			"Starting {App} {Version} ({Mode}), logs at {LogDir}",
			AppConfig.DisplayAppName,
			AppManager.AppVersion.FullVersion,
			AppManager.BuildMode,
			AppLog.LogDirectory);

		FileActionHelper.OnException = ex => {
			Debug.WriteLine(ex);
			AppLog.For("FileAction").Error(ex, "File action failed");
		};

		AppSettingsService = new AppSettingsService(folderConfig);
		AppSettingsService.LoadSettings();

		AppProfileService = new AppProfileService(folderConfig);
		AppProfileService.LoadSettings();

		SystemTrayIconService = new SystemTrayIconService();

		CustomInitialize.Initialize();

		DispatcherUnhandledException += (_, args) => {
			FlushSessionState();
			AppLog.For<App>().Fatal(args.Exception, "DispatcherUnhandledException");
			Debug.WriteLine(args.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += (_, args) => {
			FlushSessionState();
			if (args.ExceptionObject is Exception exception) {
				AppLog.For<App>().Fatal(exception, "AppDomain.UnhandledException");
			} else {
				AppLog.For<App>().Fatal("AppDomain.UnhandledException: {Object}", args.ExceptionObject);
			}
			Debug.WriteLine(args.ExceptionObject);
		};

		//FocusDebugLoop();
	}

	private void FocusDebugLoop() => Dispatcher.Invoke(async () => {
		while (true) {
			Debug.WriteLine($"KeyboardFocus: {Keyboard.FocusedElement}");
			Window? mainWindow = GetMainWindows().FirstOrDefault(x => x.IsActive);
			if (mainWindow != null) {
				Debug.WriteLine($"FocusManager: {FocusManager.GetFocusedElement(mainWindow)}");
			}

			await Task.Delay(1000);
		}
	});

	protected override IStatusReport InitializeStatusReport() {
		StatusReport statusReport = new();
		return statusReport;
	}

	protected override void BeforeTotalShutdown() {
#if WPF_INSPECTOR
		StopWpfVisualTreeInspector();
#endif
#if DEBUG
		StopWpfBuddyProbe();
#endif
		AppLog.For<App>().Info("Shutting down");
		FlushSessionState();
		base.BeforeTotalShutdown();
		SystemTrayIconService.Disable();
		AppLog.Shutdown();
	}

	private void FlushSessionState() {
		try {
			CaptureAllWindowStates();
			AppProfileService.FlushSave();
		} catch (Exception ex) {
			AppLog.For<App>().Error(ex, "Failed to flush window session state");
			Debug.WriteLine(ex);
		}

		try {
			IoC.Resolve<IDownloadService>()?.FlushPersistence();
		} catch (Exception ex) {
			AppLog.For<App>().Error(ex, "Failed to flush download persistence");
			Debug.WriteLine(ex);
		}
	}

	protected override void BeforeLoadingModules() {
		base.BeforeLoadingModules();
#if WPF_INSPECTOR
		StartWpfVisualTreeInspector();
#endif
#if DEBUG
		StartWpfBuddyProbe();
#endif

		Resources.MergedDictionaries.RemoveAt(2);
		Resources.MergedDictionaries.RemoveAt(2);
	}

#if WPF_INSPECTOR
	private void StartWpfVisualTreeInspector() {
		try {
			InspectorService.Initialize(Process.GetCurrentProcess().Id);
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to start WPF visual tree inspector");
			Debug.WriteLine(ex);
		}
	}

	private void StopWpfVisualTreeInspector() {
		try {
			InspectorService.Instance?.Dispose();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to stop WPF visual tree inspector");
			Debug.WriteLine(ex);
		}
	}
#endif

#if DEBUG
	private void StartWpfBuddyProbe() {
		try {
			wpfBuddyProbe = ProbeHost.Start();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to start WpfBuddy MCP probe");
			Debug.WriteLine(ex);
		}
	}

	private void StopWpfBuddyProbe() {
		try {
			wpfBuddyProbe?.Dispose();
			wpfBuddyProbe = null;
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to stop WpfBuddy MCP probe");
			Debug.WriteLine(ex);
		}
	}
#endif

	protected override void AfterLoadingModules() {
		base.AfterLoadingModules();

		moduleNavigationActions = new ModuleNavigationActions(ShowE621, ShowE6AI, ShowE926);

		SystemTrayIconService.Initialize();
		if (AppSettingsService.Model.EnableTrayIcon) {
			_ = Dispatcher.BeginInvoke(SystemTrayIconService.Enable, DispatcherPriority.Background);
		}
	}

	protected override void Loaded() {
		base.Loaded();

		RestoreModuleWindows();
		startupStopWatch.Stop();
		((AppManagerEx)AppManager).AppStartupTimeSpan = TimeSpan.FromMilliseconds(startupStopWatch.ElapsedMilliseconds);
		AppLog.For<App>().Info("Startup completed in {ElapsedMs} ms", startupStopWatch.ElapsedMilliseconds);
	}

	//protected override void OnStartup(StartupEventArgs e) {
	//	if (FatalError) {
	//		return;
	//	}
	//	try {
	//		const string APP_NAME = "RainbowWolfer.YiffBrowser";

	//		mutex = new Mutex(true, APP_NAME, out bool createdNew);

	//		if (!createdNew) {
	//			try {
	//				Process currentProcess = Process.GetCurrentProcess();
	//				Process[] possibleProcesses = Process.GetProcessesByName(currentProcess.ProcessName);

	//				//LoggingService.Log($"{currentProcess.Id} ----- {string.Join(", ", possibleProcesses.Select(x => x.Id))}");

	//				foreach (Process process in possibleProcesses) {
	//					if (process.Id != currentProcess.Id) {
	//						IntPtr hWnd = process.MainWindowHandle;
	//						if (WindowExtension.IsIconic(hWnd)) {
	//							WindowExtension.ShowWindow(hWnd, WindowExtension.SW_RESTORE);
	//						}
	//						WindowExtension.SetForegroundWindow(hWnd);
	//						break;
	//					}
	//				}

	//				//app is already running! Exiting the application  
	//				TotalShutdown();
	//				return;

	//			} catch (Exception ex) {
	//				Debug.WriteLine(ex);
	//			}

	//		}

	//		base.OnStartup(e);

	//		AppProfile.Load();

	//		ShowE621();

	//	} catch (Exception ex) {
	//		FatalError = true;
	//		MessageBox.Show(ex.ToString(), "App Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
	//		TotalShutdown();
	//	}
	//}


	protected override void ShowFatalDialog(Exception exception) => MessageBox.Show(exception.ToString(), "Fatal Error");

	private void ShowE621() => EnsureWindow(ModuleType.E621).ActivateWindow();

	private void ShowE6AI() => EnsureWindow(ModuleType.E6AI).ActivateWindow();

	private void ShowE926() => EnsureWindow(ModuleType.E926).ActivateWindow();

	private IEnumerable<E621MainWindow> EnumerateCreatedWindows() {
		if (Window_E621 != null) {
			yield return Window_E621;
		}

		if (Window_E926 != null) {
			yield return Window_E926;
		}

		if (Window_E6AI != null) {
			yield return Window_E6AI;
		}
	}

	private E621MainWindow? GetCreatedWindow(ModuleType type) => type switch {
		ModuleType.E621 => Window_E621,
		ModuleType.E926 => Window_E926,
		ModuleType.E6AI => Window_E6AI,
		_ => null,
	};

	private void SetCreatedWindow(ModuleType type, E621MainWindow window) {
		switch (type) {
			case ModuleType.E621:
				Window_E621 = window;
				break;
			case ModuleType.E926:
				Window_E926 = window;
				break;
			case ModuleType.E6AI:
				Window_E6AI = window;
				break;
		}
	}

	private E621MainWindow EnsureWindow(ModuleType type) {
		E621MainWindow? existing = GetCreatedWindow(type);
		if (existing != null) {
			return existing;
		}

		if (moduleNavigationActions == null) {
			moduleNavigationActions = new ModuleNavigationActions(ShowE621, ShowE6AI, ShowE926);
		}

		E621MainWindow window = new(new ViewParameter {
			ModuleType = type,
			ModuleNavigationActions = moduleNavigationActions,
		});

		SetCreatedWindow(type, window);
		window.Closing += Window_Closing;
		HookWindowStateEvents(window);
		MainWindows = [.. EnumerateCreatedWindows()];
		AppLog.For<App>().Info("Opened {Module} window", type);
		return window;
	}

	private void HookWindowStateEvents(Window window) {
		window.LocationChanged += (_, _) => ScheduleCaptureWindowStates();
		window.SizeChanged += (_, _) => ScheduleCaptureWindowStates();
		window.StateChanged += (_, _) => ScheduleCaptureWindowStates();
		window.IsVisibleChanged += (_, _) => ScheduleCaptureWindowStates();
		window.Activated += Window_Activated;
	}

	private void Window_Activated(object? sender, EventArgs e) {
		if (isRestoringWindows || sender is not E621MainWindow mainWindow) {
			return;
		}

		AppProfileService.Model.LastFocusedModule = mainWindow.ModuleType.ToString();
		ScheduleCaptureWindowStates();
	}

	private void ScheduleCaptureWindowStates() {
		if (isRestoringWindows || AppManager.IsShuttingDown) {
			return;
		}

		CaptureAllWindowStates();
		AppProfileService.ScheduleSave();
	}

	private void CaptureAllWindowStates() {
		Dictionary<string, ModuleWindowState> states = AppProfileService.Model.Windows
			.Where(w => w.Module.IsNotBlank())
			.GroupBy(w => w.Module, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

		foreach (E621MainWindow window in EnumerateCreatedWindows()) {
			states[window.ModuleType.ToString()] = CaptureWindowState(window);
		}

		AppProfileService.Model.Windows = [.. states.Values];
	}

	private static ModuleWindowState CaptureWindowState(E621MainWindow window) {
		Rect restoreBounds = window.RestoreBounds;
		bool useRestore = window.WindowState != WindowState.Normal;
		double left = useRestore ? restoreBounds.Left : window.Left;
		double top = useRestore ? restoreBounds.Top : window.Top;
		double width = useRestore ? restoreBounds.Width : window.Width;
		double height = useRestore ? restoreBounds.Height : window.Height;

		if (width <= 0) {
			width = 1270;
		}

		if (height <= 0) {
			height = 800;
		}

		return new ModuleWindowState {
			Module = window.ModuleType.ToString(),
			IsOpen = window.Visibility == Visibility.Visible,
			Left = left,
			Top = top,
			Width = width,
			Height = height,
			WindowState = window.WindowState.ToString(),
			RestoreLeft = left,
			RestoreTop = top,
			RestoreWidth = width,
			RestoreHeight = height,
		};
	}

	private void RestoreModuleWindows() {
		isRestoringWindows = true;
		try {
			Dictionary<string, ModuleWindowState> savedByModule = AppProfileService.Model.Windows
				.Where(w => w.Module.IsNotBlank())
				.GroupBy(w => w.Module, StringComparer.OrdinalIgnoreCase)
				.ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

			List<E621MainWindow> openWindows = [];
			foreach (ModuleType type in new[] { ModuleType.E621, ModuleType.E926, ModuleType.E6AI }) {
				if (!savedByModule.TryGetValue(type.ToString(), out ModuleWindowState? state) || !state.IsOpen) {
					continue;
				}

				E621MainWindow window = EnsureWindow(type);
				ApplyWindowGeometry(window, state);
				window.Show();
				ApplyWindowState(window, state.WindowState);
				openWindows.Add(window);
			}

			string? lastFocused = AppProfileService.Model.LastFocusedModule;
			E621MainWindow? focusWindow = null;
			if (lastFocused.IsNotBlank()) {
				focusWindow = openWindows.FirstOrDefault(w =>
					string.Equals(w.ModuleType.ToString(), lastFocused, StringComparison.OrdinalIgnoreCase));
			}

			if (focusWindow == null && openWindows.Count > 0) {
				focusWindow = openWindows[0];
			}

			if (focusWindow == null) {
				ModuleType fallbackType = TryParseModule(lastFocused, out ModuleType parsed)
					? parsed
					: ModuleType.E621;
				E621MainWindow fallback = EnsureWindow(fallbackType);
				if (savedByModule.TryGetValue(fallback.ModuleType.ToString(), out ModuleWindowState? state)) {
					ApplyWindowGeometry(fallback, state);
				}

				fallback.ActivateWindow();
				focusWindow = fallback;
			} else {
				focusWindow.Activate();
				focusWindow.Focus();
			}

			AppProfileService.Model.LastFocusedModule = focusWindow.ModuleType.ToString();
		} finally {
			isRestoringWindows = false;
		}
	}

	private static bool TryParseModule(string? moduleName, out ModuleType type) {
		if (Enum.TryParse(moduleName, ignoreCase: true, out type)
			&& type is ModuleType.E621 or ModuleType.E926 or ModuleType.E6AI) {
			return true;
		}

		type = ModuleType.E621;
		return false;
	}

	private static void ApplyWindowGeometry(E621MainWindow window, ModuleWindowState state) {
		window.WindowStartupLocation = WindowStartupLocation.Manual;

		double left = state.RestoreWidth > 0 ? state.RestoreLeft : state.Left;
		double top = state.RestoreHeight > 0 ? state.RestoreTop : state.Top;
		double width = state.RestoreWidth > 0 ? state.RestoreWidth : state.Width;
		double height = state.RestoreHeight > 0 ? state.RestoreHeight : state.Height;

		Rect clamped = WindowBoundsHelper.ClampToVirtualScreen(left, top, width, height);
		window.Left = clamped.Left;
		window.Top = clamped.Top;
		window.Width = clamped.Width;
		window.Height = clamped.Height;
	}

	private static void ApplyWindowState(E621MainWindow window, string? windowStateName) {
		if (!Enum.TryParse(windowStateName, ignoreCase: true, out WindowState windowState)) {
			windowState = WindowState.Normal;
		}

		window.WindowState = windowState;
	}

	private void Window_Closing(object? sender, CancelEventArgs e) {
		if (AppManager.IsShuttingDown) {
			return;
		}

		if (!SystemTrayIconService.IsEnabled) {
			int visibleCount = GetMainWindows().Count(x => x.Visibility == Visibility.Visible && x.IsVisible);
			if (visibleCount <= 1) {
				//when last window calls close. ask for confirm close.
				if (!AskExit()) {
					e.Cancel = true;
				}
				return;
			}
		}

		if (sender is Window window) {
			window.Hide();
			e.Cancel = true;
			ScheduleCaptureWindowStates();
		}

	}

	public IEnumerable<Window> GetMainWindows() => [.. Windows.OfType<IMainWindow>().Cast<Window>()];

	public bool AskExit() {
		if (new MessageBoxServiceEx().ShowOkCancelQuestion("Are you sure to quit Yiff Browser?")) {
			TotalShutdown();
			return true;
		} else {
			return false;
		}
	}

	protected override CultureInfo? GetCultureInfo() => null;

	protected override Window? GetMainWindow() => Window_E621 ?? Window_E926 ?? Window_E6AI;

	protected override AppManager GetAppManager() => new AppManagerEx();

	protected override DllLoader GetDllLoader() => new AppDllLoader();

	protected override IoCInitializer GetIoCInitializer(IApplication application) => new _IoCInitializer(application);

	protected override FolderConfig GetFolderConfig(IAppManager appManager) => new AppFolderConfig(appManager);

	protected override void LogException(Exception exception, string flag) {
		base.LogException(exception, flag);
		AppLog.For<App>().Error(exception, flag);
	}

	private class _IoCInitializer(IApplication application) : IoCInitializer(application) {
		private readonly App application = (App)application;

		protected override void InitializeDependencies() {
			base.InitializeDependencies();

			builder.RegisterInstance(application.AppLog).As<IAppLog>().AsSelf();
			builder.RegisterInstance(application.AppSettingsService).As<IAppSettingsService>();
			builder.RegisterInstance(application.AppProfileService).As<IAppProfileService>();
			builder.RegisterInstance(application.SystemTrayIconService).As<ISystemTrayIconService>();
		}
	}

}
