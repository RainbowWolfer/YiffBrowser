using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	private DispatcherTimer? maintenanceRetryTimer;

	public string CurrentApiHost => E621API.GetApiHost(ModuleType);
	public string CurrentDisplayHost => E621API.GetHost(ModuleType);

	public string MaintenanceCardBadgeText => LocalizationService.Instance.GetString(
		TabItem?.LoadingStatus.IsMaintenance == true ? LocKeys.E621_Maintenance_BadgeMaintenance : LocKeys.E621_Maintenance_BadgeUnavailable);

	public string MaintenanceCardMessage {
		get {
			string? serverMsg = TabItem?.LoadingStatus.ServerMessage;
			if (!string.IsNullOrWhiteSpace(serverMsg)) {
				return serverMsg!;
			}

			return LocalizationService.Instance.GetString(LocKeys.E621_Maintenance_DefaultMessage);
		}
	}

	public bool HasOfficialSocialStatusLinks => ModuleType is ModuleType.E621 or ModuleType.E926;

	public bool IsAutoRetryOnMaintenanceEnabled {
		get => GetProperty(() => IsAutoRetryOnMaintenanceEnabled);
		set {
			if (SetProperty(() => IsAutoRetryOnMaintenanceEnabled, value)) {
				if (value && TabItem?.LoadingStatus.IsServerOutage == true && !TabItem.LoadingStatus.ShowLoading) {
					StartMaintenanceAutoRetry(TabItem.LoadingStatus.RetryAfterSeconds);
				} else if (!value) {
					StopMaintenanceAutoRetry();
				}
				RaisePropertyChanged(() => AutoRetryStatusText);
			}
		}
	}

	public int MaintenanceRetryRemainingSeconds {
		get => GetProperty(() => MaintenanceRetryRemainingSeconds);
		private set {
			if (SetProperty(() => MaintenanceRetryRemainingSeconds, value)) {
				RaisePropertyChanged(() => AutoRetryStatusText);
			}
		}
	}

	public string AutoRetryStatusText =>
		IsAutoRetryOnMaintenanceEnabled && MaintenanceRetryRemainingSeconds > 0
			? LocalizationService.Instance.Format(LocKeys.E621_Maintenance_AutoRefreshCountdown, MaintenanceRetryRemainingSeconds)
			: LocalizationService.Instance.GetString(LocKeys.E621_Maintenance_AutoRefresh);

	private DelegateCommand? openSiteInBrowserCommand;
	public ICommand OpenSiteInBrowserCommand => openSiteInBrowserCommand ??= new DelegateCommand(() => $"https://{CurrentDisplayHost}/".OpenInBrowser());

	private DelegateCommand? openOfficialBlueskyCommand;
	public ICommand OpenOfficialBlueskyCommand => openOfficialBlueskyCommand ??= new DelegateCommand(() => "https://bsky.app/profile/e621.net".OpenInBrowser());

	private DelegateCommand? openOfficialTwitterCommand;
	public ICommand OpenOfficialTwitterCommand => openOfficialTwitterCommand ??= new DelegateCommand(() => "https://x.com/e621dotnet".OpenInBrowser());

	private void RaiseMaintenanceProperties() {
		RaisePropertyChanged(() => CurrentApiHost);
		RaisePropertyChanged(() => CurrentDisplayHost);
		RaisePropertyChanged(() => MaintenanceCardBadgeText);
		RaisePropertyChanged(() => MaintenanceCardMessage);
		RaisePropertyChanged(() => HasOfficialSocialStatusLinks);
		RaisePropertyChanged(() => AutoRetryStatusText);
	}

	private void StartMaintenanceAutoRetry(int? retryAfterSeconds) {
		StopMaintenanceAutoRetry();
		if (disposed || isHeadlessHost || !IsAutoRetryOnMaintenanceEnabled || TabItem?.LoadingStatus.IsServerOutage != true) {
			return;
		}

		int delaySeconds = Math.Clamp(retryAfterSeconds ?? 60, 15, 180);
		MaintenanceRetryRemainingSeconds = delaySeconds;

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null) {
			return;
		}

		maintenanceRetryTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) {
			Interval = TimeSpan.FromSeconds(1),
		};
		maintenanceRetryTimer.Tick += OnMaintenanceRetryTimerTick;
		maintenanceRetryTimer.Start();
	}

	private void StopMaintenanceAutoRetry() {
		if (maintenanceRetryTimer is { } timer) {
			maintenanceRetryTimer = null;
			timer.Stop();
			timer.Tick -= OnMaintenanceRetryTimerTick;
		}
		MaintenanceRetryRemainingSeconds = 0;
	}

	private void OnMaintenanceRetryTimerTick(object? sender, EventArgs e) {
		if (disposed
			|| !IsAutoRetryOnMaintenanceEnabled
			|| TabItem == null
			|| !TabItem.LoadingStatus.IsServerOutage
			|| TabItem.LoadingStatus.ShowLoading) {
			StopMaintenanceAutoRetry();
			return;
		}

		int next = MaintenanceRetryRemainingSeconds - 1;
		if (next > 0) {
			MaintenanceRetryRemainingSeconds = next;
			return;
		}

		StopMaintenanceAutoRetry();
		Refresh(reloadPageCount: true, resetScroll: false);
	}

	private void OnSiteStatusChanged(object? sender, SiteHealthSnapshot snapshot) {
		if (disposed || isHeadlessHost || !snapshot.IsHealthy) {
			return;
		}

		string targetHost = Volatile.Read(ref cachedApiHost);
		if (targetHost.Length > 0 && !string.Equals(snapshot.Host, targetHost, StringComparison.OrdinalIgnoreCase)) {
			return;
		}

		void TryRecover() {
			if (disposed
				|| !string.Equals(snapshot.Host, CurrentApiHost, StringComparison.OrdinalIgnoreCase)
				|| !IsAutoRetryOnMaintenanceEnabled
				|| TabItem == null
				|| !TabItem.LoadingStatus.IsServerOutage
				|| TabItem.LoadingStatus.ShowLoading) {
				return;
			}

			StopMaintenanceAutoRetry();
			Refresh(reloadPageCount: true, resetScroll: false);
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			TryRecover();
		} else {
			_ = dispatcher.BeginInvoke(TryRecover, DispatcherPriority.Background);
		}
	}
}
