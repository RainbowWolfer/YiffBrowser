using DevExpress.Mvvm;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.FurAffinity.ViewModels;

internal sealed class FurAffinityMainViewModel : ViewModelBase, IDisposable {
	private readonly IFaSettingsService settingsService;
	private readonly IFaProfileService profileService;
	private readonly IFaDownloadIndexService indexService;
	private readonly IFaWebViewEnvironmentService environmentService;
	private readonly IThemeManager themeManager;
	private readonly ISiteModuleNavigation? moduleNavigation;
	private readonly Dispatcher dispatcher;

	private int airspaceSuspendCount;
	private bool isDisposed;

	public IFaSettingsService SettingsService => settingsService;
	public IFaDownloadIndexService IndexService => indexService;
	public IFaWebViewEnvironmentService EnvironmentService => environmentService;
	public FaDownloadQueueService QueueService { get; }

	public ObservableCollection<FaTabViewModel> Tabs { get; } = [];
	public ObservableCollection<FaQueueItem> QueueItems => QueueService.QueueItems;

	public event EventHandler<FaTabViewModel>? NavigateActiveRequested;
	public event EventHandler<string>? ActionRequested;
	public event EventHandler? ThemeSyncRequested;
	public event EventHandler? DownloadedBadgesSyncRequested;
	public event EventHandler<FaLightboxRequest>? LightboxOpenRequested;
	public event EventHandler? SettingsDialogRequested;
	public event EventHandler? AppSettingsDialogRequested;
	public event EventHandler? SitePopupCloseRequested;
	public event EventHandler? OptsPopupCloseRequested;
	public event EventHandler? ClearBrowserCacheRequested;

	public FaTabViewModel? ActiveTab {
		get => GetProperty(() => ActiveTab);
		set {
			FaTabViewModel? previous = ActiveTab;
			if (SetProperty(() => ActiveTab, value)) {
				if (previous != null) {
					previous.IsSelected = false;
				}
				if (value != null) {
					value.IsSelected = true;
					AddressText = value.Url;
				}
				UpdatePageStatsFromActiveTab();
				SaveSessionDeferred();
			}
		}
	}

	public string AddressText {
		get => GetProperty(() => AddressText);
		set => SetProperty(() => AddressText, value);
	}

	public string CurrentUserName {
		get => GetProperty(() => CurrentUserName);
		set {
			if (SetProperty(() => CurrentUserName, value)) {
				RaisePropertyChanged(() => IsLoggedIn);
			}
		}
	}

	public bool IsLoggedIn => !string.IsNullOrWhiteSpace(CurrentUserName);

	public bool IsQueuePanelExpanded {
		get => GetProperty(() => IsQueuePanelExpanded);
		set {
			if (SetProperty(() => IsQueuePanelExpanded, value)) {
				profileService.Model.IsQueuePanelExpanded = value;
				profileService.ScheduleSave();
			}
		}
	}

	public bool IsLightboxOpen {
		get => GetProperty(() => IsLightboxOpen);
		private set {
			if (SetProperty(() => IsLightboxOpen, value)) {
				RaisePropertyChanged(() => IsWebViewAirspaceSuspended);
			}
		}
	}

	public bool IsWorkerDiagnosticOpen {
		get => GetProperty(() => IsWorkerDiagnosticOpen);
		set {
			if (SetProperty(() => IsWorkerDiagnosticOpen, value)) {
				RaisePropertyChanged(() => IsWebViewAirspaceSuspended);
			}
		}
	}

	public bool IsWebViewAirspaceSuspended => airspaceSuspendCount > 0 || IsLightboxOpen || IsWorkerDiagnosticOpen;

	public bool IncludeScrapsOnFullScrape {
		get => GetProperty(() => IncludeScrapsOnFullScrape);
		set {
			if (SetProperty(() => IncludeScrapsOnFullScrape, value)) {
				settingsService.Model.IncludeScrapsOnFullScrape = value;
				settingsService.SaveSettings();
			}
		}
	}

