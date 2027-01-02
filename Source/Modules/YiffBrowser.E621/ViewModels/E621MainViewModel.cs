using DevExpress.Mvvm;
using GongSolutions.Wpf.DragDrop;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.Interfaces;
using RW.Base.WPF.ViewModelServices;
using RW.Common.Helpers;
using RW.Common.WPF.Controls;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModelServices;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.Database;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal partial class E621MainViewModel(
	IApplication application,
	IAppManager appManager,
	IThemeManager themeManager,
	ISearchRecordHistoryService searchRecordHistoryService,
	IViewConfigService viewConfigService,
	IDownloadService downloadService,
	IAppProfileService appProfileService,
	IAppLog appLog
) : ViewModelBase, IDisposable {
	public IDownloadService DownloadService { get; } = downloadService;
	public SessionStatsService SessionStats => SessionStatsService.Instance;
	public NetworkTrafficService NetworkTraffic => NetworkTrafficService.Instance;

	public string ConfettiToken { get; } = $"E621Main_{Guid.NewGuid():N}";

	private bool hasAutoFiredHolidayConfetti;

	public WelcomeGreeting? ActiveHolidayGreeting {
		get => GetProperty(() => ActiveHolidayGreeting);
		private set {
			SetProperty(() => ActiveHolidayGreeting, value);
			RaisePropertyChanged(() => ActiveHoliday);
			RaisePropertyChanged(() => ActiveHolidayTheme);
			RaisePropertyChanged(() => ActiveHolidayBadgeLabel);
			RaisePropertyChanged(() => HasActiveHoliday);
			RaisePropertyChanged(() => ActiveHolidayToolTip);
		}
	}

	public HolidayKind ActiveHoliday => ActiveHolidayGreeting?.Holiday ?? HolidayKind.None;
	public HolidayTheme? ActiveHolidayTheme => HolidayTheme.ForKind(ActiveHoliday);
	public string ActiveHolidayBadgeLabel => ActiveHoliday == HolidayKind.None
		? string.Empty
		: LocalizationService.Instance.GetEnumDisplay(ActiveHoliday);
	public bool HasActiveHoliday => ActiveHoliday != HolidayKind.None;
	public string? ActiveHolidayToolTip => ActiveHolidayGreeting is WelcomeGreeting g
		? $"{g.Text}\n{g.Subtitle ?? g.Language}\n{LocalizationService.Instance.GetString(LocKeys.E621_StatusBar_HolidayClickHint)}"
		: null;

	private DelegateCommand? fireHolidayConfettiCommand;
	public ICommand FireHolidayConfettiCommand => fireHolidayConfettiCommand ??= new DelegateCommand(() => FireHolidayConfetti());

	public void FireHolidayConfetti(HolidayKind? overrideKind = null, bool allowDefaultWhenNone = false) {
		HolidayKind kind = overrideKind ?? ActiveHoliday;
		if (kind == HolidayKind.None && !allowDefaultWhenNone) {
			return;
		}

		try {
			HolidayTheme.FireCelebration(kind, ConfettiToken);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private bool holidayEventsSubscribed;

	private void OnAppConfigHolidayOverrideChanged() {
		Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		if (dispatcher.CheckAccess()) {
			RefreshActiveHoliday(autoCelebrateIfNew: false);
		} else {
			dispatcher.BeginInvoke(() => RefreshActiveHoliday(autoCelebrateIfNew: false));
		}
	}

	private void OnAppConfigConfettiRequested() {
		Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		void Fire() => FireHolidayConfetti(allowDefaultWhenNone: true);
		if (dispatcher.CheckAccess()) {
			Fire();
		} else {
			dispatcher.BeginInvoke(Fire);
		}
	}

	private void RefreshActiveHoliday(bool autoCelebrateIfNew = false) {
		ActiveHolidayGreeting = WelcomeInLanguages.GetSpecialGreeting(DateTime.Now, UserService?.LoggedInUser?.CreatedAt);
		if (autoCelebrateIfNew && HasActiveHoliday && !hasAutoFiredHolidayConfetti) {
			hasAutoFiredHolidayConfetti = true;
			ScheduleAutoHolidayConfetti();
		}
	}

	private async void ScheduleAutoHolidayConfetti() {
		try {
			await Task.Delay(650);
			if (!HasActiveHoliday) {
				return;
			}
			DispatcherService?.Dispatcher.BeginInvoke(() => FireHolidayConfetti(), DispatcherPriority.Loaded);
		} catch {
		}
	}

	public string CurrentSiteDisplayName => ViewParameter?.ModuleType.GetDisplayName() ?? string.Empty;

	private bool siteStatusSubscribed;
	private string cachedSiteApiHost = string.Empty;
	private SiteHealthState lastObservedSiteState = SiteHealthState.Healthy;

	public SiteHealthSnapshot CurrentSiteHealth =>
		ViewParameter != null
			? SiteStatusService.Instance.GetStatus(E621API.GetApiHost(ViewParameter.ModuleType))
			: SiteHealthSnapshot.CreateHealthy(string.Empty);

	public bool HasSiteStatusIssue => CurrentSiteHealth.HasIssue;

	public bool IsSiteUnderMaintenance => CurrentSiteHealth.IsMaintenance;

	public string SiteStatusPillLabel => CurrentSiteHealth.State switch {
		SiteHealthState.Maintenance => LocalizationService.Instance.GetString(LocKeys.E621_StatusBar_SitePillMaintenance),
		SiteHealthState.ServerOutage => LocalizationService.Instance.GetString(LocKeys.E621_StatusBar_SitePillOutage),
		SiteHealthState.CloudflareChallenge => LocalizationService.Instance.GetString(LocKeys.E621_StatusBar_SitePillCloudflare),
		_ => string.Empty,
	};

	public IconNameEnum SiteStatusPillIcon => CurrentSiteHealth.State switch {
		SiteHealthState.Maintenance => IconNameEnum.Manage,
		_ => IconNameEnum.Warning_Regular,
	};

	public string SiteStatusToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			SiteHealthSnapshot health = CurrentSiteHealth;
			if (!health.HasIssue) {
				return loc.Format(LocKeys.E621_StatusBar_SiteHealthyToolTip, CurrentSiteDisplayName);
			}

			string headline = health.State switch {
				SiteHealthState.Maintenance => loc.Format(LocKeys.E621_StatusBar_SiteHeadlineMaintenance, health.Host),
				SiteHealthState.ServerOutage => loc.Format(LocKeys.E621_StatusBar_SiteHeadlineOutage, health.Host),
				SiteHealthState.CloudflareChallenge => loc.Format(LocKeys.E621_StatusBar_SiteHeadlineCloudflare, health.Host),
				_ => loc.Format(LocKeys.E621_StatusBar_SiteHeadlineIssue, health.Host),
			};

			string detail = !string.IsNullOrWhiteSpace(health.Message)
				? $"\n{health.Message}"
				: string.Empty;

			string reassurance = health.State is SiteHealthState.Maintenance or SiteHealthState.ServerOutage
				? $"\n{loc.GetString(LocKeys.E621_StatusBar_SiteReassurance)}"
				: string.Empty;

			string footer = loc.Format(LocKeys.E621_StatusBar_SiteFooter, health.UpdatedAt.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
			return $"{headline}{detail}{reassurance}\n{footer}";
		}
	}

	private bool isProbingSiteStatus;
	private DelegateCommand? checkSiteStatusCommand;
	public ICommand CheckSiteStatusCommand => checkSiteStatusCommand ??= new DelegateCommand(CheckSiteStatus);

	private async void CheckSiteStatus() {
		if (ViewParameter == null || isProbingSiteStatus) {
			return;
		}

		if (ActiveTab != null && !IsTabOverviewVisible) {
			ActiveTab.Refresh();
			return;
		}

		isProbingSiteStatus = true;
		try {
			E621API api = E621API.GetAPI(ViewParameter.ModuleType);
			string url = $"https://{api.GetApiHost()}/posts.json?limit=1";
			HttpResult<string> result = await api.ReadURLAsync(url);
			if (result.IsSuccess) {
				ShowToast(LocalizationService.Instance.Format(LocKeys.E621_StatusBar_SiteBackOnlineToast, api.GetApiHost()));
			} else if (result.IsMaintenance) {
				ShowToast(LocalizationService.Instance.Format(LocKeys.E621_StatusBar_SiteStillMaintenanceToast, api.GetApiHost()));
			} else {
				ShowToast($"{api.GetApiHost()}: {result.DescribeFailure()}");
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		} finally {
			isProbingSiteStatus = false;
		}
	}

	private void OnSiteStatusServiceChanged(object? sender, SiteHealthSnapshot snapshot) {
		string targetHost = Volatile.Read(ref cachedSiteApiHost);
		if (targetHost.Length == 0 || !string.Equals(snapshot.Host, targetHost, StringComparison.OrdinalIgnoreCase)) {
			return;
		}

		void Apply() {
			if (ViewParameter == null) {
				return;
			}

			string myApiHost = E621API.GetApiHost(ViewParameter.ModuleType);
			if (!string.Equals(snapshot.Host, myApiHost, StringComparison.OrdinalIgnoreCase)) {
				return;
			}

			SiteHealthState previous = lastObservedSiteState;
			lastObservedSiteState = snapshot.State;
			RaiseSiteHealthProperties();

			if (previous is SiteHealthState.Maintenance or SiteHealthState.ServerOutage
				&& snapshot.State == SiteHealthState.Healthy) {
				ShowToast(LocalizationService.Instance.Format(LocKeys.E621_StatusBar_SiteBackOnlineToast, snapshot.Host));
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void RaiseSiteHealthProperties() {
		RaisePropertyChanged(() => CurrentSiteHealth);
		RaisePropertyChanged(() => HasSiteStatusIssue);
		RaisePropertyChanged(() => IsSiteUnderMaintenance);
		RaisePropertyChanged(() => SiteStatusPillLabel);
		RaisePropertyChanged(() => SiteStatusPillIcon);
		RaisePropertyChanged(() => SiteStatusToolTip);
	}

	public bool HasWindowModalOverlay => IsTabSwitcherVisible || IsShortcutCheatSheetVisible || IsPanicBlurActive;

	public bool IsPanicBlurActive {
		get => GetProperty(() => IsPanicBlurActive);
		set {
			if (SetProperty(() => IsPanicBlurActive, value)) {
				RaisePropertyChanged(() => HasWindowModalOverlay);
			}
		}
	}

	public bool IsShortcutCheatSheetVisible {
		get => GetProperty(() => IsShortcutCheatSheetVisible);
		set {
			if (SetProperty(() => IsShortcutCheatSheetVisible, value)) {
				RaisePropertyChanged(() => HasWindowModalOverlay);
			}
		}
	}

	public string PanicBlurResumeHint {
		get {
			string key = ShortcutUI.FormatCombined(ShortcutActions.GlobalBossKey);
			return string.IsNullOrEmpty(key)
				? LocalizationService.Instance.GetString(LocKeys.E621_Main_BossKeyResumeNoKey)
				: LocalizationService.Instance.Format(LocKeys.E621_Main_BossKeyResumeWithKey, key);
		}
	}

	private DelegateCommand? toggleShortcutCheatSheetCommand;
	public ICommand ToggleShortcutCheatSheetCommand => toggleShortcutCheatSheetCommand ??= new DelegateCommand(() => IsShortcutCheatSheetVisible = !IsShortcutCheatSheetVisible);

	internal PostTabItem? ActiveTab => TabSelectedIndex >= 0 && TabSelectedIndex < Tabs.Count ? Tabs[TabSelectedIndex] : null;
	public PostTabItem? SelectedTab => ActiveTab;
	public string ImmersiveWindowTitleText => $"{AppConfig.DisplayAppName} - {CurrentSiteDisplayName}";

	public bool IsImmersiveTitleBarOpen {
		get => GetProperty(() => IsImmersiveTitleBarOpen);
		internal set => SetProperty(() => IsImmersiveTitleBarOpen, value);
	}

	internal void SelectNextTab() {
		if (Tabs.Count <= 1) {
			return;
		}
		if (IsTabOverviewVisible) {
			ShowTabsManage = false;
		}
		TabSelectedIndex = (TabSelectedIndex + 1 + Tabs.Count) % Tabs.Count;
	}

	internal void SelectPreviousTab() {
		if (Tabs.Count <= 1) {
			return;
		}
		if (IsTabOverviewVisible) {
			ShowTabsManage = false;
		}
		TabSelectedIndex = (TabSelectedIndex - 1 + Tabs.Count) % Tabs.Count;
	}

	internal void SelectTabByNumber(int oneBasedNumber) {
		if (oneBasedNumber < 1 || Tabs.Count == 0) {
			return;
		}

		int index = oneBasedNumber - 1;
		if (index >= Tabs.Count) {
			return;
		}

		CancelTabSwitcher();
		CloseEditTabTagsPopup();
		SearchPopupService.Object?.Hide();
		if (IsTabOverviewVisible) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}

		TabSelectedIndex = index;
	}

	internal void SelectLastTab() {
		if (Tabs.Count == 0) {
			return;
		}

		SelectTabByNumber(Tabs.Count);
	}

	public ObservableCollection<TabSwitcherEntry> TabSwitcherItems { get; } = [];

	public TabSwitcherEntry? SelectedTabSwitcherItem {
		get => GetProperty(() => SelectedTabSwitcherItem);
		set {
			TabSwitcherEntry? previous = GetProperty(() => SelectedTabSwitcherItem);
			if (ReferenceEquals(previous, value)) {
				return;
			}
			previous?.DeactivatePreview();
			if (SetProperty(() => SelectedTabSwitcherItem, value) && IsTabSwitcherVisible) {
				value?.ActivatePreview();
			}
		}
	}

	public bool IsTabSwitcherVisible {
		get => GetProperty(() => IsTabSwitcherVisible);
		private set {
			if (SetProperty(() => IsTabSwitcherVisible, value)) {
				RaisePropertyChanged(() => HasWindowModalOverlay);
				if (value) {
					SelectedTabSwitcherItem?.ActivatePreview();
				} else {
					foreach (TabSwitcherEntry entry in TabSwitcherItems) {
						entry.DeactivatePreview();
					}
				}
			}
		}
	}

	private DelegateCommand? stepTabSwitcherCommand;
	public ICommand StepTabSwitcherCommand => stepTabSwitcherCommand ??= new DelegateCommand(() => StepTabSwitcher(+1), () => Tabs.Count > 1);

	internal bool StepTabSwitcher(int delta) {
		if (Tabs.Count <= 1) {
			return false;
		}

		CloseEditTabTagsPopup();
		SearchPopupService.Object?.Hide();

		if (!IsTabSwitcherVisible) {
			RebuildTabSwitcherItems();
			if (TabSwitcherItems.Count <= 1) {
				return false;
			}

			int initialIndex = delta >= 0 ? 1 : TabSwitcherItems.Count - 1;
			SelectedTabSwitcherItem = TabSwitcherItems[initialIndex];
			IsTabSwitcherVisible = true;
			return true;
		}

		if (TabSwitcherItems.Count == 0) {
			IsTabSwitcherVisible = false;
			return false;
		}

		int currentIndex = SelectedTabSwitcherItem != null ? TabSwitcherItems.IndexOf(SelectedTabSwitcherItem) : 0;
		if (currentIndex < 0) {
			currentIndex = 0;
		}

		int nextIndex = (currentIndex + delta + TabSwitcherItems.Count) % TabSwitcherItems.Count;
		SelectedTabSwitcherItem = TabSwitcherItems[nextIndex];
		return true;
	}

	internal void CommitTabSwitcher(TabSwitcherEntry? entry = null) {
		if (!IsTabSwitcherVisible && entry == null) {
			return;
		}

		TabSwitcherEntry? chosen = entry ?? SelectedTabSwitcherItem;
		if (chosen != null) {
			int targetIndex = Tabs.IndexOf(chosen.Tab);
			if (targetIndex >= 0) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}

				TabSelectedIndex = targetIndex;
			}
		}

		IsTabSwitcherVisible = false;
	}

	internal void CancelTabSwitcher() {
		if (IsTabSwitcherVisible) {
			IsTabSwitcherVisible = false;
		}
	}

	internal bool CloseTabSwitcherEntry(TabSwitcherEntry? targetEntry = null) {
		if (!IsTabSwitcherVisible) {
			return false;
		}

		TabSwitcherEntry? entry = targetEntry ?? SelectedTabSwitcherItem;
		if (entry == null || !Tabs.Contains(entry.Tab)) {
			return false;
		}

		int removedSwitcherIndex = TabSwitcherItems.IndexOf(entry);
		PostTabItem? previousSelectedTab = SelectedTabSwitcherItem?.Tab;
		bool closedWasSelected = ReferenceEquals(previousSelectedTab, entry.Tab);

		entry.DeactivatePreview();
		if (entry.Tab.ParentViewModel != null) {
			CloseTabCommand.Execute(entry.Tab);
		} else {
			Tabs.Remove(entry.Tab);
			tabActivationHistory.Forget([entry.Tab]);
			if (TabSelectedIndex >= Tabs.Count) {
				TabSelectedIndex = Tabs.Count - 1;
			}
		}

		if (Tabs.Count <= 1) {
			IsTabSwitcherVisible = false;
			return true;
		}

		RebuildTabSwitcherItems();
		if (TabSwitcherItems.Count == 0) {
			IsTabSwitcherVisible = false;
			return true;
		}

		if (!closedWasSelected && previousSelectedTab != null
			&& TabSwitcherItems.FirstOrDefault(x => ReferenceEquals(x.Tab, previousSelectedTab)) is { } preserved) {
			SelectedTabSwitcherItem = preserved;
		} else {
			int nextIndex = Math.Clamp(removedSwitcherIndex, 0, TabSwitcherItems.Count - 1);
			SelectedTabSwitcherItem = TabSwitcherItems[nextIndex];
		}

		return true;
	}

	private void RebuildTabSwitcherItems() {
		foreach (TabSwitcherEntry existing in TabSwitcherItems) {
			existing.DeactivatePreview();
		}
		TabSwitcherItems.Clear();
		PostTabItem? active = ActiveTab;
		List<PostTabItem> ordered = tabActivationHistory.OrderByMostRecent(Tabs, active);
		int totalTabs = Tabs.Count;
		for (int i = 0; i < ordered.Count; i++) {
			PostTabItem tab = ordered[i];
			int stripNumber = Tabs.IndexOf(tab) + 1;
			bool isLastTab = totalTabs >= 9 && stripNumber == totalTabs;
			TabSwitcherItems.Add(new TabSwitcherEntry(tab, stripNumber, isCurrent: ReferenceEquals(tab, active), isLastTab: isLastTab));
		}
	}

	internal void CloseActiveTab() {
		if (ActiveTab is { } tab && CloseTabCommand.CanExecute(tab)) {
			CloseTabCommand.Execute(tab);
		}
	}

	internal void RestoreLatestClosedTab() {
		if (recentClosedBatches.Count > 0 && RestoreClosedBatchCommand.CanExecute(recentClosedBatches[0])) {
			RestoreClosedBatchCommand.Execute(recentClosedBatches[0]);
		}
	}

	internal void ToggleTabOverview() {
		if (IsTabOverviewVisible) {
			if (BackToTabsCommand.CanExecute(null)) {
				BackToTabsCommand.Execute(null);
			}
		} else {
			TabsManageCommand.Execute(null);
		}
	}

	internal void ToggleDockCollapse() {
		if (!DockPanelManager.HasDockPanels) {
			return;
		}
		if (IsImmersiveFullScreen) {
			ImmersiveShowBottomDock = !ImmersiveShowBottomDock;
			return;
		}
		IsDockPanelCollapsed = !IsDockPanelCollapsed;
	}

	private DelegateCommand? togglePanicBlurCommand;
	public ICommand TogglePanicBlurCommand => togglePanicBlurCommand ??= new DelegateCommand(() => IsPanicBlurActive = !IsPanicBlurActive);

	private DelegateCommand? dismissPanicBlurCommand;
	public ICommand DismissPanicBlurCommand => dismissPanicBlurCommand ??= new DelegateCommand(() => IsPanicBlurActive = false);

	public bool IsFullScreen {
		get => GetProperty(() => IsFullScreen);
		internal set {
			if (SetProperty(() => IsFullScreen, value)) {
				RaisePropertyChanged(() => FullscreenButtonIcon);
				RaisePropertyChanged(() => IsStandardFullScreen);
			}
		}
	}

	public bool IsImmersiveFullScreen {
		get => GetProperty(() => IsImmersiveFullScreen);
		internal set {
			if (SetProperty(() => IsImmersiveFullScreen, value)) {
				ResetImmersivePanelReveals();
				if (value && IsTabOverviewVisible && Tabs.Count > 0 && BackToTabsCommand.CanExecute(null)) {
					BackToTabsCommand.Execute(null);
				}
				RaisePropertyChanged(() => FullscreenButtonIcon);
				RaisePropertyChanged(() => IsStandardFullScreen);
				RaiseDockEffectiveProperties();
			}
		}
	}

	public bool IsStandardFullScreen => IsFullScreen && !IsImmersiveFullScreen;

	public bool ImmersiveShowLeftPanel {
		get => GetProperty(() => ImmersiveShowLeftPanel);
		internal set => SetProperty(() => ImmersiveShowLeftPanel, value);
	}

	public bool ImmersiveShowRightPanel {
		get => GetProperty(() => ImmersiveShowRightPanel);
		internal set => SetProperty(() => ImmersiveShowRightPanel, value);
	}

	public bool ImmersiveShowSlidePanel {
		get => GetProperty(() => ImmersiveShowSlidePanel);
		internal set => SetProperty(() => ImmersiveShowSlidePanel, value);
	}

	public bool ImmersiveShowBottomDock {
		get => GetProperty(() => ImmersiveShowBottomDock);
		internal set {
			if (SetProperty(() => ImmersiveShowBottomDock, value)) {
				RaiseDockEffectiveProperties();
			}
		}
	}

	public bool EffectiveDockPanelShow =>
		DockPanelManager.HasDockPanels && (!IsImmersiveFullScreen || ImmersiveShowBottomDock);

	public bool EffectiveIsDockPanelCollapsed =>
		IsImmersiveFullScreen ? !ImmersiveShowBottomDock : IsDockPanelCollapsed;

	private void ResetImmersivePanelReveals() {
		ImmersiveShowLeftPanel = false;
		ImmersiveShowRightPanel = false;
		ImmersiveShowSlidePanel = false;
		ImmersiveShowBottomDock = false;
	}

	private void RaiseDockEffectiveProperties() {
		RaisePropertyChanged(() => EffectiveDockPanelShow);
		RaisePropertyChanged(() => EffectiveIsDockPanelCollapsed);
		expandDockPanelCommand?.RaiseCanExecuteChanged();
	}

	internal void SyncFullScreenState(WindowBase window) {
		IsFullScreen = window.IsFullScreen;
		IsImmersiveFullScreen = window.IsImmersiveFullScreen;
	}

	public IconNameEnum FullscreenButtonIcon => IsFullScreen ? IconNameEnum.FullScreenMinimize_Regular : IconNameEnum.FullScreenMaximize_Regular;

	private DelegateCommand? toggleFullscreenCommand;
	public ICommand ToggleFullscreenCommand => toggleFullscreenCommand ??= new DelegateCommand(ToggleFullscreen);
	private string? lastFullscreenHintToastText;

	private void ToggleFullscreen() {
		if (UserControl?.Object is not { } uc || Window.GetWindow(uc) is not WindowBase window) {
			return;
		}

		bool enteringFromWindowed = !window.IsFullScreen;
		window.ToggleFullScreen();
		SyncFullScreenState(window);
		if (enteringFromWindowed && window.IsFullScreen && !window.IsImmersiveFullScreen) {
			string key = ShortcutService.Instance?.GetDisplayText(ShortcutActions.GlobalToggleFullscreen) ?? "F11";
			string message = string.IsNullOrWhiteSpace(key)
				? LocalizationService.Instance.GetString(LocKeys.E621_Main_EnteredFullscreenToast)
				: LocalizationService.Instance.Format(LocKeys.E621_Main_ExitFullscreenHintToast, key);
			lastFullscreenHintToastText = message;
			ShowToast(message);
		} else if (!window.IsFullScreen) {
			DismissFullscreenHintToast();
		}
	}

	private void DismissFullscreenHintToast() {
		if (lastFullscreenHintToastText != null
			&& ShowDownloadAddedToast
			&& string.Equals(DownloadAddedToastText, lastFullscreenHintToastText, StringComparison.Ordinal)) {
			downloadToastTimer?.Stop();
			ShowDownloadAddedToast = false;
			lastFullscreenHintToastText = null;
		}
	}

	private DelegateCommand? toggleImmersiveFullscreenCommand;
	public ICommand ToggleImmersiveFullscreenCommand => toggleImmersiveFullscreenCommand ??= new DelegateCommand(ToggleImmersiveFullscreen);
	internal void ToggleImmersiveFullscreen() {
		if (UserControl?.Object is not { } uc || Window.GetWindow(uc) is not WindowBase window) {
			return;
		}

		window.ToggleImmersiveFullScreen();
		SyncFullScreenState(window);
	}

	private DelegateCommand? exitImmersiveFullscreenCommand;
	public ICommand ExitImmersiveFullscreenCommand => exitImmersiveFullscreenCommand ??= new DelegateCommand(ExitImmersiveFullscreen);
	internal void ExitImmersiveFullscreen() {
		if (UserControl?.Object is not { } uc || Window.GetWindow(uc) is not WindowBase window) {
			return;
		}

		if (window.IsImmersiveFullScreen) {
			window.SetFullScreenMode(fullScreen: false, immersive: false);
			SyncFullScreenState(window);
			DismissFullscreenHintToast();
		}
	}

	private DelegateCommand? openSessionStatsCommand;
	public ICommand OpenSessionStatsCommand => openSessionStatsCommand ??= new DelegateCommand(OpenSessionStats);
	private void OpenSessionStats() {
		Window? owner = UserControl?.Object is { } uc ? Window.GetWindow(uc) : null;
		SessionStatsWindow.ShowOrActivate(owner, SearchSubmit, StatisticsTab.Session);
	}

	private DelegateCommand? openTrafficStatsCommand;
	public ICommand OpenTrafficStatsCommand => openTrafficStatsCommand ??= new DelegateCommand(OpenTrafficStats);
	private void OpenTrafficStats() {
		Window? owner = UserControl?.Object is { } uc ? Window.GetWindow(uc) : null;
		SessionStatsWindow.ShowOrActivate(owner, SearchSubmit, StatisticsTab.Traffic);
	}

	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();
	public IUIObjectService<UserControl> UserControl => GetService<ITypedUIObjectService>(nameof(UserControl)).As<UserControl>();

	public IUIObjectService<ButtonPopup> SearchPopupService => GetService<ITypedUIObjectService>(nameof(SearchPopupService)).As<ButtonPopup>();
	internal SearchViewModel? SearchPopupViewModel { get; set; }
	internal SearchViewModel? EditTabSearchPopupViewModel { get; set; }
	public IUIObjectService<ButtonPopup> SitePopupService => GetService<ITypedUIObjectService>(nameof(SitePopupService)).As<ButtonPopup>();

	internal event Action<PostTabItem>? EditTabTagsRequested;
	internal event Action? CloseEditTabTagsRequested;

	public bool IsEditTabTagsPopupOpen {
		get => GetProperty(() => IsEditTabTagsPopupOpen);
		internal set => SetProperty(() => IsEditTabTagsPopupOpen, value);
	}

	public IDialogServiceEx AppSettingsDialog => GetService<IDialogServiceEx>(nameof(AppSettingsDialog));
	public IDialogServiceEx DownloadDialog => GetService<IDialogServiceEx>(nameof(DownloadDialog));

	public IAppManager AppManager { get; } = appManager;
	public IViewConfigService ViewConfigService { get; } = viewConfigService;
	public ViewParameter? ViewParameter { get; private set; }

	public ObservableCollection<PostTabItem> Tabs { get; } = [];

	private bool isRestoringSession;
	private bool downloadFeedbackSubscribed;
	private bool bookmarksLoaded;
	private DispatcherTimer? downloadIconFeedbackTimer;
	private DispatcherTimer? downloadToastTimer;

	public bool IsDownloadButtonFeedbackActive {
		get => GetProperty(() => IsDownloadButtonFeedbackActive);
		set => SetProperty(() => IsDownloadButtonFeedbackActive, value);
	}

	public bool ShowDownloadAddedToast {
		get => GetProperty(() => ShowDownloadAddedToast);
		set => SetProperty(() => ShowDownloadAddedToast, value);
	}

	public string DownloadAddedToastText {
		get => GetProperty(() => DownloadAddedToastText);
		set => SetProperty(() => DownloadAddedToastText, value);
	}

	public bool IsTabsManageSelecting {
		get => GetProperty(() => IsTabsManageSelecting);
		set {
			bool previous = GetProperty(() => IsTabsManageSelecting);
			SetProperty(() => IsTabsManageSelecting, value);
			if (previous && !value) {
				tabSelectionAnchor = null;
				foreach (PostTabItem tab in Tabs) {
					tab.IsManageSelected = false;
				}
			}

			NotifyTabOverviewChanged();
		}
	}

	public string TabsOverviewTitle {
		get {
			LocalizationService loc = LocalizationService.Instance;
			string tabs = loc.Format(LocKeys.E621_Tabs_CountFormat, Tabs.Count);
			if (!IsTabsManageSelecting) {
				return tabs;
			}

			int selected = Tabs.Count(tab => tab.IsManageSelected);
			return selected == 0 ? tabs : loc.Format(LocKeys.E621_Overview_TitleWithSelected, tabs, selected);
		}
	}

	public bool ShowBookmarksPanel {
		get => GetProperty(() => ShowBookmarksPanel);
		set {
			bool previous = GetProperty(() => ShowBookmarksPanel);
			SetProperty(() => ShowBookmarksPanel, value);
			if (previous != value) {
				RaisePropertyChanged(() => BookmarksPanelWidth);
			}
		}
	}

	public GridLength BookmarksPanelWidth => ShowBookmarksPanel ? new GridLength(260) : new GridLength(0);

	public ObservableCollection<BookmarkNode> BookmarkRoots { get; } = [];

	public ObservableCollection<RecentClosedMenuEntry> RecentClosedMenuItems { get; } = [];

	private readonly List<ClosedTabBatch> recentClosedBatches = [];
	private const int MaxRecentClosedMenuItems = 30;
	private const int MaxStoredClosedBatches = 500;
	private bool closedTabsLoaded;

	public event EventHandler? RecentClosedTabsChanged;

	public bool HasRecentClosedTabs => recentClosedBatches.Count > 0;

	public BookmarkNode? SelectedBookmark {
		get => GetProperty(() => SelectedBookmark);
		set {
			SetProperty(() => SelectedBookmark, value);
			openBookmarkCommand?.RaiseCanExecuteChanged();
			deleteBookmarkCommand?.RaiseCanExecuteChanged();
		}
	}

	public IDropTarget BookmarkDropHandler { get; private set; } = null!;

	public E621UserService UserService {
		get => GetProperty(() => UserService);
		private set => SetProperty(() => UserService, value);
	}


	public bool ShowTabsManage {
		get => GetProperty(() => ShowTabsManage);
		set {
			if (SetProperty(() => ShowTabsManage, value)) {
				RaisePropertyChanged(() => IsTabOverviewVisible);
				ScheduleSessionSave();
			}
		}
	}

	public bool IsTabOverviewVisible { get => field && (ShowTabsManage || Tabs.Count == 0); private set; }

	private readonly TabActivationHistory<PostTabItem> tabActivationHistory = new();
	private bool suppressTabHistory;

	public int TabSelectedIndex {
		get => GetProperty(() => TabSelectedIndex);
		set {
			int previous = GetProperty(() => TabSelectedIndex);
			SetProperty(() => TabSelectedIndex, value);
			if (previous == value) {
				return;
			}

			if (!suppressTabHistory && !isRestoringSession) {
				RecordTabActivation(previous);
			}

			if (!suppressAutoExpandGroup && !isRestoringSession) {
				EnsureGroupExpandedForTab(GetSelectedTab());
			}

			RaisePropertyChanged(() => SelectedTab);
			ScheduleSessionSave();
		}
	}

	private PostTabItem? GetSelectedTab() {
		int index = TabSelectedIndex;
		if (index < 0 || index >= Tabs.Count) {
			return null;
		}

		return Tabs[index];
	}

	private void RecordTabActivation(int previousIndex) {
		if (previousIndex < 0 || previousIndex >= Tabs.Count) {
			return;
		}

		tabActivationHistory.Record(Tabs[previousIndex]);
	}

	public bool IsLoggedIn {
		get => GetProperty(() => IsLoggedIn);
		set => SetProperty(() => IsLoggedIn, value);
	}

	public IDockPanel SelectedDockPanelItem {
		get => GetProperty(() => SelectedDockPanelItem);
		set {
			SetProperty(() => SelectedDockPanelItem, value);
			value?.Focus();
			ScheduleDockLayoutSave();
		}
	}

	public DockPanelManager DockPanelManager { get; } = new();

	public bool IsDockPanelCollapsed {
		get => GetProperty(() => IsDockPanelCollapsed);
		set {
			if (SetProperty(() => IsDockPanelCollapsed, value)) {
				RaiseDockEffectiveProperties();
				ScheduleDockLayoutSave();
			}
		}
	}

	private bool sessionFlushRegistered;
	private bool languageSubscribed;

	public void Initialize(ViewParameter parameter) {
		Volatile.Write(ref cachedSiteApiHost, E621API.GetApiHost(parameter.ModuleType));
		ViewParameter = parameter;
		RaisePropertyChanged(() => CurrentSiteDisplayName);
		RaisePropertyChanged(() => ImmersiveWindowTitleText);

		if (!languageSubscribed) {
			languageSubscribed = true;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
		}

		if (!sessionFlushRegistered) {
			sessionFlushRegistered = true;
			E621SessionFlush.RegisterSessionFlush(FlushSessionSnapshot);
		}

		Tabs.CollectionChanged += Tabs_CollectionChanged;

		UserService = E621UserService.GetUserService(parameter.ModuleType);
		IsLoggedIn = UserService.LoggedInUser != null;
		UserService.LoginChanged += UserService_LoginChanged;
		RefreshActiveHoliday(autoCelebrateIfNew: false);
		_ = UserService.Initialize();

		DockPanelManager.Initialize(application, this);
		EnsureDockLayoutListening();

		BookmarkDropHandler = new TabBookmarkDropHandler(this);
		TabDropHandler = new TabStripDropHandler(this);
		ShowBookmarksPanel = true;
		LoadBookmarks();
		LoadClosedTabs();

		if (!downloadFeedbackSubscribed) {
			downloadFeedbackSubscribed = true;
			DownloadService.DownloadsQueued += OnDownloadsQueued;
			DownloadService.BrowseLibraryRequested += OnBrowseLibraryRequested;
			IoC.EventAggregator.GetEvent<ProfileDataImportedEvent>().Subscribe(OnProfileDataImported);
			if (ShortcutService.Instance is { } shortcutSvc) {
				shortcutSvc.ShortcutsChanged += (_, _) => RaisePropertyChanged(() => PanicBlurResumeHint);
			}
		}
		if (!holidayEventsSubscribed) {
			holidayEventsSubscribed = true;
			AppConfig.HolidayOverrideChanged += OnAppConfigHolidayOverrideChanged;
			AppConfig.ConfettiRequested += OnAppConfigConfettiRequested;
		}
		if (!siteStatusSubscribed) {
			siteStatusSubscribed = true;
			SiteStatusService.Instance.StatusChanged += OnSiteStatusServiceChanged;
		}
		if (!subscriptionsEventsSubscribed && ViewParameter != null && !ViewParameter.ModuleType.IsRetired()) {
			subscriptionsEventsSubscribed = true;
			SubscriptionService subSvc = SubscriptionService.Get(ViewParameter.ModuleType);
			SubscriptionSyncService syncSvc = SubscriptionSyncService.Get(ViewParameter.ModuleType);
			subSvc.Changed += OnSubscriptionsServiceChanged;
			syncSvc.SyncStateChanged += OnSubscriptionSyncStateChanged;
			syncSvc.ToastNotificationRequested += OnSubscriptionToastRequested;
			syncSvc.EnsureBackgroundMonitorStarted();
		}
		lastObservedSiteState = CurrentSiteHealth.State;
		RaiseSiteHealthProperties();
		RaiseSubscriptionsRailProperties();
	}

	private void OnProfileDataImported(ProfileDataImportedEventArgs args) {
		if (!args.ImportedSections.HasFlag(SettingsPackageSections.Bookmarks)) {
			return;
		}
		Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		if (dispatcher.CheckAccess()) {
			LoadBookmarks();
		} else {
			dispatcher.BeginInvoke(LoadBookmarks);
		}
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RefreshActiveHoliday(autoCelebrateIfNew: false);
		RaisePropertyChanged(() => ActiveHolidayBadgeLabel);
		RaisePropertyChanged(() => ActiveHolidayToolTip);
		RaiseSiteHealthProperties();
		RaisePropertyChanged(() => PanicBlurResumeHint);
		RaisePropertyChanged(() => TabsOverviewTitle);
		RaisePropertyChanged(() => TabContextCloseHeader);

		foreach (TabGroupColorOption option in TabGroupColorPresets) {
			option.RefreshLocalization();
		}
		foreach (TabGroupItem group in TabGroups) {
			group.RefreshLocalization();
		}
		foreach (TabOverviewSection section in TabOverviewSections) {
			section.RefreshFromGroup();
		}
		foreach (PostTabItem tab in Tabs) {
			tab.RefreshLocalization();
		}
		foreach (BookmarkNode root in BookmarkRoots) {
			root.RefreshLocalization();
		}
		RebuildRecentClosedMenu();
		if (IsTabSwitcherVisible) {
			PostTabItem? selected = SelectedTabSwitcherItem?.Tab;
			RebuildTabSwitcherItems();
			SelectedTabSwitcherItem = selected != null
				? TabSwitcherItems.FirstOrDefault(entry => ReferenceEquals(entry.Tab, selected))
				: TabSwitcherItems.FirstOrDefault();
		}
	}

	private void OnDownloadsQueued(object? sender, int count) {
		if (count <= 0) {
			return;
		}

		SessionStatsService.Instance.RecordDownloaded(count);
		ShowToast(
			LocalizationService.Instance.Format(LocKeys.E621_Main_DownloadsQueuedToast, count),
			pulseDownloadButton: true);
	}

	public void ShowToast(string message, bool pulseDownloadButton = false) {
		if (message.IsBlank()) {
			return;
		}

		void Show() {
			IsDownloadButtonFeedbackActive = false;
			ShowDownloadAddedToast = false;

			DownloadAddedToastText = message;
			if (pulseDownloadButton) {
				IsDownloadButtonFeedbackActive = true;
			}

			ShowDownloadAddedToast = true;

			if (pulseDownloadButton) {
				downloadIconFeedbackTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
				downloadIconFeedbackTimer.Tick -= OnDownloadIconFeedbackTimerTick;
				downloadIconFeedbackTimer.Tick += OnDownloadIconFeedbackTimerTick;
				downloadIconFeedbackTimer.Stop();
				downloadIconFeedbackTimer.Start();
			}

			downloadToastTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
			downloadToastTimer.Tick -= OnDownloadToastTimerTick;
			downloadToastTimer.Tick += OnDownloadToastTimerTick;
			downloadToastTimer.Stop();
			downloadToastTimer.Start();
		}

		Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		if (dispatcher.CheckAccess()) {
			Show();
		} else {
			dispatcher.BeginInvoke(Show);
		}
	}

	private void OnDownloadIconFeedbackTimerTick(object? sender, EventArgs e) {
		downloadIconFeedbackTimer?.Stop();
		IsDownloadButtonFeedbackActive = false;
	}

	private void OnDownloadToastTimerTick(object? sender, EventArgs e) {
		downloadToastTimer?.Stop();
		ShowDownloadAddedToast = false;
	}

	private void Tabs_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		BackToTabsCommand.RaiseCanExecuteChanged();
		stepTabSwitcherCommand?.RaiseCanExecuteChanged();
		RaisePropertyChanged(() => Tabs);
		RaisePropertyChanged(() => SelectedTab);
		SyncGroupLayoutAndSections(scheduleSave: false);
		NotifyTabOverviewChanged();
		ScheduleSessionSave();
	}

	private PostTabItem CreateTabItem(string[] tags, int initialPage = 1, string? initialPageCursor = null) {
		PostTabItem item = new(this, tags, initialPage, initialPageCursor);
		return item;
	}

	private PostTabItem CreateTabFromRecord(ClosedTabRecord record) =>
		CreateTabFromKind(
			record.Kind,
			record.Tags,
			record.Page,
			record.PoolId,
			record.RelationsRootPostId,
			record.SetId,
			record.CollectionId,
			record.CustomTitle,
			record.PinnedPostIds,
			record.PageCursor);

	private PostTabItem CreateTabFromSession(TabSessionState tab) {
		PostTabKind kind = Enum.IsDefined(typeof(PostTabKind), tab.Kind) ? (PostTabKind)tab.Kind : PostTabKind.Search;
		PostTabItem item = CreateTabFromKind(
			kind,
			tab.Tags,
			Math.Max(1, tab.CurrentPage),
			tab.PoolId,
			tab.RelationsRootPostId,
			tab.SetId,
			tab.CollectionId,
			tab.CustomTitle,
			tab.PinnedPostIds,
			tab.PageCursor);
		item.RestoredSession = tab;
		return item;
	}

	private PostTabItem CreateTabFromKind(
		PostTabKind kind,
		string[]? tags,
		int page,
		int? poolId,
		int? relationsRootPostId,
		int? setId,
		string? collectionId = null,
		string? customTitle = null,
		int[]? pinnedPostIds = null,
		string? pageCursor = null
	) => kind switch {
		PostTabKind.Pool when poolId is int pid => PostTabItem.CreatePool(this, pid, page),
		PostTabKind.Set when setId is int sid => PostTabItem.CreateSet(this, sid, page),
		PostTabKind.Relations when relationsRootPostId is int rid => PostTabItem.CreateRelations(this, rid),
		PostTabKind.Collection when !string.IsNullOrWhiteSpace(collectionId) => PostTabItem.CreateLocalCollectionById(this, collectionId, customTitle, page),
		PostTabKind.Collection when pinnedPostIds is { Length: > 0 } => PostTabItem.CreatePinnedPostIds(this, pinnedPostIds, customTitle, page),
		PostTabKind.Downloads => PostTabItem.CreateDownloadsLibrary(this, page),
		PostTabKind.Subscriptions => PostTabItem.CreateSubscriptions(this, page),
		_ => CreateTabItem(tags ?? [], page, pageCursor),
	};

	private PostTabItem CloneTabItem(PostTabItem item, int? overridePage = null) {
		int page = Math.Max(1, overridePage ?? item.GetContentPage());
		string? pageCursor = page > E621API.MaxNumberedPages ? item.GetPageCursor(page) : null;
		return item.Kind switch {
			PostTabKind.Pool when item.PoolId is int pid => PostTabItem.CreatePool(this, pid, page),
			PostTabKind.Set when item.SetId is int sid => PostTabItem.CreateSet(this, sid, page),
			PostTabKind.Relations when item.RelationsRootPostId is int rid => PostTabItem.CreateRelations(this, rid),
			PostTabKind.Collection when !string.IsNullOrWhiteSpace(item.CollectionId) => PostTabItem.CreateLocalCollectionById(this, item.CollectionId, item.Title, page),
			PostTabKind.Collection => PostTabItem.CreatePinnedPostIds(this, item.PinnedPostIds, item.CustomTitle ?? item.Title, page),
			PostTabKind.Downloads => PostTabItem.CreateDownloadsLibrary(this, page),
			PostTabKind.Subscriptions => PostTabItem.CreateSubscriptions(this, page),
			_ => CreateTabItem(item.Tags, page, pageCursor),
		};
	}

	private void InsertTabAdjacent(PostTabItem? anchor, PostTabItem newTab, bool activate, string? backgroundToast = null, bool inheritGroup = true) {
		if (inheritGroup && newTab.Group == null && anchor?.Group != null) {
			newTab.Group = anchor.Group;
		}
		if (activate && newTab.Group is { IsCollapsed: true } grp) {
			grp.IsCollapsed = false;
		}

		int anchorIndex = anchor != null ? Tabs.IndexOf(anchor) : TabSelectedIndex;
		int insertIndex = anchorIndex >= 0 && anchorIndex < Tabs.Count ? anchorIndex + 1 : Tabs.Count;
		int previousSelected = TabSelectedIndex;

		if (!activate) {
			suppressTabHistory = true;
			try {
				Tabs.Insert(insertIndex, newTab);
				if (previousSelected >= 0 && insertIndex <= previousSelected) {
					TabSelectedIndex = previousSelected + 1;
				}
			} finally {
				suppressTabHistory = false;
			}

			if (!string.IsNullOrWhiteSpace(backgroundToast)) {
				ShowToast(backgroundToast);
			}
			return;
		}

		Tabs.Insert(insertIndex, newTab);
		if (IsTabOverviewVisible) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}
		TabSelectedIndex = insertIndex;

		DispatcherService.Dispatcher.BeginInvoke(() => {
			UserControl.Focus();
		}, DispatcherPriority.Loaded);
	}

	public void OpenTabAtPage(PostTabItem sourceTab, int page, bool activate = true) {
		if (ViewParameter == null || sourceTab == null || page < 1) {
			return;
		}

		PostTabItem newTab = CloneTabItem(sourceTab, overridePage: page);
		InsertTabAdjacent(
			sourceTab,
			newTab,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedPageBgToast, page));
	}

	public void OpenSinglePostInNewTab(E621Post post, PostTabItem? anchorTab = null, bool activate = true) {
		if (ViewParameter == null || post == null || post.ID <= 0) {
			return;
		}

		PostTabItem item = PostTabItem.CreateSinglePost(this, post);
		InsertTabAdjacent(
			anchorTab ?? ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedPostBgToast, post.ID));
	}

	public void OpenPinnedPostsInNewTab(IReadOnlyList<E621Post> posts, PostTabItem? anchorTab = null, bool activate = true, string? customTitle = null) {
		if (ViewParameter == null || posts == null || posts.Count == 0) {
			return;
		}

		if (posts.Count == 1 && string.IsNullOrWhiteSpace(customTitle)) {
			OpenSinglePostInNewTab(posts[0], anchorTab, activate);
			return;
		}

		PostTabItem item = PostTabItem.CreatePinnedPosts(this, posts, customTitle);
		InsertTabAdjacent(
			anchorTab ?? ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedPostsCountBgToast, posts.Count));
	}

	public void OpenLocalCollectionTab(LocalCollection collection, bool activate = true) {
		if (ViewParameter == null || collection == null) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(t => t.Kind == PostTabKind.Collection && string.Equals(t.CollectionId, collection.Id, StringComparison.Ordinal));
		if (existing >= 0) {
			if (activate) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}
				TabSelectedIndex = existing;
			}
			return;
		}

		PostTabItem item = PostTabItem.CreateLocalCollection(this, collection);
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedNamedBgToast, collection.Name),
			inheritGroup: false);
	}

	private readonly HashSet<string> inflightCollectionDownloads = new(StringComparer.Ordinal);

	public bool IsDownloadingCollection {
		get => GetProperty(() => IsDownloadingCollection);
		private set {
			if (SetProperty(() => IsDownloadingCollection, value)) {
				RaisePropertyChanged(() => IsCollectionDownloadIndeterminate);
			}
		}
	}

	public int CollectionDownloadFetched {
		get => GetProperty(() => CollectionDownloadFetched);
		private set => SetProperty(() => CollectionDownloadFetched, value);
	}

	public int CollectionDownloadTotal {
		get => GetProperty(() => CollectionDownloadTotal);
		private set {
			if (SetProperty(() => CollectionDownloadTotal, value)) {
				RaisePropertyChanged(() => CollectionDownloadMaximum);
				RaisePropertyChanged(() => IsCollectionDownloadIndeterminate);
			}
		}
	}

	public int CollectionDownloadMaximum => Math.Max(1, CollectionDownloadTotal);
	public bool IsCollectionDownloadIndeterminate => IsDownloadingCollection && CollectionDownloadTotal <= 0;

	public string CollectionDownloadStatusText {
		get => GetProperty(() => CollectionDownloadStatusText) ?? string.Empty;
		private set => SetProperty(() => CollectionDownloadStatusText, value);
	}

	public async Task DownloadLocalCollectionAsync(string? collectionId) {
		if (ViewParameter == null || string.IsNullOrWhiteSpace(collectionId)) {
			return;
		}

		LocalizationService loc = LocalizationService.Instance;
		LocalCollection? col = LocalCollectionService.Get(ViewParameter.ModuleType).FindById(collectionId);
		if (col == null || col.PostIds.Count == 0) {
			ShowToast(loc.GetString(LocKeys.E621_Posts_CollectionEmptyTitle));
			return;
		}

		string folder = AppSettingsService.Instance.Model.DownloadFolderPath;
		if (folder.IsBlank()) {
			ShowToast(loc.GetString(LocKeys.E621_Posts_SetDownloadFolderToast));
			ShowAppSettingsDialog();
			return;
		}

		if (!inflightCollectionDownloads.Add(col.Id)) {
			return;
		}

		CollectionDownloadFetched = 0;
		CollectionDownloadTotal = 0;
		CollectionDownloadStatusText = loc.GetString(LocKeys.E621_CollectionsPanel_DownloadingStarting);
		IsDownloadingCollection = true;

		try {
			Dictionary<int, E621Post> postsById = [];
			foreach (PostTabItem tab in Tabs) {
				foreach (E621Post loaded in tab.Posts) {
					if (loaded.ID > 0 && !loaded.HasNoValidURLs()) {
						postsById.TryAdd(loaded.ID, loaded);
					}
				}
			}

			int[] missingIds = col.PostIds
				.Where(id => id > 0 && !postsById.ContainsKey(id))
				.Distinct()
				.ToArray();

			if (missingIds.Length > 0) {
				CollectionDownloadTotal = missingIds.Length;
				CollectionDownloadStatusText = loc.Format(LocKeys.E621_CollectionsPanel_DownloadingProgress, 0, missingIds.Length);
				ShowToast(loc.Format(LocKeys.E621_CollectionsPanel_FetchingDownloadToast, col.PostCount, col.Name));
				Progress<(int Fetched, int Total)> fetchProgress = new(p => {
					CollectionDownloadTotal = p.Total;
					CollectionDownloadFetched = p.Fetched;
					CollectionDownloadStatusText = loc.Format(LocKeys.E621_CollectionsPanel_DownloadingProgress, p.Fetched, p.Total);
				});
				E621Post[] fetched = await E621API.GetAPI(ViewParameter.ModuleType).GetPostsByIdsAsync(missingIds, progress: fetchProgress);
				foreach (E621Post post in fetched) {
					if (post.ID > 0 && !post.HasNoValidURLs()) {
						postsById[post.ID] = post;
					}
				}
			}

			string subDirectory = NameTemplateHandler.SanitizePathSegment(col.Name);
			if (string.IsNullOrWhiteSpace(subDirectory)) {
				subDirectory = "Collection";
			}

			string site = E621API.GetHost(ViewParameter.ModuleType);
			List<E621PostDownloadable> items = [];
			foreach (int id in col.PostIds) {
				if (postsById.TryGetValue(id, out E621Post? post)
					&& post.File != null
					&& post.File.URL.IsNotBlank()) {
					items.Add(new E621PostDownloadable(post, site, subDirectory));
				}
			}

			if (items.Count == 0) {
				ShowToast(loc.GetString(LocKeys.E621_DragExport_NoMedia));
				return;
			}

			DownloadService.StartDownloads(items, folder);
		} catch (Exception ex) {
			appLog.Error(ex, "Failed to download local collection");
			ShowToast(loc.GetString(LocKeys.E621_Posts_LoadErrorTitle));
		} finally {
			inflightCollectionDownloads.Remove(col.Id);
			if (inflightCollectionDownloads.Count == 0) {
				IsDownloadingCollection = false;
				CollectionDownloadFetched = 0;
				CollectionDownloadTotal = 0;
				CollectionDownloadStatusText = string.Empty;
			}
		}
	}

	public void OpenPoolTab(int poolId, bool activate = true, int initialPage = 1) {
		if (ViewParameter == null || poolId <= 0) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(t => t.Kind == PostTabKind.Pool && t.PoolId == poolId);
		if (existing >= 0) {
			if (activate) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}
				TabSelectedIndex = existing;
			} else {
				ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Tabs_PoolAlreadyOpenToast, poolId));
			}
			return;
		}

		PostTabItem item = PostTabItem.CreatePool(this, poolId, Math.Max(1, initialPage));
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedPoolBgToast, poolId));
	}

	public void OpenSetTab(int setId, bool activate = true) {
		if (ViewParameter == null || setId <= 0) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(t => t.Kind == PostTabKind.Set && t.SetId == setId);
		if (existing >= 0) {
			if (activate) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}
				TabSelectedIndex = existing;
			} else {
				ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Tabs_SetAlreadyOpenToast, setId));
			}
			return;
		}

		PostTabItem item = PostTabItem.CreateSet(this, setId);
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedSetBgToast, setId));
	}

	public void OpenRelationsTab(int rootPostId) {
		if (ViewParameter == null || rootPostId <= 0) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(t => t.Kind == PostTabKind.Relations && t.RelationsRootPostId == rootPostId);
		if (existing >= 0) {
			TabSelectedIndex = existing;
			return;
		}

		PostTabItem item = PostTabItem.CreateRelations(this, rootPostId);
		Tabs.Add(item);
		TabSelectedIndex = Tabs.Count - 1;
	}

	public void OpenPostByIdTab(int postId, bool activate = true) {
		if (ViewParameter == null || postId <= 0) {
			return;
		}

		PostTabItem item = new(this, [$"id:{postId}"]) { AutoOpenPostId = postId };
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedPostBgToast, postId));
	}

	public void OpenSearchTab(IReadOnlyList<string> rawTags, bool activate = true) {
		if (ViewParameter == null || rawTags == null || rawTags.Count == 0) {
			return;
		}

		string[] tags = rawTags
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.SelectMany(t => t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			.ToArray();
		if (tags.Length == 0) {
			return;
		}

		PostTabItem item = CreateTabItem(tags);
		searchRecordHistoryService.AddRecord(SearchTagsRecord.Create(tags), ViewParameter.ModuleType);
		SessionStatsService.Instance.RecordSearch();
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedNamedBgToast, string.Join(' ', tags)));
	}

	public void ScheduleSessionSave() => WriteSessionToProfile(flush: false);

	/// <summary>Captures live tab state (open PostDetail, video time, image viewport, scroll) and flushes to profile.</summary>
	public void FlushSessionSnapshot() {
		if (!tabsRestored) {
			return;
		}
		WriteSessionToProfile(flush: true);
	}

	private void WriteSessionToProfile(bool flush) {
		if (isRestoringSession || ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		ModuleSessionState session = new() {
			Module = module,
			SelectedTabIndex = TabSelectedIndex,
			IsTabOverviewVisible = ShowTabsManage,
			TabGroups = TabGroups.Select(g => g.ToState()).ToList(),
			Tabs = Tabs.Select(t => t.CaptureSessionState()).ToList(),
		};

		List<ModuleSessionState> modules = appProfileService.Model.Modules
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();
		modules.Add(session);
		appProfileService.Model.Modules = modules;
		appProfileService.ScheduleSave();
		if (flush) {
			appProfileService.FlushSave();
		}
	}

	private bool tabsRestored;

	internal void EnsureTabsRestoredForNavigation() {
		if (!tabsRestored) {
			RestoreOrCreateTabs();
		}
	}

	private DelegateCommand? loadedCommand;
	public IDelegateCommand LoadedCommand => loadedCommand ??= new(Loaded);
	private void Loaded() => DispatcherService.Dispatcher.BeginInvoke(async () => {
		RestoreDockLayout();
		RestoreOrCreateTabs();
		RefreshActiveHoliday(autoCelebrateIfNew: true);
		await InitializeLoginAsync();
		RefreshActiveHoliday(autoCelebrateIfNew: true);
	}, DispatcherPriority.Background);

	private void RestoreOrCreateTabs() {
		if (tabsRestored || ViewParameter == null) {
			return;
		}
		tabsRestored = true;

		isRestoringSession = true;
		try {
			string module = ViewParameter.ModuleType.ToString();
			ModuleSessionState? saved = appProfileService.Model.Modules
				.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));

			if (Tabs.Count > 0) {
				// User already opened tabs before restore ran; keep them.
			} else if (saved?.Tabs is { Count: > 0 }) {
				TabGroups.Clear();
				Dictionary<string, TabGroupItem> restoredGroups = new(StringComparer.Ordinal);
				if (saved.TabGroups is { Count: > 0 }) {
					foreach (TabGroupState groupState in saved.TabGroups) {
						if (string.IsNullOrWhiteSpace(groupState.Id)) {
							continue;
						}
						TabGroupItem group = TabGroupItem.FromState(groupState);
						if (restoredGroups.TryAdd(group.Id, group)) {
							TabGroups.Add(group);
						}
					}
				}

				foreach (TabSessionState tab in saved.Tabs) {
					PostTabItem item = CreateTabFromSession(tab);
					if (!string.IsNullOrWhiteSpace(tab.GroupId) && restoredGroups.TryGetValue(tab.GroupId, out TabGroupItem? owningGroup)) {
						item.Group = owningGroup;
					}
					Tabs.Add(item);
				}

				TabSelectedIndex = NumberHelper.Clamp(saved.SelectedTabIndex, 0, Tabs.Count - 1);
				if (saved.IsTabOverviewVisible is bool overviewVisible) {
					ShowTabsManage = overviewVisible;
				}
			} else {
				Tabs.Add(CreateTabItem(["wallpaper", "rating:safe"]));
				TabSelectedIndex = 0;
			}
		} finally {
			isRestoringSession = false;
			SyncGroupLayoutAndSections(scheduleSave: false);
			IsTabOverviewVisible = true;
			RaisePropertyChanged(() => IsTabOverviewVisible);
		}
	}

	private async Task InitializeLoginAsync() {
		try {
			if (UserService != null) {
				await UserService.Initialize();
			}
		} catch (Exception ex) {
			appLog.Error(ex, "Auto-login failed");
			Debug.WriteLine(ex);
		}
	}

	public void SearchSubmit(string[] tags) {
		SearchPopupService.Object.Hide();
		CloseEditTabTagsPopup();

		if (ViewParameter != null) {

			PostTabItem item = CreateTabItem(tags);
			Tabs.Add(item);
			TabSelectedIndex = Tabs.Count - 1;

			DispatcherService.Dispatcher.BeginInvoke(() => {
				UserControl.Focus();
			}, DispatcherPriority.Loaded);

			searchRecordHistoryService.AddRecord(SearchTagsRecord.Create(tags), ViewParameter.ModuleType);
			SessionStatsService.Instance.RecordSearch();
		}

	}

	public void ReplaceTabTags(PostTabItem target, string[] tags) {
		SearchPopupService.Object.Hide();
		CloseEditTabTagsPopup();

		if (ViewParameter == null) {
			return;
		}

		int index = Tabs.IndexOf(target);
		if (index < 0) {
			SearchSubmit(tags);
			return;
		}

		PostTabItem replacement = CreateTabItem(tags);
		replacement.Group = target.Group;
		tabActivationHistory.Replace(target, replacement);
		Tabs[index] = replacement;

		if (ShowTabsManage) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}

		if (TabSelectedIndex == index) {
			RaisePropertyChanged(() => TabSelectedIndex);
			RaisePropertyChanged(() => SelectedTab);
		} else {
			TabSelectedIndex = index;
		}

		target.Dispose();

		DispatcherService.Dispatcher.BeginInvoke(() => {
			UserControl.Focus();
		}, DispatcherPriority.Loaded);

		searchRecordHistoryService.AddRecord(SearchTagsRecord.Create(tags), ViewParameter.ModuleType);
		SessionStatsService.Instance.RecordSearch();
	}

	public void CloseEditTabTagsPopup() {
		EditTabSearchPopupViewModel?.ClearEditTab();
		CloseEditTabTagsRequested?.Invoke();
	}

	private void UserService_LoginChanged(E621User? sender, E621Post? args) {
		IsLoggedIn = sender != null;
		RefreshActiveHoliday(autoCelebrateIfNew: true);
	}

	private DelegateCommand<ModuleType>? showModuleCommand;
	public ICommand ShowModuleCommand => showModuleCommand ??= new DelegateCommand<ModuleType>(module => {
		SitePopupService.Object.Hide();
		ViewParameter?.ModuleNavigationActions?.ShowModule?.Invoke(module);
	});

	private DelegateCommand<string>? showSiteModuleCommand;
	public ICommand ShowSiteModuleCommand => showSiteModuleCommand ??= new DelegateCommand<string>(moduleId => {
		SitePopupService.Object.Hide();
		ViewParameter?.ModuleNavigationActions?.ShowSiteModule?.Invoke(moduleId);
	});



	internal void OpenShortcutsSettings() {
		if (CanShowAppSettingsDialog()) {
			AppSettingsDialog.ShowOKCancel(this, "Shortcuts");
		}
	}

	private DelegateCommand? showAppSettingsDialogCommand;
	public IDelegateCommand ShowAppSettingsDialogCommand => showAppSettingsDialogCommand ??= new(ShowAppSettingsDialog, CanShowAppSettingsDialog);
	private void ShowAppSettingsDialog() {
		if (CanShowAppSettingsDialog()) {
			AppSettingsDialog.ShowOKCancel(this, null);
		}
	}
	private bool CanShowAppSettingsDialog() => true;

	private DelegateCommand? switchThemeCommand;
	public IDelegateCommand SwitchThemeCommand => switchThemeCommand ??= new(SwitchTheme);
	private void SwitchTheme() => themeManager.ToggleTheme();




	private DelegateCommand? openDownloadCommand;
	public IDelegateCommand OpenDownloadCommand => openDownloadCommand ??= new(OpenDownload);
	private void OpenDownload() => DownloadDialog.ShowDialog(this, null);

	private bool subscriptionsEventsSubscribed;

	private DelegateCommand? openDownloadsLibraryCommand;
	public IDelegateCommand OpenDownloadsLibraryCommand => openDownloadsLibraryCommand ??= new(() => OpenDownloadsLibraryTab(activate: true));

	private DelegateCommand? openSubscriptionsCommand;
	public IDelegateCommand OpenSubscriptionsCommand => openSubscriptionsCommand ??= new(() => OpenSubscriptionsTab(activate: true));

	public int TotalUnseenSubscriptionsCount =>
		ViewParameter == null ? 0 : SubscriptionService.Get(ViewParameter.ModuleType).TotalUnseenCount;

	public bool HasUnseenSubscriptions => TotalUnseenSubscriptionsCount > 0;

	public string UnseenSubscriptionsBadgeText {
		get {
			int count = TotalUnseenSubscriptionsCount;
			return count <= 0 ? string.Empty : (count > 99 ? "99+" : count.ToString());
		}
	}

	public bool IsSyncingSubscriptions =>
		ViewParameter != null && SubscriptionSyncService.Get(ViewParameter.ModuleType).IsSyncing;

	private void RaiseSubscriptionsRailProperties() {
		RaisePropertyChanged(() => TotalUnseenSubscriptionsCount);
		RaisePropertyChanged(() => HasUnseenSubscriptions);
		RaisePropertyChanged(() => UnseenSubscriptionsBadgeText);
		RaisePropertyChanged(() => IsSyncingSubscriptions);
	}

	private void OnSubscriptionsServiceChanged(object? sender, EventArgs e) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			RaiseSubscriptionsRailProperties();
		} else {
			_ = dispatcher.BeginInvoke(RaiseSubscriptionsRailProperties);
		}
	}

	private void OnSubscriptionSyncStateChanged(object? sender, EventArgs e) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			RaiseSubscriptionsRailProperties();
		} else {
			_ = dispatcher.BeginInvoke(RaiseSubscriptionsRailProperties);
		}
	}

	private void OnSubscriptionToastRequested(string message) {
		if (string.IsNullOrWhiteSpace(message)) {
			return;
		}
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			ShowToast(message);
		} else {
			_ = dispatcher.BeginInvoke(() => ShowToast(message));
		}
	}

	public void OpenSubscriptionsTab(bool activate = true) {
		if (ViewParameter == null) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(static t => t.Kind == PostTabKind.Subscriptions);
		if (existing >= 0) {
			if (activate) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}
				TabSelectedIndex = existing;
			}
			return;
		}

		PostTabItem item = PostTabItem.CreateSubscriptions(this);
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedNamedBgToast, item.Title),
			inheritGroup: false);
	}

	public bool CanSubscribeToTab(PostTabItem? tab) {
		if (tab == null || ViewParameter == null) {
			return false;
		}
		if (tab.Kind == PostTabKind.Pool && tab.PoolId is > 0) {
			return true;
		}
		return tab.Kind == PostTabKind.Search && tab.Tags.Any(static t => !string.IsNullOrWhiteSpace(t));
	}

	public bool IsTabSubscribed(PostTabItem? tab) {
		if (!CanSubscribeToTab(tab) || tab == null || ViewParameter == null) {
			return false;
		}
		SubscriptionService svc = SubscriptionService.Get(ViewParameter.ModuleType);
		return tab.Kind == PostTabKind.Pool && tab.PoolId is int pid and > 0
			? svc.IsSubscribedPool(pid)
			: svc.IsSubscribedQuery(tab.Tags);
	}

	public void ToggleTabSubscription(PostTabItem? tab) {
		if (!CanSubscribeToTab(tab) || tab == null || ViewParameter == null) {
			return;
		}

		SubscriptionService svc = SubscriptionService.Get(ViewParameter.ModuleType);
		LocalizationService loc = LocalizationService.Instance;
		if (tab.Kind == PostTabKind.Pool && tab.PoolId is int pid and > 0) {
			string label = tab.Pool?.DisplayName ?? $"pool:{pid}";
			(SubscriptionItemState? created, bool added) = svc.TogglePoolSubscription(pid, tab.Pool?.Name);
			ShowToast(loc.Format(added ? LocKeys.E621_Subscriptions_SubscribedToastFormat : LocKeys.E621_Subscriptions_UnsubscribedToastFormat, label));
			if (added && created != null) {
				_ = SubscriptionSyncService.Get(ViewParameter.ModuleType).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [created.Id]);
			}
			return;
		}

		string queryLabel = string.Join(' ', tab.Tags.Where(static t => !string.IsNullOrWhiteSpace(t)).Select(static t => t.Trim()));
		(SubscriptionItemState? createdQuery, bool addedQuery) = svc.ToggleQuerySubscription(tab.Tags);
		ShowToast(loc.Format(addedQuery ? LocKeys.E621_Subscriptions_SubscribedToastFormat : LocKeys.E621_Subscriptions_UnsubscribedToastFormat, queryLabel));
		if (addedQuery && createdQuery != null) {
			_ = SubscriptionSyncService.Get(ViewParameter.ModuleType).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [createdQuery.Id]);
		}
	}

	public void OpenDownloadsLibraryTab(bool activate = true) {
		if (ViewParameter == null) {
			return;
		}

		int existing = Tabs.ToList().FindIndex(static t => t.Kind == PostTabKind.Downloads);
		if (existing >= 0) {
			if (activate) {
				if (IsTabOverviewVisible) {
					IsTabsManageSelecting = false;
					ShowTabsManage = false;
				}
				TabSelectedIndex = existing;
			}
			return;
		}

		PostTabItem item = PostTabItem.CreateDownloadsLibrary(this);
		InsertTabAdjacent(
			ActiveTab,
			item,
			activate,
			backgroundToast: activate ? null : LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedNamedBgToast, item.Title),
			inheritGroup: false);
	}

	private void OnBrowseLibraryRequested(object? sender, EventArgs e) {
		if (ViewParameter == null) {
			return;
		}

		string? lastFocused = appProfileService.Model.LastFocusedModule;
		string myModule = ViewParameter.ModuleType.ToString();
		bool isTargetWindow = string.Equals(lastFocused, myModule, StringComparison.OrdinalIgnoreCase)
			|| (string.IsNullOrWhiteSpace(lastFocused) && ViewParameter.ModuleType == ModuleType.E621);
		if (!isTargetWindow) {
			return;
		}

		OpenDownloadsLibraryTab(activate: true);
		if (UserControl?.Object is { } uc && System.Windows.Window.GetWindow(uc) is { } win) {
			if (win.WindowState == System.Windows.WindowState.Minimized) {
				win.WindowState = System.Windows.WindowState.Normal;
			}
			_ = win.Activate();
		}
	}

	public void Dispose() {
		if (sessionFlushRegistered) {
			sessionFlushRegistered = false;
			E621SessionFlush.UnregisterSessionFlush(FlushSessionSnapshot);
		}
		Tabs.CollectionChanged -= Tabs_CollectionChanged;
		if (UserService != null) {
			UserService.LoginChanged -= UserService_LoginChanged;
		}
		if (downloadFeedbackSubscribed) {
			downloadFeedbackSubscribed = false;
			DownloadService.DownloadsQueued -= OnDownloadsQueued;
			DownloadService.BrowseLibraryRequested -= OnBrowseLibraryRequested;
		}
		if (holidayEventsSubscribed) {
			holidayEventsSubscribed = false;
			AppConfig.HolidayOverrideChanged -= OnAppConfigHolidayOverrideChanged;
			AppConfig.ConfettiRequested -= OnAppConfigConfettiRequested;
		}
		if (siteStatusSubscribed) {
			siteStatusSubscribed = false;
			SiteStatusService.Instance.StatusChanged -= OnSiteStatusServiceChanged;
		}
		if (subscriptionsEventsSubscribed && ViewParameter != null) {
			subscriptionsEventsSubscribed = false;
			SubscriptionService subSvc = SubscriptionService.Get(ViewParameter.ModuleType);
			SubscriptionSyncService syncSvc = SubscriptionSyncService.Get(ViewParameter.ModuleType);
			subSvc.Changed -= OnSubscriptionsServiceChanged;
			syncSvc.SyncStateChanged -= OnSubscriptionSyncStateChanged;
			syncSvc.ToastNotificationRequested -= OnSubscriptionToastRequested;
		}
		if (languageSubscribed) {
			languageSubscribed = false;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
		}
		downloadIconFeedbackTimer?.Stop();
		downloadToastTimer?.Stop();
		CancelBookmarkUpdatesCheck();
		foreach (TabSwitcherEntry entry in TabSwitcherItems) {
			entry.DeactivatePreview();
		}
		TabSwitcherItems.Clear();
		SearchPopupViewModel?.Dispose();
		EditTabSearchPopupViewModel?.Dispose();
		DockPanelManager.DisposeAll();
		foreach (PostTabItem tab in Tabs.ToArray()) {
			tab.Dispose();
		}
		Tabs.Clear();
	}
}
