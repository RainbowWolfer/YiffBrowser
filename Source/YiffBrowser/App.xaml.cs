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
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModelServices;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.FurAffinity.Views;
using YiffBrowser.Services;
using YiffBrowser.Strings;

namespace YiffBrowser;

public partial class App : ApplicationBase, ISiteModuleNavigation {
	public static App Instance { get => field!; private set; }

	private static readonly Stopwatch startupStopWatch = Stopwatch.StartNew();

	private ModuleNavigationActions? moduleNavigationActions;

	static App() {
		DebugConfig.Print = o => Debug.WriteLine(o);
		//DebugConfig.DebuggerBreak = Debugger.Break;

		ControlConfig.DefaultDirectParameter = false;

		ToolTipServiceFix.Apply();
		FileActionHelper.OnException = ex => Debug.WriteLine(ex);
	}

	protected override bool EnablePipeServerStream => false;

	private readonly Dictionary<string, WindowBase> moduleWindows = new(StringComparer.OrdinalIgnoreCase);

	private AppLogService AppLog { get; }
	private AppSettingsService AppSettingsService { get; }
	private AppProfileService AppProfileService { get; }

	private SystemTrayIconService SystemTrayIconService { get; }

	private bool isRestoringWindows;

	public App() {
		Instance = this;

		string appDirectory = AppDomain.CurrentDomain.BaseDirectory;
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

		NetworkTrafficService.Instance.Initialize(folderConfig.TrafficStatsFilePath);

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
#if DEBUG
		StopMcpProbes();
#endif
		AppLog.For<App>().Info("Shutting down");
		FlushSessionState();
		try {
			IoC.Resolve<IThemeManager>()?.Dispose();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to dispose theme manager");
		}
		try {
			IoC.Resolve<IDownloadIndexService>()?.Dispose();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to dispose download index database");
		}
		try {
			IoC.Resolve<IDatabaseService>()?.Dispose();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to dispose app database");
		}
		base.BeforeTotalShutdown();
		SystemTrayIconService.Disable();
		AppLog.Shutdown();

		if (FolderConfig is AppFolderConfig appFolderConfig && appFolderConfig.HasPendingStorageModeSwitch) {
			try {
				appFolderConfig.ExecutePendingSwitchAfterShutdown();
			} catch (Exception ex) {
				Debug.WriteLine(ex);
				MessageBox.Show(
					LocalizationService.Instance.Format(LocKeys.Dialog_StorageSwitchFailed, ex.Message),
					AppConfig.DisplayAppName,
					MessageBoxButton.OK,
					MessageBoxImage.Error);
			}
		}
	}