	public bool FollowNextPages {
		get => GetProperty(() => FollowNextPages);
		set {
			if (SetProperty(() => FollowNextPages, value)) {
				settingsService.Model.FollowNextPages = value;
				settingsService.SaveSettings();
			}
		}
	}

	public bool SkipIndexedSubmissions {
		get => GetProperty(() => SkipIndexedSubmissions);
		set {
			if (SetProperty(() => SkipIndexedSubmissions, value)) {
				settingsService.Model.SkipIndexedSubmissions = value;
				settingsService.SaveSettings();
			}
		}
	}

	public int ItemDelayMs {
		get => GetProperty(() => ItemDelayMs);
		set {
			int clamped = Math.Clamp(value, FaSettingsModel.MinItemDelayMs, FaSettingsModel.MaxItemDelayMs);
			if (SetProperty(() => ItemDelayMs, clamped)) {
				settingsService.Model.ItemDelayMs = clamped;
				settingsService.SaveSettings();
				RaisePropertyChanged(() => DelayDisplayText);
			}
		}
	}

	public string DelayDisplayText => $"{ItemDelayMs:N0} ms";

	public int IndexedCount {
		get => GetProperty(() => IndexedCount);
		private set {
			if (SetProperty(() => IndexedCount, value)) {
				RaisePropertyChanged(() => IndexedSummaryText);
			}
		}
	}

	public string IndexedSummaryText {
		get {
			string prefix = LocalizationService.Instance.GetString(LocKeys.FurAffinity_Status_IndexedPrefix).TrimEnd();
			return $"{prefix} {IndexedCount:N0}";
		}
	}

	public string IndexFilePath {
		get => GetProperty(() => IndexFilePath);
		private set => SetProperty(() => IndexFilePath, value);
	}

	public int PageTotalCount {
		get => GetProperty(() => PageTotalCount);
		private set => SetProperty(() => PageTotalCount, value);
	}

	public int PageDownloadedCount {
		get => GetProperty(() => PageDownloadedCount);
		private set => SetProperty(() => PageDownloadedCount, value);
	}

	public int PagePendingCount {
		get => GetProperty(() => PagePendingCount);
		private set => SetProperty(() => PagePendingCount, value);
	}

	public FaWorkerState WorkerState {
		get => GetProperty(() => WorkerState);
		private set {
			if (SetProperty(() => WorkerState, value)) {
				RaisePropertyChanged(() => IsWorkerPausedOrNeedsVerify);
				RaisePropertyChanged(() => IsWorkerNeedsVerification);
				RaisePropertyChanged(() => IsWorkerRunning);
				RaisePropertyChanged(() => IsWorkerIdle);
				RaisePropertyChanged(() => CanSkipWorkerItem);
				RaisePropertyChanged(() => CanResumeFromDiagnostic);
			}
		}
	}

	public bool IsWorkerRunning => WorkerState == FaWorkerState.Running;
	public bool IsWorkerIdle => WorkerState == FaWorkerState.Idle && QueueItems.Count == 0;
	public bool IsQueueEmpty => QueueItems.Count == 0;
	public bool IsWorkerPausedOrNeedsVerify => WorkerState is FaWorkerState.Paused or FaWorkerState.NeedsVerification;
	public bool IsWorkerNeedsVerification => WorkerState == FaWorkerState.NeedsVerification;
	public bool CanPauseOrResumeWorker => WorkerState is FaWorkerState.Running or FaWorkerState.Paused or FaWorkerState.NeedsVerification;
	public bool CanSkipWorkerItem => WorkerState is FaWorkerState.Running or FaWorkerState.Paused or FaWorkerState.NeedsVerification;
	public bool CanResumeFromDiagnostic => WorkerState is FaWorkerState.Paused or FaWorkerState.NeedsVerification;
	public bool CanCancelWorker => WorkerState is FaWorkerState.Running or FaWorkerState.Paused or FaWorkerState.NeedsVerification;
	public bool CanClearQueue => QueueItems.Any(x => x.State is FaQueueItemState.Completed or FaQueueItemState.Skipped or FaQueueItemState.Cancelled or FaQueueItemState.Failed);

