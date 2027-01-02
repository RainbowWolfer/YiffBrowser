using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using RW.Base.WPF.Extensions;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Views.Dialogs;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;
using YiffBrowser.FurAffinity.ViewModels;
using YiffBrowser.FurAffinity.Views.Dialogs;
using YiffBrowser.Strings;

namespace YiffBrowser.FurAffinity.Views;

public partial class FurAffinityMainView : UserControl, IDisposable {
	private readonly FurAffinityMainViewModel viewModel;
	private readonly IThemeManager themeManager;
	private readonly Dictionary<string, WebView2> tabWebViews = [];
	private readonly FaWorkerWebViewHost workerHost;
	private double lastQueuePanelWidth = 264;
	private bool isDisposed;

	internal FurAffinityMainViewModel ViewModel => viewModel;

	public FurAffinityMainView(ISiteModuleNavigation? moduleNavigation = null) {
		InitializeComponent();

		IFaSettingsService settingsService = IoC.GetService<IFaSettingsService>();
		IFaProfileService profileService = IoC.GetService<IFaProfileService>();
		IFaDownloadIndexService indexService = IoC.GetService<IFaDownloadIndexService>();
		IFaWebViewEnvironmentService environmentService = IoC.GetService<IFaWebViewEnvironmentService>();
		themeManager = IoC.GetService<IThemeManager>();

		viewModel = new FurAffinityMainViewModel(
			settingsService,
			profileService,
			indexService,
			environmentService,
			themeManager,
			moduleNavigation);
		DataContext = viewModel;

		workerHost = new FaWorkerWebViewHost(WorkerWebView, environmentService, Dispatcher);
		viewModel.QueueService.AttachWorkerHost(workerHost);

		viewModel.PropertyChanged += OnViewModelPropertyChanged;
		viewModel.Tabs.CollectionChanged += OnTabsCollectionChanged;
		viewModel.NavigateActiveRequested += OnNavigateActiveRequested;
		viewModel.ActionRequested += OnActionRequested;
		viewModel.ThemeSyncRequested += OnThemeSyncRequested;
		viewModel.DownloadedBadgesSyncRequested += OnDownloadedBadgesSyncRequested;
		viewModel.LightboxOpenRequested += OnLightboxOpenRequested;
		viewModel.SettingsDialogRequested += OnSettingsDialogRequested;
		viewModel.AppSettingsDialogRequested += OnAppSettingsDialogRequested;
		viewModel.SitePopupCloseRequested += (_, _) => FaSitePopup.Hide();
		viewModel.OptsPopupCloseRequested += (_, _) => FaOptionsPopup.Hide();
		viewModel.ClearBrowserCacheRequested += OnClearBrowserCacheRequested;

		LightboxOverlay.CloseRequested += OnLightboxCloseRequested;
		LightboxOverlay.SaveRequested += OnLightboxSaveRequested;
		LightboxOverlay.OpenPostRequested += OnLightboxOpenPostRequested;

		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
		SizeChanged += (_, e) => UpdateCompactChrome(e.NewSize.Width);

		ApplyQueuePanelVisibility();
		ApplyAirspaceState();
	}

	private void UpdateCompactChrome(double width) {
		if (width <= 0) {
			return;
		}
		bool compact = width < 980;
		LoggedInUserNameText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		_ = Dispatcher.BeginInvoke(async () => {
			await EnsureActiveTabWebViewAsync();
			SyncTabVisibility();
		}, DispatcherPriority.Loaded);
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) {
		// Keep WebView instances alive across window hide/minimize; disposed explicitly on window Closed.
	}