	private void FlushSessionState() {
		try {
			if (Dispatcher.CheckAccess()) {
				CaptureAllWindowStates();
			}
			SessionFlushRegistry.FlushAll();
			E621SessionFlush.FlushAll();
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

		try {
			NetworkTrafficService.Instance.FlushSave();
		} catch (Exception ex) {
			AppLog.For<App>().Error(ex, "Failed to flush network traffic stats");
			Debug.WriteLine(ex);
		}
	}

	protected override void BeforeLoadingModules() {
		base.BeforeLoadingModules();
#if DEBUG
		StartMcpProbes();
#endif

		// Remove design-time-only HandyControl static dictionaries by URI so runtime ThemeResources governs theming.
		for (int i = Resources.MergedDictionaries.Count - 1; i >= 0; i--) {
			string? src = Resources.MergedDictionaries[i].Source?.OriginalString;
			if (src != null && (
				src.Contains("HandyControl;component/Themes/Theme.xaml", StringComparison.OrdinalIgnoreCase)
				|| src.Contains("HandyControl;component/Themes/Basic/Colors/Dark.xaml", StringComparison.OrdinalIgnoreCase)
			)) {
				Resources.MergedDictionaries.RemoveAt(i);
			}
		}
	}

	protected override void AfterLoadingModules() {
		base.AfterLoadingModules();

		moduleNavigationActions = new ModuleNavigationActions(ShowModule, ShowSiteModule);

		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(args => {
			if (Dispatcher.CheckAccess()) {
				SiteWindowTaskbarCoordinator.ApplyAll(args.Model.SeparateTaskbarIcons);
			} else {
				_ = Dispatcher.BeginInvoke(() => SiteWindowTaskbarCoordinator.ApplyAll(args.Model.SeparateTaskbarIcons));
			}
		});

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

	protected override void ShowFatalDialog(Exception exception) => MessageBox.Show(exception.ToString(), "Fatal Error");

	public void ShowModule(string moduleId) => ShowSiteModule(moduleId);

	private void ShowModule(ModuleType type) => ShowSiteModule(type.ToString());

	private void ShowSiteModule(string moduleId) {
		if (SiteModuleIds.IsRetired(moduleId)) {
			return;
		}

		string normalizedId = SiteModuleIds.Normalize(moduleId);
		bool alreadyCreated = GetCreatedWindow(normalizedId) != null;
		WindowBase window = EnsureWindow(normalizedId);
		if (!alreadyCreated) {
			ModuleWindowState? savedState = FindSavedWindowState(normalizedId);
			if (savedState != null) {
				bool previousRestoring = isRestoringWindows;
				isRestoringWindows = true;
				try {
					ApplyWindowGeometry(window, savedState);
					window.ActivateWindow();
					ApplyWindowState(window, savedState);
				} finally {
					isRestoringWindows = previousRestoring;
				}
				ScheduleCaptureWindowStates();
				return;
			}
		}

		window.ActivateWindow();
	}

	private ModuleWindowState? FindSavedWindowState(string moduleId) =>
		AppProfileService.Model.Windows.LastOrDefault(w =>
			string.Equals(w.Module, moduleId, StringComparison.OrdinalIgnoreCase));

	private IEnumerable<WindowBase> EnumerateCreatedWindows() => moduleWindows.Values;

	private WindowBase? GetCreatedWindow(string moduleId) =>
		moduleWindows.TryGetValue(moduleId, out WindowBase? window) ? window : null;

	private void SetCreatedWindow(string moduleId, WindowBase window) => moduleWindows[moduleId] = window;

	private static string GetWindowModuleId(WindowBase window) =>
		window is IMainModuleWindow moduleWindow ? moduleWindow.ModuleId : SiteModuleIds.E621;

	private WindowBase EnsureWindow(string moduleId) {
		string normalizedId = SiteModuleIds.Normalize(moduleId);
		WindowBase? existing = GetCreatedWindow(normalizedId);
		if (existing != null) {
			return existing;
		}

		moduleNavigationActions ??= new ModuleNavigationActions(ShowModule, ShowSiteModule);

		WindowBase window;
		if (string.Equals(normalizedId, SiteModuleIds.FurAffinity, StringComparison.OrdinalIgnoreCase)) {
			window = new FurAffinityMainWindow(this);
		} else {
			ModuleType e621Type = TryParseModule(normalizedId, out ModuleType parsed) ? parsed : ModuleType.E621;
			window = new E621MainWindow(new ViewParameter {
				ModuleType = e621Type,
				ModuleNavigationActions = moduleNavigationActions,
			});
		}

		SetCreatedWindow(normalizedId, window);
		window.Closing += Window_Closing;
		HookWindowStateEvents(window);
		AppLog.For<App>().Info("Opened {Module} window", normalizedId);
		return window;
	}

	private void HookWindowStateEvents(WindowBase window) {
		window.LocationChanged += (_, _) => ScheduleCaptureWindowStates();
		window.SizeChanged += (_, _) => ScheduleCaptureWindowStates();
		window.StateChanged += (_, _) => ScheduleCaptureWindowStates();
		window.IsVisibleChanged += (_, _) => ScheduleCaptureWindowStates();
		window.FullScreenChanged += (_, _) => ScheduleCaptureWindowStates();
		window.ImmersiveFullScreenChanged += (_, _) => ScheduleCaptureWindowStates();
		window.Activated += Window_Activated;
	}

	private void Window_Activated(object? sender, EventArgs e) {
		if (isRestoringWindows || sender is not WindowBase mainWindow) {
			return;
		}

		AppProfileService.Model.LastFocusedModule = GetWindowModuleId(mainWindow);
		MainWindow = mainWindow;
		ScheduleCaptureWindowStates();
	}

	private void ScheduleCaptureWindowStates() {
		if (isRestoringWindows || AppManager.IsShuttingDown) {
			return;
		}
		if (EnumerateCreatedWindows().Any(w => w.IsTransitioningFullScreen)) {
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

		foreach (WindowBase window in EnumerateCreatedWindows()) {
			string moduleId = GetWindowModuleId(window);
			states[moduleId] = CaptureWindowState(window, moduleId);
		}

		AppProfileService.Model.Windows = [.. states.Values];
	}

	private static ModuleWindowState CaptureWindowState(WindowBase window, string moduleId) {
		Rect normalBounds = window.GetPersistedNormalBounds();
		WindowState persistedState = window.GetPersistedWindowState();
		double left = double.IsFinite(normalBounds.Left) ? normalBounds.Left : 0;
		double top = double.IsFinite(normalBounds.Top) ? normalBounds.Top : 0;
		double width = normalBounds.Width > 0 ? normalBounds.Width : 1270;
		double height = normalBounds.Height > 0 ? normalBounds.Height : 800;

		return new ModuleWindowState {
			Module = moduleId,
			IsOpen = window.Visibility == Visibility.Visible,
			Left = left,
			Top = top,
			Width = width,
			Height = height,
			WindowState = persistedState.ToString(),
			IsFullScreen = window.IsFullScreen,
			IsImmersiveFullScreen = window.IsImmersiveFullScreen,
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

			string? lastFocused = AppProfileService.Model.LastFocusedModule;
			List<string> orderedModules = [.. SiteModuleIds.ActiveModuleIds
				.OrderByDescending(id => lastFocused.IsNotBlank() && string.Equals(id, lastFocused, StringComparison.OrdinalIgnoreCase) ? 1 : 0)];

			List<WindowBase> openWindows = [];
			for (int i = 0; i < orderedModules.Count; i++) {
				string moduleId = orderedModules[i];
				if (!savedByModule.TryGetValue(moduleId, out ModuleWindowState? state) || !state.IsOpen) {
					continue;
				}

				WindowBase window = EnsureWindow(moduleId);
				ApplyWindowGeometry(window, state);
				bool isPrimaryFocusCandidate = openWindows.Count == 0;
				if (!isPrimaryFocusCandidate) {
					window.ShowActivated = false;
				}
				window.Show();
				if (!isPrimaryFocusCandidate) {
					window.ShowActivated = true;
				}
				ApplyWindowState(window, state);
				openWindows.Add(window);
			}

			WindowBase? focusWindow = null;
			if (lastFocused.IsNotBlank()) {
				focusWindow = openWindows.FirstOrDefault(w =>
					string.Equals(GetWindowModuleId(w), lastFocused, StringComparison.OrdinalIgnoreCase));
			}

			if (focusWindow == null && openWindows.Count > 0) {
				focusWindow = openWindows[0];
			}

			if (focusWindow == null) {
				string fallbackId = SiteModuleIds.IsKnownActive(lastFocused)
					? SiteModuleIds.Normalize(lastFocused)
					: SiteModuleIds.E621;
				WindowBase fallback = EnsureWindow(fallbackId);
				ModuleWindowState? fallbackState = null;
				if (savedByModule.TryGetValue(fallbackId, out ModuleWindowState? state)) {
					fallbackState = state;
					ApplyWindowGeometry(fallback, state);
				}

				fallback.ActivateWindow();
				if (fallbackState != null) {
					ApplyWindowState(fallback, fallbackState);
				}
				focusWindow = fallback;
			} else {
				focusWindow.Activate();
				focusWindow.Focus();
				if (focusWindow.IsFullScreen) {
					focusWindow.ReassertFullScreenBounds();
				}
			}

			AppProfileService.Model.LastFocusedModule = GetWindowModuleId(focusWindow);
			MainWindow = focusWindow;
		} finally {
			isRestoringWindows = false;
		}
	}

	private static bool TryParseModule(string? moduleName, out ModuleType type) {
		if (Enum.TryParse(moduleName, ignoreCase: true, out type) && Enum.IsDefined(type) && !type.IsRetired()) {
			return true;
		}

		type = ModuleType.E621;
		return false;
	}

	private static void ApplyWindowGeometry(WindowBase window, ModuleWindowState state) {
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
		window.SeedPersistedGeometry(clamped, ParsePersistedWindowState(state.WindowState));
	}

	private static WindowState ParsePersistedWindowState(string? windowStateName) =>
		Enum.TryParse(windowStateName, ignoreCase: true, out WindowState parsed) && parsed == WindowState.Maximized
			? WindowState.Maximized
			: WindowState.Normal;

	private static void ApplyWindowState(WindowBase window, ModuleWindowState state) {
		window.WindowState = ParsePersistedWindowState(state.WindowState);
		if (state.IsFullScreen || state.IsImmersiveFullScreen) {
			window.SetFullScreenMode(fullScreen: true, immersive: state.IsImmersiveFullScreen);
		}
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
		if (new MessageBoxServiceEx().ShowOkCancelQuestion(LocalizationService.Instance.GetString(LocKeys.Dialog_Exit_Message))) {
			TotalShutdown();
			return true;
		} else {
			return false;
		}
	}

	protected override CultureInfo? GetCultureInfo() => null;

	protected override Window? GetMainWindow() =>
		GetCreatedWindow(SiteModuleIds.E621) ?? moduleWindows.Values.FirstOrDefault();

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
			builder.RegisterInstance(application.AppSettingsService).As<IAppSettingsService>().AsSelf().AsImplementedInterfaces();
			builder.RegisterInstance(application.AppProfileService).As<IAppProfileService>().AsSelf().AsImplementedInterfaces();
			builder.RegisterInstance(application.SystemTrayIconService).As<ISystemTrayIconService>().AsSelf();
		}
	}

}