	public string WorkerSummaryText {
		get => GetProperty(() => WorkerSummaryText);
		private set => SetProperty(() => WorkerSummaryText, value);
	}

	public double WorkerProgressValue {
		get => GetProperty(() => WorkerProgressValue);
		private set => SetProperty(() => WorkerProgressValue, value);
	}

	public double WorkerProgressMaximum {
		get => GetProperty(() => WorkerProgressMaximum);
		private set => SetProperty(() => WorkerProgressMaximum, value);
	}

	public string StatusBarText {
		get => GetProperty(() => StatusBarText);
		private set => SetProperty(() => StatusBarText, value);
	}

	public string SectionLabelText {
		get => GetProperty(() => SectionLabelText);
		private set => SetProperty(() => SectionLabelText, value);
	}

	public bool CanScrapeCurrentSection => ActiveTab?.CanScrapeCurrentSection == true;
	public bool HasPageItems => PageTotalCount > 0;
	public bool IsActiveTabSubmissionPage => ActiveTab?.IsSubmissionPage == true;

	public string WebViewErrorMessage {
		get => GetProperty(() => WebViewErrorMessage);
		private set {
			if (SetProperty(() => WebViewErrorMessage, value)) {
				RaisePropertyChanged(() => HasWebViewError);
			}
		}
	}

	public bool HasWebViewError => !string.IsNullOrWhiteSpace(WebViewErrorMessage);

	public void SetWebViewError(string? message) => WebViewErrorMessage = message ?? string.Empty;

	public void NotifyActiveTabUrlChanged() {
		RaisePropertyChanged(() => CanScrapeCurrentSection);
		RaisePropertyChanged(() => IsActiveTabSubmissionPage);
	}

	public void NotifyTabNavigationStarting(FaTabViewModel tab) {
		tab.ParsedPageLinks = [];
		UpdateTabPageStats(tab);
		if (ReferenceEquals(tab, ActiveTab)) {
			UpdatePageStatsFromActiveTab();
		}
	}

	public FurAffinityMainViewModel(
		IFaSettingsService settingsService,
		IFaProfileService profileService,
		IFaDownloadIndexService indexService,
		IFaWebViewEnvironmentService environmentService,
		IThemeManager themeManager,
		ISiteModuleNavigation? moduleNavigation = null) {
		this.settingsService = settingsService;
		this.profileService = profileService;
		this.indexService = indexService;
		this.environmentService = environmentService;
		this.themeManager = themeManager;
		this.moduleNavigation = moduleNavigation;
		dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

		QueueService = new FaDownloadQueueService(settingsService, indexService, dispatcher);
		QueueService.StateChanged += OnQueueStateChanged;
		QueueService.SubmissionSaved += OnSubmissionSaved;
		QueueItems.CollectionChanged += OnQueueItemsCollectionChanged;

		indexService.IndexChanged += OnIndexChanged;
		settingsService.SettingsChanged += OnSettingsChanged;
		themeManager.ThemeChanged += OnThemeChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);