	private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(FurAffinityMainViewModel.ActiveTab)) {
			_ = EnsureActiveTabWebViewAsync();
			SyncTabVisibility();
		} else if (e.PropertyName == nameof(FurAffinityMainViewModel.IsQueuePanelExpanded)) {
			ApplyQueuePanelVisibility();
		} else if (e.PropertyName == nameof(FurAffinityMainViewModel.IsWebViewAirspaceSuspended)) {
			ApplyAirspaceState();
		} else if (e.PropertyName == nameof(FurAffinityMainViewModel.IsWorkerDiagnosticOpen)
			|| e.PropertyName == nameof(FurAffinityMainViewModel.IsWorkerIdle)) {
			ApplyWorkerDiagnosticHost();
		} else if (e.PropertyName == nameof(FurAffinityMainViewModel.IsLightboxOpen)) {
			LightboxOverlay.Visibility = viewModel.IsLightboxOpen ? Visibility.Visible : Visibility.Collapsed;
		}
	}

	private void ApplyQueuePanelVisibility() {
		bool expanded = viewModel.IsQueuePanelExpanded;
		if (!expanded && QueueColumn.ActualWidth >= 220) {
			lastQueuePanelWidth = Math.Clamp(QueueColumn.ActualWidth, 220, 480);
		}
		QueuePanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
		QueueSplitter.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
		QueueColumn.MinWidth = expanded ? 220 : 0;
		QueueColumn.MaxWidth = expanded ? 480 : 0;
		QueueColumn.Width = expanded ? new GridLength(Math.Clamp(lastQueuePanelWidth, 220, 480)) : new GridLength(0);
	}

	private void ApplyAirspaceState() {
		bool suspended = viewModel.IsWebViewAirspaceSuspended;
		TabBrowserHost.Visibility = suspended ? Visibility.Hidden : Visibility.Visible;
	}

	private void ApplyWorkerDiagnosticHost() {
		bool showDiag = viewModel.IsWorkerDiagnosticOpen;
		bool showIdlePlaceholder = showDiag && viewModel.IsWorkerIdle;
		bool showLiveWebView = showDiag && !showIdlePlaceholder;

		WorkerDiagnosticHeader.Visibility = showDiag ? Visibility.Visible : Visibility.Collapsed;
		WorkerDiagnosticEmptyOverlay.Visibility = showIdlePlaceholder ? Visibility.Visible : Visibility.Collapsed;

		if (showLiveWebView) {
			WorkerWebViewContainer.Width = double.NaN;
			WorkerWebViewContainer.Height = double.NaN;
			WorkerWebViewContainer.HorizontalAlignment = HorizontalAlignment.Stretch;
			WorkerWebViewContainer.VerticalAlignment = VerticalAlignment.Stretch;
			WorkerWebViewContainer.Margin = new Thickness(0, 38, 0, 0);
			WorkerWebViewContainer.IsHitTestVisible = true;
			Panel.SetZIndex(WorkerWebViewContainer, 20);
			_ = workerHost.EnsureReadyAsync(CancellationToken.None);
		} else {
			WorkerWebViewContainer.Width = 1;
			WorkerWebViewContainer.Height = 1;
			WorkerWebViewContainer.HorizontalAlignment = HorizontalAlignment.Left;
			WorkerWebViewContainer.VerticalAlignment = VerticalAlignment.Top;
			WorkerWebViewContainer.Margin = new Thickness(0);
			WorkerWebViewContainer.IsHitTestVisible = false;
			Panel.SetZIndex(WorkerWebViewContainer, -1);
		}
	}

	private void OnTabsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		if (e.OldItems != null) {
			foreach (FaTabViewModel removed in e.OldItems.OfType<FaTabViewModel>()) {
				if (tabWebViews.Remove(removed.Id, out WebView2? wv)) {
					TabBrowserHost.Children.Remove(wv);
					try {
						wv.Dispose();
					} catch {
					}
				}
			}
		}
		SyncTabVisibility();
	}

	private async Task EnsureActiveTabWebViewAsync() {
		if (isDisposed || viewModel.ActiveTab == null) {
			return;
		}

		FaTabViewModel tab = viewModel.ActiveTab;
		if (tabWebViews.TryGetValue(tab.Id, out WebView2? existing)) {
			if (existing.CoreWebView2 == null) {
				await InitializeTabCoreAsync(tab, existing);
			}
			return;
		}

		WebView2 webView = new();
		tabWebViews[tab.Id] = webView;
		TabBrowserHost.Children.Add(webView);
		SyncTabVisibility();

		await InitializeTabCoreAsync(tab, webView);
	}

	private async Task InitializeTabCoreAsync(FaTabViewModel tab, WebView2 webView) {
		try {
			CoreWebView2Environment env = await viewModel.EnvironmentService.GetEnvironmentAsync();
			if (isDisposed || !tabWebViews.ContainsKey(tab.Id)) {
				return;
			}

			await webView.EnsureCoreWebView2Async(env);
			CoreWebView2 core = webView.CoreWebView2;
			core.Settings.IsStatusBarEnabled = false;
			core.Settings.AreDefaultContextMenusEnabled = true;

			core.SourceChanged += (_, _) => {
				string url = core.Source ?? string.Empty;
				tab.Url = url;
				tab.CanGoBack = core.CanGoBack;
				tab.CanGoForward = core.CanGoForward;
				if (ReferenceEquals(viewModel.ActiveTab, tab)) {
					viewModel.AddressText = url;
					viewModel.NotifyActiveTabUrlChanged();
				}
				viewModel.SaveSessionDeferred();
			};

			core.DocumentTitleChanged += (_, _) => {
				string title = core.DocumentTitle;
				if (!string.IsNullOrWhiteSpace(title)) {
					tab.Title = title;
					viewModel.SaveSessionDeferred();
				}
			};

			core.NavigationStarting += (_, _) => {
				tab.IsLoading = true;
				viewModel.NotifyTabNavigationStarting(tab);
			};
			core.NavigationCompleted += async (_, args) => {
				tab.IsLoading = false;
				tab.CanGoBack = core.CanGoBack;
				tab.CanGoForward = core.CanGoForward;
				if (args.IsSuccess) {
					await InjectThemeAndEnhancementsAsync(tab, webView);
				}
			};

			core.NewWindowRequested += (_, args) => {
				args.Handled = true;
				if (!string.IsNullOrWhiteSpace(args.Uri)) {
					viewModel.OpenOrSelectTab(args.Uri, "FurAffinity", select: true);
				}
			};

			core.WebMessageReceived += (_, args) => {
				try {
					FaWebMessageDto? msg = JsonConvert.DeserializeObject<FaWebMessageDto>(args.WebMessageAsJson);
					if (msg != null) {
						viewModel.HandleWebMessage(tab, msg);
					}
				} catch {
				}
			};

			core.Navigate(tab.Url);
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FurAffinityMainView)).Error(ex, "Failed to initialize FA tab WebView2");
			viewModel.SetWebViewError(ex.Message);
		}
	}

	private void SyncTabVisibility() {
		string? activeId = viewModel.ActiveTab?.Id;
		foreach ((string tabId, WebView2 wv) in tabWebViews) {
			wv.Visibility = string.Equals(tabId, activeId, StringComparison.Ordinal)
				? Visibility.Visible
				: Visibility.Hidden;
		}
	}

	private async Task InjectThemeAndEnhancementsAsync(FaTabViewModel tab, WebView2 webView) {
		if (webView.CoreWebView2 == null) {
			return;
		}

		try {
			string themeScript = FaThemeCssProvider.BuildInjectionScript(
				viewModel.SettingsService.Model.SyncThemeToWebPage,
				themeManager.IsDarkTheme());
			_ = await webView.CoreWebView2.ExecuteScriptAsync(themeScript);

			string idsJson = JsonConvert.SerializeObject(viewModel.IndexService.GetAllSubmissionIds());
			string enhanceCall = "(function(){\n" +
				FaEnhanceScript.Text +
				"\nybFaSyncDownloadedIds(" + idsJson + ", true);" +
				"\nreturn ybFaParsePage();" +
				"\n})()";

			string raw = await webView.CoreWebView2.ExecuteScriptAsync(enhanceCall);
			if (!string.IsNullOrWhiteSpace(raw) && raw != "null") {
				FaPageParseResult? parsed = JsonConvert.DeserializeObject<FaPageParseResult>(raw);
				viewModel.ApplyPageParseResult(tab, parsed);
			}
		} catch {
		}
	}

	private void OnNavigateActiveRequested(object? sender, FaTabViewModel tab) {
		if (tabWebViews.TryGetValue(tab.Id, out WebView2? wv) && wv.CoreWebView2 != null) {
			wv.CoreWebView2.Navigate(tab.Url);
		} else {
			_ = EnsureActiveTabWebViewAsync();
		}
	}

	private void OnActionRequested(object? sender, string action) {
		if (viewModel.ActiveTab == null || !tabWebViews.TryGetValue(viewModel.ActiveTab.Id, out WebView2? wv) || wv.CoreWebView2 == null) {
			return;
		}
		if (action == "Back" && wv.CoreWebView2.CanGoBack) {
			wv.CoreWebView2.GoBack();
		} else if (action == "Forward" && wv.CoreWebView2.CanGoForward) {
			wv.CoreWebView2.GoForward();
		} else if (action == "Reload") {
			wv.CoreWebView2.Reload();
		}
	}

	private void OnThemeSyncRequested(object? sender, EventArgs e) {
		bool enabled = viewModel.SettingsService.Model.SyncThemeToWebPage;
		bool isDark = themeManager.IsDarkTheme();
		string script = FaThemeCssProvider.BuildInjectionScript(enabled, isDark);

		foreach (WebView2 wv in tabWebViews.Values) {
			if (wv.CoreWebView2 != null) {
				_ = wv.CoreWebView2.ExecuteScriptAsync(script);
			}
		}
	}

	private void OnDownloadedBadgesSyncRequested(object? sender, EventArgs e) {
		string idsJson = JsonConvert.SerializeObject(viewModel.IndexService.GetAllSubmissionIds());
		string script = "(function(){\n" + FaEnhanceScript.Text + "\nreturn ybFaSyncDownloadedIds(" + idsJson + ", true);\n})()";

		foreach (WebView2 wv in tabWebViews.Values) {
			if (wv.CoreWebView2 != null) {
				_ = wv.CoreWebView2.ExecuteScriptAsync(script);
			}
		}
	}

	private async void OnLightboxOpenRequested(object? sender, FaLightboxRequest request) {
		viewModel.SetLightboxOpen(true);
		await LightboxOverlay.OpenAsync(
			request,
			viewModel.IndexService,
			workerHost);
	}

	private void OnLightboxCloseRequested(object? sender, EventArgs e) {
		LightboxOverlay.Reset();
		viewModel.SetLightboxOpen(false);
	}

	private void OnLightboxSaveRequested(object? sender, FaLightboxRequest request) {
		FaPageLinkDto link = new() {
			SubmissionId = request.SubmissionId,
			Url = request.PageUrl,
			Title = request.Title,
			ThumbUrl = request.PreviewUrl ?? string.Empty,
		};
		viewModel.QueueService.EnqueueItems(
			[link],
			new FaParsedSectionInfo(FaSectionKind.Gallery, request.Artist, request.SectionFolderName, null, 1));
	}

	private void OnLightboxOpenPostRequested(object? sender, FaLightboxRequest request) {
		if (!string.IsNullOrWhiteSpace(request.PageUrl)) {
			viewModel.OpenOrSelectTab(request.PageUrl, string.IsNullOrWhiteSpace(request.Title) ? request.SubmissionId : request.Title);
		}
	}

	private void OnSettingsDialogRequested(object? sender, EventArgs e) {
		FaSettingsDialogViewModel dialogVm = new(
			viewModel.SettingsService,
			viewModel.IndexService,
			ClearBrowserCacheAsync);
		FaSettingsDialog content = new() { DataContext = dialogVm };

		if (ShowModalDialog(content, dialogVm, LocalizationService.Instance.GetString(LocKeys.FurAffinity_Settings_Title), ResizeMode.NoResize) && dialogVm.Result != null) {
			FaSettingsModel updated = dialogVm.Result;
			viewModel.SettingsService.Model.DownloadFolder = updated.DownloadFolder;
			viewModel.SettingsService.Model.ArchiveLayout = updated.ArchiveLayout;
			viewModel.SettingsService.Model.FileNameFormat = updated.FileNameFormat;
			viewModel.SettingsService.Model.ItemDelayMs = updated.ItemDelayMs;
			viewModel.SettingsService.Model.MaxPagesPerJob = updated.MaxPagesPerJob;
			viewModel.SettingsService.Model.OverwriteExisting = updated.OverwriteExisting;
			viewModel.SettingsService.Model.SkipIndexedSubmissions = updated.SkipIndexedSubmissions;
			viewModel.SettingsService.Model.SyncThemeToWebPage = updated.SyncThemeToWebPage;
			viewModel.SettingsService.SaveSettings();
		} else {
			viewModel.IndexService.EnsureRoot(viewModel.SettingsService.GetEffectiveDownloadFolder());
		}
	}

	private void OnAppSettingsDialogRequested(object? sender, EventArgs e) {
		AppSettingsDialog content = new();
		AppSettingsDialogViewModel dialogVm = content.DataContext as AppSettingsDialogViewModel
			?? IoC.Resolve<AppSettingsDialogViewModel>()
			?? throw new InvalidOperationException("Could not resolve AppSettingsDialogViewModel.");
		((DevExpress.Mvvm.ISupportParentViewModel)dialogVm).ParentViewModel = viewModel;
		((DevExpress.Mvvm.ISupportParameter)dialogVm).Parameter = new object();
		content.DataContext = dialogVm;
		_ = ShowModalDialog(content, dialogVm, LocalizationService.Instance.GetString(LocKeys.E621_Rail_Settings), ResizeMode.CanResizeWithGrip);
	}

	private bool ShowModalDialog(
		FrameworkElement content,
		YiffBrowser.BaseFramework.ViewModels.IDialogViewModel dialogVm,
		string title,
		ResizeMode resizeMode = ResizeMode.CanResizeWithGrip) {
		WindowBase window = new() {
			Title = title,
			Owner = Window.GetWindow(this),
			ResizeMode = resizeMode,
			SizeToContent = SizeToContent.WidthAndHeight,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false,
		};
		dialogVm.InitializeDialogCommands();
		DialogWindowWrapper wrapper = new() {
			Window = window,
			Content = content,
			DialogViewModel = dialogVm,
			ShowDialogWindow = true,
		};
		window.Content = wrapper;
		window.KeyDown += (_, e) => {
			if (e.Key == Key.Escape && !e.Handled) {
				window.DialogResult = false;
				e.Handled = true;
			}
		};
		dialogVm.OnWindowInitialized(window);
		return window.ShowDialog() == true;
	}

	private void OnClearBrowserCacheRequested(object? sender, EventArgs e) => _ = ClearBrowserCacheAsync();

	private async Task ClearBrowserCacheAsync() {
		foreach (WebView2 wv in tabWebViews.Values) {
			if (wv.CoreWebView2?.Profile != null) {
				await wv.CoreWebView2.Profile.ClearBrowsingDataAsync(
					CoreWebView2BrowsingDataKinds.CacheStorage
					| CoreWebView2BrowsingDataKinds.DiskCache);
			}
		}
	}

	private void TabItem_MouseDown(object sender, MouseButtonEventArgs e) {
		if (sender is not FrameworkElement { DataContext: FaTabViewModel tab }) {
			return;
		}
		if (e.ChangedButton == MouseButton.Middle) {
			viewModel.CloseTab(tab);
			e.Handled = true;
		} else if (e.ChangedButton == MouseButton.Left) {
			viewModel.ActiveTab = tab;
			e.Handled = true;
		}
	}

	private void CloseTabButton_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { Tag: FaTabViewModel tab }) {
			viewModel.CloseTab(tab);
		}
		e.Handled = true;
	}

	private void Root_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (Keyboard.Modifiers == ModifierKeys.Control) {
			if (e.Key == Key.T) {
				viewModel.OpenOrSelectTab(FaTabViewModel.DefaultHomeUrl, "FurAffinity");
				e.Handled = true;
			} else if (e.Key == Key.W) {
				viewModel.CloseTab(viewModel.ActiveTab);
				e.Handled = true;
			} else if (e.Key == Key.L) {
				AddressTextBox.Focus();
				AddressTextBox.SelectAll();
				e.Handled = true;
			}
		} else if (e.Key == Key.F5) {
			viewModel.ReloadCommand.Execute(null);
			e.Handled = true;
		}
	}

	public void Dispose() {
		if (isDisposed) {
			return;
		}
		isDisposed = true;
		viewModel.FlushSessionSnapshot();
		viewModel.Dispose();

		foreach (WebView2 wv in tabWebViews.Values) {
			try {
				wv.Dispose();
			} catch {
			}
		}
		tabWebViews.Clear();

		try {
			WorkerWebView.Dispose();
		} catch {
		}
	}
}