		LoadPreferencesAndSession();
		RefreshIndexInfo();
		RefreshWorkerStatusUi();
	}

	private void LoadPreferencesAndSession() {
		FaSettingsModel s = settingsService.Model;
		IncludeScrapsOnFullScrape = s.IncludeScrapsOnFullScrape;
		FollowNextPages = s.FollowNextPages;
		SkipIndexedSubmissions = s.SkipIndexedSubmissions;
		ItemDelayMs = s.ItemDelayMs;

		FaProfileModel profile = profileService.Model;
		IsQueuePanelExpanded = profile.IsQueuePanelExpanded;

		if (profile.Tabs.Count > 0) {
			foreach (FaTabSessionState saved in profile.Tabs) {
				Tabs.Add(new FaTabViewModel(saved.Url, saved.Title));
			}
			int idx = Math.Clamp(profile.SelectedTabIndex, 0, Tabs.Count - 1);
			ActiveTab = Tabs[idx];
		} else {
			FaTabViewModel home = new(FaTabViewModel.DefaultHomeUrl, "FurAffinity");
			Tabs.Add(home);
			ActiveTab = home;
		}
	}

	public IDisposable SuspendAirspace() {
		airspaceSuspendCount++;
		RaisePropertyChanged(() => IsWebViewAirspaceSuspended);
		return new AirspaceToken(this);
	}

	private void ResumeAirspace() {
		airspaceSuspendCount = Math.Max(0, airspaceSuspendCount - 1);
		RaisePropertyChanged(() => IsWebViewAirspaceSuspended);
	}

	public void OpenOrSelectTab(string url, string title = "FurAffinity", bool select = true) {
		string normalized = NormalizeUrl(url);
		if (string.IsNullOrWhiteSpace(normalized)) {
			normalized = FaTabViewModel.DefaultHomeUrl;
		}
		FaTabViewModel tab = new(normalized, string.IsNullOrWhiteSpace(title) ? "FurAffinity" : title);
		Tabs.Add(tab);
		if (select) {
			ActiveTab = tab;
		}
		SaveSessionDeferred();
	}

	public void CloseTab(FaTabViewModel? tab) {
		if (tab == null) {
			return;
		}
		int idx = Tabs.IndexOf(tab);
		if (idx < 0) {
			return;
		}

		if (Tabs.Count <= 1) {
			tab.Url = FaTabViewModel.DefaultHomeUrl;
			tab.Title = "FurAffinity";
			AddressText = tab.Url;
			NavigateActiveRequested?.Invoke(this, tab);
			SaveSessionDeferred();
			return;
		}

		bool wasActive = ReferenceEquals(ActiveTab, tab);
		Tabs.RemoveAt(idx);
		if (wasActive) {
			int nextIdx = Math.Clamp(idx, 0, Tabs.Count - 1);
			ActiveTab = Tabs[nextIdx];
		}
		SaveSessionDeferred();
	}

	public void SetLightboxOpen(bool isOpen) => IsLightboxOpen = isOpen;

	public void HandleWebMessage(FaTabViewModel tab, FaWebMessageDto msg) {
		if (msg == null || string.IsNullOrWhiteSpace(msg.Type)) {
			return;
		}

		string artist = !string.IsNullOrWhiteSpace(msg.Artist) ? msg.Artist : tab.SectionInfo.Artist;
		string section = tab.SectionInfo.SectionFolderName;

		if (string.Equals(msg.Type, "preview", StringComparison.OrdinalIgnoreCase)) {
			LightboxOpenRequested?.Invoke(this, new FaLightboxRequest {
				SubmissionId = msg.SubmissionId,
				PageUrl = msg.PageUrl,
				Artist = artist,
				SectionFolderName = section,
				Title = msg.Title,
				PreviewUrl = msg.ThumbUrl,
			});
		} else if (string.Equals(msg.Type, "enqueue", StringComparison.OrdinalIgnoreCase)) {
			FaPageLinkDto link = new() {
				SubmissionId = msg.SubmissionId,
				Url = msg.PageUrl,
				Title = msg.Title,
				ThumbUrl = msg.ThumbUrl,
			};
			QueueService.EnqueueItems([link], new FaParsedSectionInfo(tab.SectionInfo.Kind, artist, section, tab.SectionInfo.FolderId, tab.SectionInfo.PageNumber));
		}
	}

	public void ApplyPageParseResult(FaTabViewModel tab, FaPageParseResult? result) {
		if (result == null) {
			return;
		}

		tab.IsVerificationPage = result.IsVerificationPage;
		if (!string.IsNullOrWhiteSpace(result.CurrentUser)) {
			CurrentUserName = result.CurrentUser;
		}
		tab.ParsedPageLinks = result.List ?? [];
		UpdateTabPageStats(tab);
		if (ReferenceEquals(tab, ActiveTab)) {
			UpdatePageStatsFromActiveTab();
		}
	}

	public void SaveSessionSnapshot() {
		FaProfileModel model = profileService.Model;
		model.IsQueuePanelExpanded = IsQueuePanelExpanded;
		model.SelectedTabIndex = ActiveTab != null ? Math.Max(0, Tabs.IndexOf(ActiveTab)) : 0;
		model.Tabs = [.. Tabs.Select(t => new FaTabSessionState {
			Url = t.Url,
			Title = t.Title,
		})];
	}

	public void SaveSessionDeferred() {
		SaveSessionSnapshot();
		profileService.ScheduleSave();
	}

	public void FlushSessionSnapshot() {
		SaveSessionSnapshot();
		profileService.FlushSave();
	}

	public void RequestClearBrowserCache() => ClearBrowserCacheRequested?.Invoke(this, EventArgs.Empty);

	public ICommand NewTabCommand => field ??= new DelegateCommand(() => OpenOrSelectTab(FaTabViewModel.DefaultHomeUrl, "FurAffinity"));
	public ICommand CloseTabCommand => field ??= new DelegateCommand<FaTabViewModel>(CloseTab);
	public ICommand SelectTabCommand => field ??= new DelegateCommand<FaTabViewModel>(tab => {
		if (tab != null) {
			ActiveTab = tab;
		}
	});

	public ICommand NavigateCommand => field ??= new DelegateCommand(() => {
		if (ActiveTab == null) {
			return;
		}
		string url = NormalizeUrl(AddressText);
		if (string.IsNullOrWhiteSpace(url)) {
			return;
		}
		ActiveTab.Url = url;
		AddressText = url;
		NavigateActiveRequested?.Invoke(this, ActiveTab);
		SaveSessionDeferred();
	});

	public ICommand GoBackCommand => field ??= new DelegateCommand(() => ActionRequested?.Invoke(this, "Back"));
	public ICommand GoForwardCommand => field ??= new DelegateCommand(() => ActionRequested?.Invoke(this, "Forward"));
	public ICommand ReloadCommand => field ??= new DelegateCommand(() => ActionRequested?.Invoke(this, "Reload"));

	public ICommand GoHomeCommand => field ??= new DelegateCommand(() => NavigatePreset("https://www.furaffinity.net/"));
	public ICommand GoBrowseCommand => field ??= new DelegateCommand(() => NavigatePreset("https://www.furaffinity.net/browse/"));
	public ICommand GoMyGalleryCommand => field ??= new DelegateCommand(() => {
		string url = IsLoggedIn
			? $"https://www.furaffinity.net/gallery/{Uri.EscapeDataString(CurrentUserName)}/"
			: "https://www.furaffinity.net/login/";
		NavigatePreset(url);
	});

	public ICommand ScrapeSectionCommand => field ??= new DelegateCommand(() => {
		OptsPopupCloseRequested?.Invoke(this, EventArgs.Empty);
		if (ActiveTab == null) {
			return;
		}
		if (ActiveTab.CanScrapeCurrentSection) {
			QueueService.EnqueueSection(ActiveTab.Url, IncludeScrapsOnFullScrape, FollowNextPages);
			IsQueuePanelExpanded = true;
		} else {
			ScrapeCurrentPageOnly();
		}
	});

	public ICommand ScrapePageOnlyCommand => field ??= new DelegateCommand(ScrapeCurrentPageOnly);

	private void ScrapeCurrentPageOnly() {
		OptsPopupCloseRequested?.Invoke(this, EventArgs.Empty);
		if (ActiveTab == null || ActiveTab.ParsedPageLinks.Count == 0) {
			return;
		}
		List<FaPageLinkDto> targets = SkipIndexedSubmissions
			? [.. ActiveTab.ParsedPageLinks.Where(x => !indexService.IsDownloaded(x.SubmissionId))]
			: [.. ActiveTab.ParsedPageLinks];
		if (targets.Count == 0) {
			return;
		}
		QueueService.EnqueueItems(targets, ActiveTab.SectionInfo);
		IsQueuePanelExpanded = true;
	}

	public ICommand ToggleQueuePanelCommand => field ??= new DelegateCommand(() => IsQueuePanelExpanded = !IsQueuePanelExpanded);

	public ICommand OpenDownloadFolderCommand => field ??= new DelegateCommand(() => {
		string folder = settingsService.GetEffectiveDownloadFolder();
		try {
			Directory.CreateDirectory(folder);
			_ = Process.Start(new ProcessStartInfo {
				FileName = folder,
				UseShellExecute = true,
			});
		} catch {
		}
	});

	public ICommand PauseOrResumeWorkerCommand => field ??= new DelegateCommand(() => {
		if (QueueService.WorkerState is FaWorkerState.Paused or FaWorkerState.NeedsVerification) {
			QueueService.Resume();
		} else if (QueueService.WorkerState == FaWorkerState.Running) {
			QueueService.Pause();
		}
	});

	public ICommand SkipWorkerItemCommand => field ??= new DelegateCommand(() => QueueService.SkipCurrent());
	public ICommand CancelWorkerCommand => field ??= new DelegateCommand(() => QueueService.CancelAll());
	public ICommand ClearQueueCommand => field ??= new DelegateCommand(() => QueueService.ClearCompletedAndSkipped());

	public ICommand OpenWorkerDiagnosticCommand => field ??= new DelegateCommand(() => IsWorkerDiagnosticOpen = true);
	public ICommand ToggleWorkerDiagnosticCommand => field ??= new DelegateCommand(() => IsWorkerDiagnosticOpen = !IsWorkerDiagnosticOpen);
	public ICommand CloseWorkerDiagnosticCommand => field ??= new DelegateCommand(() => IsWorkerDiagnosticOpen = false);

	public ICommand ResumeFromDiagnosticCommand => field ??= new DelegateCommand(() => {
		IsWorkerDiagnosticOpen = false;
		QueueService.Resume();
	});

	public ICommand OpenFaSettingsCommand => field ??= new DelegateCommand(() => SettingsDialogRequested?.Invoke(this, EventArgs.Empty));
	public ICommand OpenAppSettingsCommand => field ??= new DelegateCommand(() => AppSettingsDialogRequested?.Invoke(this, EventArgs.Empty));
	public ICommand SwitchThemeCommand => field ??= new DelegateCommand(() => themeManager.ToggleTheme());
	public ICommand DismissWebViewErrorCommand => field ??= new DelegateCommand(() => WebViewErrorMessage = string.Empty);

	public ICommand PreviewActiveSubmissionCommand => field ??= new DelegateCommand(() => {
		if (ActiveTab is not { IsSubmissionPage: true } tab) {
			return;
		}
		LightboxOpenRequested?.Invoke(this, new FaLightboxRequest {
			SubmissionId = tab.SubmissionId,
			PageUrl = tab.Url,
			Artist = tab.SectionInfo.Artist,
			SectionFolderName = tab.SectionInfo.SectionFolderName,
			Title = CleanSubmissionTitle(tab.Title),
		});
	});

	internal static string CleanSubmissionTitle(string? title) {
		if (string.IsNullOrWhiteSpace(title)) {
			return string.Empty;
		}
		string trimmed = title.Trim();
		const string suffix = " -- Fur Affinity [dot] net";
		if (trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) {
			trimmed = trimmed[..^suffix.Length].Trim();
		}
		return trimmed;
	}

	public ICommand RevealQueueItemCommand => field ??= new DelegateCommand<FaQueueItem>(item => {
		if (item == null) {
			return;
		}
		string? path = !string.IsNullOrWhiteSpace(item.SavedFilePath)
			? item.SavedFilePath
			: indexService.TryResolveExistingFilePath(item.SubmissionId);
		if (!string.IsNullOrWhiteSpace(path)) {
			_ = ExplorerFileHelper.TryRevealInExplorer(path);
		}
	});

	public ICommand OpenQueueItemPostCommand => field ??= new DelegateCommand<FaQueueItem>(item => {
		if (item != null && !string.IsNullOrWhiteSpace(item.PageUrl)) {
			OpenOrSelectTab(item.PageUrl, string.IsNullOrWhiteSpace(item.Title) ? item.SubmissionId : item.Title);
		}
	});

	public ICommand PreviewQueueItemCommand => field ??= new DelegateCommand<FaQueueItem>(item => {
		if (item == null) {
			return;
		}
		LightboxOpenRequested?.Invoke(this, new FaLightboxRequest {
			SubmissionId = item.SubmissionId,
			PageUrl = item.PageUrl,
			Artist = item.Artist,
			SectionFolderName = item.SectionFolderName,
			Title = item.Title,
		});
	});

	public ICommand SwitchSiteModuleCommand => field ??= new DelegateCommand<string>(moduleId => {
		SitePopupCloseRequested?.Invoke(this, EventArgs.Empty);
		if (string.IsNullOrWhiteSpace(moduleId) || string.Equals(moduleId, SiteModuleIds.FurAffinity, StringComparison.OrdinalIgnoreCase)) {
			return;
		}
		moduleNavigation?.ShowModule(moduleId);
	});

	private void NavigatePreset(string url) {
		if (ActiveTab == null) {
			OpenOrSelectTab(url, "FurAffinity");
			return;
		}
		ActiveTab.Url = url;
		AddressText = url;
		NavigateActiveRequested?.Invoke(this, ActiveTab);
		SaveSessionDeferred();
	}

	private void UpdateTabPageStats(FaTabViewModel tab) {
		int total = tab.ParsedPageLinks.Count;
		int saved = tab.ParsedPageLinks.Count(x => indexService.IsDownloaded(x.SubmissionId));
		tab.PageTotalCount = total;
		tab.PageDownloadedCount = saved;
		tab.PagePendingCount = Math.Max(0, total - saved);
	}

	private void UpdatePageStatsFromActiveTab() {
		if (ActiveTab == null) {
			PageTotalCount = 0;
			PageDownloadedCount = 0;
			PagePendingCount = 0;
			SectionLabelText = string.Empty;
			RaisePropertyChanged(() => CanScrapeCurrentSection);
			RaisePropertyChanged(() => HasPageItems);
			return;
		}

		UpdateTabPageStats(ActiveTab);
		PageTotalCount = ActiveTab.PageTotalCount;
		PageDownloadedCount = ActiveTab.PageDownloadedCount;
		PagePendingCount = ActiveTab.PagePendingCount;
		SectionLabelText = ActiveTab.SectionInfo.Kind == FaSectionKind.Unknown
			? string.Empty
			: $"{ActiveTab.SectionInfo.Artist}\\{ActiveTab.SectionInfo.SectionFolderName}";
		RaisePropertyChanged(() => CanScrapeCurrentSection);
		RaisePropertyChanged(() => HasPageItems);
		RaisePropertyChanged(() => IsActiveTabSubmissionPage);
	}

	private void RefreshIndexInfo() {
		IndexedCount = indexService.IndexedCount;
		IndexFilePath = indexService.CurrentIndexFilePath;
	}

	private void RefreshWorkerStatusUi() {
		LocalizationService loc = LocalizationService.Instance;
		WorkerState = QueueService.WorkerState;
		WorkerProgressMaximum = Math.Max(1, QueueService.TotalQueuedCount);
		WorkerProgressValue = QueueService.CompletedOrDoneCount;
		WorkerSummaryText = string.IsNullOrWhiteSpace(QueueService.CurrentJobSummary)
			? loc.GetString(LocKeys.FurAffinity_Worker_Idle)
			: QueueService.CurrentJobSummary;

		StatusBarText = QueueService.WorkerState switch {
			FaWorkerState.Running => $"{loc.GetString(LocKeys.FurAffinity_Status_Running)} · {QueueService.CurrentJobSummary}",
			FaWorkerState.Paused => loc.GetString(LocKeys.FurAffinity_Status_Paused),
			FaWorkerState.NeedsVerification => loc.GetString(LocKeys.FurAffinity_Status_NeedsVerification),
			FaWorkerState.Error => $"{loc.GetString(LocKeys.FurAffinity_Status_Error)}: {QueueService.CurrentJobSummary}",
			_ => loc.GetString(LocKeys.FurAffinity_Status_Idle),
		};
		RaisePropertyChanged(() => CanPauseOrResumeWorker);
		RaisePropertyChanged(() => CanSkipWorkerItem);
		RaisePropertyChanged(() => CanResumeFromDiagnostic);
		RaisePropertyChanged(() => CanCancelWorker);
		RaisePropertyChanged(() => CanClearQueue);
		RaisePropertyChanged(() => IsWorkerIdle);
		RaisePropertyChanged(() => IsQueueEmpty);
		RaisePropertyChanged(() => IndexedSummaryText);
	}

	private void OnQueueItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		RaisePropertyChanged(() => CanClearQueue);
		RaisePropertyChanged(() => IsWorkerIdle);
		RaisePropertyChanged(() => IsQueueEmpty);
	}

	private void OnQueueStateChanged(object? sender, EventArgs e) => RunOnUi(RefreshWorkerStatusUi);

	private void OnSubmissionSaved(object? sender, string submissionId) {
		RunOnUi(() => {
			RefreshIndexInfo();
			UpdatePageStatsFromActiveTab();
			DownloadedBadgesSyncRequested?.Invoke(this, EventArgs.Empty);
		});
	}

	private void OnIndexChanged(object? sender, EventArgs e) {
		RunOnUi(() => {
			RefreshIndexInfo();
			UpdatePageStatsFromActiveTab();
			DownloadedBadgesSyncRequested?.Invoke(this, EventArgs.Empty);
		});
	}

	private void OnSettingsChanged(object? sender, EventArgs e) {
		RunOnUi(() => {
			FaSettingsModel s = settingsService.Model;
			IncludeScrapsOnFullScrape = s.IncludeScrapsOnFullScrape;
			FollowNextPages = s.FollowNextPages;
			SkipIndexedSubmissions = s.SkipIndexedSubmissions;
			ItemDelayMs = s.ItemDelayMs;
			RefreshIndexInfo();
			ThemeSyncRequested?.Invoke(this, EventArgs.Empty);
		});
	}

	private void OnThemeChanged(IThemeManager sender, YiffBrowser.BaseFramework.Events.ThemeChangedEventArgs args) =>
		RunOnUi(() => ThemeSyncRequested?.Invoke(this, EventArgs.Empty));

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) =>
		RunOnUi(RefreshWorkerStatusUi);

	private void RunOnUi(Action action) {
		if (isDisposed) {
			return;
		}
		if (dispatcher.CheckAccess()) {
			action();
		} else {
			_ = dispatcher.BeginInvoke(action, DispatcherPriority.Background);
		}
	}

	internal static string NormalizeUrl(string? raw) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return string.Empty;
		}
		string trimmed = raw.Trim();
		if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
			|| trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
			return trimmed;
		}
		return $"https://{trimmed}";
	}

	public void Dispose() {
		if (isDisposed) {
			return;
		}
		isDisposed = true;
		QueueService.CancelAll();
		QueueItems.CollectionChanged -= OnQueueItemsCollectionChanged;
		QueueService.StateChanged -= OnQueueStateChanged;
		QueueService.SubmissionSaved -= OnSubmissionSaved;
		indexService.IndexChanged -= OnIndexChanged;
		settingsService.SettingsChanged -= OnSettingsChanged;
		themeManager.ThemeChanged -= OnThemeChanged;
	}

	private sealed class AirspaceToken(FurAffinityMainViewModel owner) : IDisposable {
		private FurAffinityMainViewModel? target = owner;

		public void Dispose() {
			FurAffinityMainViewModel? t = Interlocked.Exchange(ref target, null);
			t?.ResumeAirspace();
		}
	}
}
