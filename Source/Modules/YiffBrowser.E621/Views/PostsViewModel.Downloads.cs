using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Utilities.Timers;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	private DispatcherTimerController? libraryQueryDebounceTimer;
	private DispatcherTimerController? libraryIndexRefreshDebounceTimer;
	private CancellationTokenSource? librarySyncCts;
	private IReadOnlyList<DownloadedFileRecord> currentLibraryFilteredRecords = [];
	private List<E621Post> pendingRecycleBinTargets = [];
	private bool backfillBannerDismissed;

	public bool IsDownloadsTab => TabItem?.Kind == PostTabKind.Downloads;

	public bool IsNotSpecialEmptyTab => !IsCollectionTab && !IsDownloadsTab && !IsSubscriptionsTab;

	public bool HasConfiguredDownloadFolder => !string.IsNullOrWhiteSpace(appSettingsService.Model.DownloadFolderPath);

	public int TotalSiteLibraryRecords {
		get => GetProperty(() => TotalSiteLibraryRecords);
		private set {
			if (SetProperty(() => TotalSiteLibraryRecords, value)) {
				RaisePropertyChanged(() => IsEmptyLibraryUnindexed);
				RaisePropertyChanged(() => IsEmptyLibraryFiltered);
			}
		}
	}

	public bool IsEmptyLibraryUnindexed => HasConfiguredDownloadFolder && TotalSiteLibraryRecords == 0;

	public bool IsEmptyLibraryFiltered => HasConfiguredDownloadFolder && TotalSiteLibraryRecords > 0;

	public string LibraryRootPathText => appSettingsService.Model.DownloadFolderPath ?? string.Empty;

	public bool IsLibraryFolderSidebarOpen {
		get => GetProperty(() => IsLibraryFolderSidebarOpen);
		set => SetProperty(() => IsLibraryFolderSidebarOpen, value);
	}

	public bool EffectiveLibrarySidebarVisible => IsDownloadsTab && IsLibraryFolderSidebarOpen && !IsImmersiveFullScreen;

	public string LibrarySearchQuery {
		get => GetProperty(() => LibrarySearchQuery) ?? string.Empty;
		set {
			string next = value ?? string.Empty;
			if (SetProperty(() => LibrarySearchQuery, next)) {
				ScheduleLibraryFilterRefresh(immediate: false);
			}
		}
	}

	public PageMediaFilter LibraryMediaFilter {
		get => GetProperty(() => LibraryMediaFilter);
		set {
			if (SetProperty(() => LibraryMediaFilter, value)) {
				ScheduleLibraryFilterRefresh(immediate: true);
			}
		}
	}

	public LocalLibrarySortMode LibrarySortMode {
		get => GetProperty(() => LibrarySortMode);
		set {
			if (SetProperty(() => LibrarySortMode, value)) {
				ScheduleLibraryFilterRefresh(immediate: true);
			}
		}
	}

	public bool LibraryShowAllSites {
		get => GetProperty(() => LibraryShowAllSites);
		set {
			if (SetProperty(() => LibraryShowAllSites, value)) {
				ScheduleLibraryFilterRefresh(immediate: true);
			}
		}
	}

	public string? SelectedLibraryFolderKey {
		get => GetProperty(() => SelectedLibraryFolderKey);
		private set => SetProperty(() => SelectedLibraryFolderKey, value);
	}

	public ObservableCollection<LocalLibraryFolderFacet> LibraryFolders { get; } = [];

	public string LibrarySummaryText {
		get => GetProperty(() => LibrarySummaryText) ?? string.Empty;
		private set => SetProperty(() => LibrarySummaryText, value);
	}

	public int UnbackfilledMetadataCount {
		get => GetProperty(() => UnbackfilledMetadataCount);
		private set {
			if (SetProperty(() => UnbackfilledMetadataCount, value)) {
				RaisePropertyChanged(() => ShowLibraryBackfillBanner);
				RaisePropertyChanged(() => LibraryBackfillBannerText);
			}
		}
	}

	public bool ShowLibraryBackfillBanner =>
		IsDownloadsTab
		&& !IsImmersiveFullScreen
		&& !IsLibrarySyncing
		&& !backfillBannerDismissed
		&& UnbackfilledMetadataCount > 0;

	public string LibraryBackfillBannerText =>
		LocalizationService.Instance.Format(LocKeys.E621_DownloadsLibrary_BackfillBannerFormat, UnbackfilledMetadataCount);

	public bool IsLibrarySyncing {
		get => GetProperty(() => IsLibrarySyncing);
		private set {
			if (SetProperty(() => IsLibrarySyncing, value)) {
				RaisePropertyChanged(() => IsLibrarySyncIndeterminate);
				RaisePropertyChanged(() => ShowLibraryBackfillBanner);
				scanAndSyncLibraryCommand?.RaiseCanExecuteChanged();
				cancelLibrarySyncCommand?.RaiseCanExecuteChanged();
				pruneMissingLibraryCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public string LibrarySyncStatusText {
		get => GetProperty(() => LibrarySyncStatusText) ?? string.Empty;
		private set => SetProperty(() => LibrarySyncStatusText, value);
	}

	public int LibrarySyncCompleted {
		get => GetProperty(() => LibrarySyncCompleted);
		private set => SetProperty(() => LibrarySyncCompleted, value);
	}

	public int LibrarySyncTotal {
		get => GetProperty(() => LibrarySyncTotal);
		private set {
			if (SetProperty(() => LibrarySyncTotal, value)) {
				RaisePropertyChanged(() => LibrarySyncMaximum);
				RaisePropertyChanged(() => IsLibrarySyncIndeterminate);
			}
		}
	}

	public int LibrarySyncMaximum => Math.Max(1, LibrarySyncTotal);

	public bool IsLibrarySyncIndeterminate => IsLibrarySyncing && LibrarySyncTotal <= 0;

	public bool IsRecycleBinConfirmOpen {
		get => GetProperty(() => IsRecycleBinConfirmOpen);
		set {
			if (SetProperty(() => IsRecycleBinConfirmOpen, value) && !value) {
				pendingRecycleBinTargets.Clear();
			}
		}
	}

	public string RecycleBinConfirmText {
		get => GetProperty(() => RecycleBinConfirmText) ?? string.Empty;
		private set => SetProperty(() => RecycleBinConfirmText, value);
	}

	private void InitializeDownloadsTabDefaults() {
		SetProperty(() => IsLibraryFolderSidebarOpen, true);
		SetProperty(() => LibrarySortMode, LocalLibrarySortMode.DownloadedNewest);
		SetProperty(() => LibraryMediaFilter, PageMediaFilter.All);
	}

	private void DisposeDownloadsTabResources() {
		libraryQueryDebounceTimer?.Dispose();
		libraryQueryDebounceTimer = null;
		libraryIndexRefreshDebounceTimer?.Dispose();
		libraryIndexRefreshDebounceTimer = null;
		if (librarySyncCts is { } cts) {
			librarySyncCts = null;
			cts.Cancel();
			cts.Dispose();
		}
		currentLibraryFilteredRecords = [];
		pendingRecycleBinTargets.Clear();
	}

	private DelegateCommand? toggleLibraryFolderSidebarCommand;
	public IDelegateCommand ToggleLibraryFolderSidebarCommand => toggleLibraryFolderSidebarCommand ??= new(() => {
		IsLibraryFolderSidebarOpen = !IsLibraryFolderSidebarOpen;
		RaisePropertyChanged(() => EffectiveLibrarySidebarVisible);
	});

	private DelegateCommand<LocalLibraryFolderFacet?>? selectLibraryFolderCommand;
	public IDelegateCommand SelectLibraryFolderCommand => selectLibraryFolderCommand ??= new(facet => {
		string? nextKey = facet?.FolderKey;
		if (SelectedLibraryFolderKey == nextKey) {
			return;
		}
		SelectedLibraryFolderKey = nextKey;
		foreach (LocalLibraryFolderFacet f in LibraryFolders) {
			f.IsSelected = f.FolderKey == nextKey;
		}
		ScheduleLibraryFilterRefresh(immediate: true);
	});

	public void SubmitLibrarySearchImmediate() => ScheduleLibraryFilterRefresh(immediate: true);

	private DelegateCommand? clearLibraryFilterCommand;
	public IDelegateCommand ClearLibraryFilterCommand => clearLibraryFilterCommand ??= new(() => {
		SetProperty(() => LibrarySearchQuery, string.Empty);
		SetProperty(() => LibraryMediaFilter, PageMediaFilter.All);
		SelectedLibraryFolderKey = null;
		foreach (LocalLibraryFolderFacet f in LibraryFolders) {
			f.IsSelected = f.IsAll;
		}
		ScheduleLibraryFilterRefresh(immediate: true);
	});

	internal void ApplyLocalLibraryTagFilter(string[] tags) {
		if (!IsDownloadsTab) {
			return;
		}

		string joined = string.Join(" ", (tags ?? []).Where(static t => !string.IsNullOrWhiteSpace(t)));
		SetProperty(() => LibrarySearchQuery, joined);
		QuitPostDetailView();
		ScheduleLibraryFilterRefresh(immediate: true);
	}

	private void ScheduleLibraryFilterRefresh(bool immediate) {
		if (!IsDownloadsTab || disposed) {
			return;
		}

		libraryQueryDebounceTimer?.Dispose();
		libraryQueryDebounceTimer = null;

		void Execute() {
			if (disposed || !IsDownloadsTab) {
				return;
			}
			CurrentPage = 1;
			Refresh(reloadPageCount: false, resetScroll: true);
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (immediate || isHeadlessHost || dispatcher == null) {
			Execute();
			return;
		}

		libraryQueryDebounceTimer = new DispatcherTimerController(
			DispatcherPriority.Normal,
			TimeSpan.FromMilliseconds(180),
			() => {
				libraryQueryDebounceTimer?.Dispose();
				libraryQueryDebounceTimer = null;
				Execute();
			},
			dispatcher);
		libraryQueryDebounceTimer.Start();
	}

	private void ScheduleLibraryIndexChangedRefresh() {
		if (!IsDownloadsTab || disposed) {
			return;
		}

		if (libraryIndexRefreshDebounceTimer != null) {
			return;
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (isHeadlessHost || dispatcher == null) {
			ApplyLiveLibraryIndexUpdate();
			return;
		}

		libraryIndexRefreshDebounceTimer = new DispatcherTimerController(
			DispatcherPriority.Background,
			TimeSpan.FromMilliseconds(260),
			() => {
				libraryIndexRefreshDebounceTimer?.Dispose();
				libraryIndexRefreshDebounceTimer = null;
				if (!disposed && IsDownloadsTab) {
					ApplyLiveLibraryIndexUpdate();
				}
			},
			dispatcher);
		libraryIndexRefreshDebounceTimer.Start();
	}

	private void ApplyLiveLibraryIndexUpdate() {
		if (CurrentPost != null) {
			// User is currently inspecting a post in detail view: do not kick them out of detail view!
			// Just update folder facets / summary counts and refresh CurrentPost tags if backfilled.
			string root = appSettingsService.Model.DownloadFolderPath;
			IReadOnlyList<DownloadedFileRecord> snapshot = DownloadIndexService.GetRecordsSnapshot();
			LocalLibraryQueryResult res = DownloadLibraryScannerService.QueryLibrary(
				snapshot,
				root,
				ModuleType,
				LibraryShowAllSites,
				SelectedLibraryFolderKey,
				LibrarySearchQuery,
				LibraryMediaFilter,
				LibrarySortMode);
			ApplyLibraryQuerySummaryOnUi(res, root);

			if (!string.IsNullOrWhiteSpace(CurrentPost.LocalRecordId)) {
				DownloadedFileRecord? updatedRec = snapshot.FirstOrDefault(r => string.Equals(r.Id, CurrentPost.LocalRecordId, StringComparison.OrdinalIgnoreCase));
				if (updatedRec is { HasMetadataSnapshot: true } && !CurrentPost.HasOfflineMetadata) {
					E621Post rebuilt = DownloadedPostSnapshotMapper.ToLocalE621Post(updatedRec, root);
					string? localUrl = CurrentPost.File?.URL;
					string? localPrev = CurrentPost.Preview?.URL;
					CurrentPost.ApplyRefreshedFrom(rebuilt);
					if (CurrentPost.File != null && !string.IsNullOrWhiteSpace(localUrl)) {
						CurrentPost.File.URL = localUrl;
					}
					if (CurrentPost.Preview != null && !string.IsNullOrWhiteSpace(localPrev)) {
						CurrentPost.Preview.URL = localPrev;
					}
					if (CurrentPost.Sample != null && !string.IsNullOrWhiteSpace(localPrev)) {
						CurrentPost.Sample.URL = localPrev;
					}
					CurrentPost.HasOfflineMetadata = true;
				}
			}
			return;
		}

		Refresh(reloadPageCount: false, resetScroll: false);
	}

	private async Task<E621Post[]> LoadDownloadsLibraryPageAsync(int pageLimit, CancellationToken token) {
		RaisePropertyChanged(() => HasConfiguredDownloadFolder);
		RaisePropertyChanged(() => IsEmptyLibraryUnindexed);
		RaisePropertyChanged(() => IsEmptyLibraryFiltered);
		RaisePropertyChanged(() => LibraryRootPathText);

		string root = appSettingsService.Model.DownloadFolderPath;
		if (string.IsNullOrWhiteSpace(root)) {
			currentLibraryFilteredRecords = [];
			TotalSiteLibraryRecords = 0;
			MaxPage = 1;
			IsMaxPageKnown = true;
			LibraryFolders.Clear();
			LibrarySummaryText = string.Empty;
			UnbackfilledMetadataCount = 0;
			return [];
		}

		DownloadIndexService.EnsureRoot(root);
		bool showAllSites = LibraryShowAllSites;
		string? folderKey = SelectedLibraryFolderKey;
		string query = LibrarySearchQuery;
		PageMediaFilter media = LibraryMediaFilter;
		LocalLibrarySortMode sort = LibrarySortMode;
		ModuleType mod = ModuleType;

		LocalLibraryQueryResult queryResult = await Task.Run(() => {
			token.ThrowIfCancellationRequested();
			IReadOnlyList<DownloadedFileRecord> all = DownloadIndexService.GetRecordsSnapshot();
			return DownloadLibraryScannerService.QueryLibrary(all, root, mod, showAllSites, folderKey, query, media, sort);
		}, token);

		ApplyLibraryQuerySummaryOnUi(queryResult, root);

		int totalFiltered = queryResult.FilteredRecords.Count;
		int maxPage = Math.Max(1, (int)Math.Ceiling(totalFiltered / (double)pageLimit));
		MaxPage = maxPage;
		IsMaxPageKnown = true;
		if (CurrentPage > maxPage) {
			CurrentPage = maxPage;
		}

		return BuildLocalLibraryPostsSlice(queryResult.FilteredRecords, root, CurrentPage, pageLimit);
	}

	private async Task<E621Post[]> FetchDownloadsLibrarySliceAsync(int page, int pageLimit, CancellationToken token) {
		string root = appSettingsService.Model.DownloadFolderPath;
		if (string.IsNullOrWhiteSpace(root) || currentLibraryFilteredRecords.Count == 0) {
			await Task.Yield();
			return [];
		}
		token.ThrowIfCancellationRequested();
		return BuildLocalLibraryPostsSlice(currentLibraryFilteredRecords, root, page, pageLimit);
	}

	private E621Post[] BuildLocalLibraryPostsSlice(
		IReadOnlyList<DownloadedFileRecord> records,
		string root,
		int page,
		int pageLimit) {
		int skip = Math.Max(0, (page - 1) * pageLimit);
		DownloadedFileRecord[] pageRecords = records.Skip(skip).Take(pageLimit).ToArray();
		if (pageRecords.Length == 0) {
			return [];
		}

		List<E621Post> result = new(pageRecords.Length);
		List<DownloadedFileRecord> verifyAndThumbSlice = new(pageRecords.Length);
		foreach (DownloadedFileRecord rec in pageRecords) {
			result.Add(DownloadedPostSnapshotMapper.ToLocalE621Post(rec, root));
			verifyAndThumbSlice.Add(rec);
		}

		// Asynchronously verify current page's files exist on disk and lazily generate any missing .yiffbrowser/thumbs/ JPEGs.
		QueueCurrentPageHealthAndThumbCheck(root, verifyAndThumbSlice);
		return [.. result];
	}

	private void QueueCurrentPageHealthAndThumbCheck(string root, IReadOnlyList<DownloadedFileRecord> pageRecords) {
		if (pageRecords.Count == 0 || string.IsNullOrWhiteSpace(root)) {
			return;
		}

		_ = Task.Run(async () => {
			List<string> missingCompositeIds = [];
			foreach (DownloadedFileRecord rec in pageRecords) {
				if (disposed) {
					return;
				}
				string? fullPath = DownloadIndexService.TryResolveAbsolutePath(rec);
				if (string.IsNullOrWhiteSpace(fullPath) || !System.IO.File.Exists(fullPath)) {
					missingCompositeIds.Add(rec.Id);
					continue;
				}

				if (DownloadThumbnailHelper.TryGetExistingThumbnailPath(root, rec.Site, rec.ItemId) == null) {
					_ = await DownloadThumbnailHelper.EnsureThumbnailAsync(
						root,
						rec.Site,
						rec.ItemId,
						fullPath,
						rec.RemotePreviewUrl).ConfigureAwait(false);
				}
			}

			if (!disposed && missingCompositeIds.Count > 0) {
				_ = DownloadIndexService.RemoveRecords(missingCompositeIds, deleteThumbnails: true);
			}
		});
	}

	private void ApplyLibraryQuerySummaryOnUi(LocalLibraryQueryResult queryResult, string root) {
		currentLibraryFilteredRecords = queryResult.FilteredRecords;
		TotalSiteLibraryRecords = queryResult.TotalSiteRecords;

		// Synchronize folder facets cleanly without resetting scroll when counts update.
		LibraryFolders.Clear();
		foreach (LocalLibraryFolderFacet facet in queryResult.FolderFacets) {
			LibraryFolders.Add(facet);
		}
		LocalLibraryFolderFacet? activeFacet = queryResult.FolderFacets.FirstOrDefault(static f => f.IsSelected);
		SetProperty(() => SelectedLibraryFolderKey, activeFacet?.FolderKey);

		UnbackfilledMetadataCount = queryResult.MissingMetadataCount;

		LocalizationService loc = LocalizationService.Instance;
		string sizeText = NetworkTrafficService.FormatBytes(queryResult.TotalSiteBytes);
		LibrarySummaryText = queryResult.FilteredRecords.Count != queryResult.TotalSiteRecords
			? loc.Format(LocKeys.E621_DownloadsLibrary_SummaryFilteredFormat, queryResult.FilteredRecords.Count, queryResult.TotalSiteRecords, sizeText)
			: loc.Format(LocKeys.E621_DownloadsLibrary_SummaryTotalFormat, queryResult.TotalSiteRecords, sizeText);
	}

	private DelegateCommand? dismissLibraryBackfillBannerCommand;
	public IDelegateCommand DismissLibraryBackfillBannerCommand => dismissLibraryBackfillBannerCommand ??= new(() => {
		backfillBannerDismissed = true;
		RaisePropertyChanged(() => ShowLibraryBackfillBanner);
	});

	private AsyncCommand? scanAndSyncLibraryCommand;
	public IDelegateCommand ScanAndSyncLibraryCommand => scanAndSyncLibraryCommand ??= new(
		ScanAndSyncLibraryAsync,
		() => !IsLibrarySyncing && HasConfiguredDownloadFolder);

	private async Task ScanAndSyncLibraryAsync() {
		if (IsLibrarySyncing) {
			return;
		}

		string root = appSettingsService.Model.DownloadFolderPath;
		if (string.IsNullOrWhiteSpace(root)) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_SetDownloadFolderToast));
			OpenSettings();
			return;
		}

		DownloadIndexService.EnsureRoot(root);
		CancellationTokenSource cts = new();
		librarySyncCts = cts;
		LibrarySyncCompleted = 0;
		LibrarySyncTotal = 0;
		LibrarySyncStatusText = LocalizationService.Instance.GetString(LocKeys.E621_DownloadsLibrary_SyncStepScanning);
		IsLibrarySyncing = true;

		try {
			Progress<LocalLibrarySyncProgress> progress = new(p => {
				if (disposed || !ReferenceEquals(librarySyncCts, cts)) {
					return;
				}
				LibrarySyncStatusText = p.StatusText;
				LibrarySyncTotal = p.TotalSteps;
				LibrarySyncCompleted = p.CompletedSteps;
			});

			LocalLibrarySyncProgress summary = await DownloadLibraryScannerService.ScanAndSyncAsync(
				DownloadIndexService,
				ModuleType,
				progress,
				cts.Token);

			if (!cts.IsCancellationRequested && !disposed) {
				TabItem?.ParentViewModel.ShowToast(summary.StatusText);
				Refresh(reloadPageCount: false, resetScroll: false);
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Log.Warn(ex, "Local library Scan & Sync failed");
		} finally {
			if (ReferenceEquals(librarySyncCts, cts)) {
				librarySyncCts = null;
				IsLibrarySyncing = false;
				LibrarySyncStatusText = string.Empty;
			}
			cts.Dispose();
		}
	}

	private DelegateCommand? cancelLibrarySyncCommand;
	public IDelegateCommand CancelLibrarySyncCommand => cancelLibrarySyncCommand ??= new(() => {
		if (librarySyncCts is { } cts) {
			cts.Cancel();
		}
	}, () => IsLibrarySyncing);

	private AsyncCommand? pruneMissingLibraryCommand;
	public IDelegateCommand PruneMissingLibraryCommand => pruneMissingLibraryCommand ??= new(async () => {
		if (IsLibrarySyncing) {
			return;
		}
		int pruned = await DownloadIndexService.PruneMissingFilesAsync();
		LocalizationService loc = LocalizationService.Instance;
		TabItem?.ParentViewModel.ShowToast(pruned > 0
			? loc.Format(LocKeys.E621_DownloadsLibrary_PrunedToastFormat, pruned)
			: loc.GetString(LocKeys.E621_DownloadsLibrary_NoMissingRecordsToast));
	}, () => !IsLibrarySyncing && HasConfiguredDownloadFolder);

	private DelegateCommand? openDownloadQueueFromLibraryCommand;
	public IDelegateCommand OpenDownloadQueueFromLibraryCommand => openDownloadQueueFromLibraryCommand ??= new(() => {
		TabItem?.ParentViewModel.OpenDownloadCommand.Execute(null);
	});

	private DelegateCommand? openLibraryRootFolderCommand;
	public IDelegateCommand OpenLibraryRootFolderCommand => openLibraryRootFolderCommand ??= new(() => {
		string folder = appSettingsService.Model.DownloadFolderPath;
		if (string.IsNullOrWhiteSpace(folder)) {
			OpenSettings();
			return;
		}
		try {
			if (!Directory.Exists(folder)) {
				Directory.CreateDirectory(folder);
			}
			folder.OpenPathInSystemDefault();
		} catch {
		}
	});

	private List<E621Post> ResolveLocalLibraryActionTargets(object? parameter) {
		if (parameter is PostCardControl card) {
			return ResolveCardActionTargets(card).Where(static p => p.IsLocalLibraryPost && !string.IsNullOrWhiteSpace(p.LocalRecordId)).ToList();
		}
		if (parameter is E621Post post && post.IsLocalLibraryPost && !string.IsNullOrWhiteSpace(post.LocalRecordId)) {
			return [post];
		}
		if (CurrentPost is { IsLocalLibraryPost: true } current && !string.IsNullOrWhiteSpace(current.LocalRecordId)) {
			return [current];
		}
		return SelectedItems.Select(static x => x.Post).Where(static p => p.IsLocalLibraryPost && !string.IsNullOrWhiteSpace(p.LocalRecordId)).DistinctBy(static p => p.LocalRecordId).ToList();
	}

	private DelegateCommand<object?>? removeFromLibraryIndexCommand;
	public IDelegateCommand RemoveFromLibraryIndexCommand => removeFromLibraryIndexCommand ??= new(
		RemoveFromLibraryIndex,
		param => IsDownloadsTab && ResolveLocalLibraryActionTargets(param).Count > 0);

	private void RemoveFromLibraryIndex(object? parameter) {
		List<E621Post> targets = ResolveLocalLibraryActionTargets(parameter);
		if (targets.Count == 0) {
			return;
		}

		AdvanceOrExitDetailBeforeRemovingLocalPosts(targets);
		int removed = DownloadIndexService.RemoveRecords(targets.Select(static p => p.LocalRecordId!), deleteThumbnails: true);
		if (removed > 0) {
			if (IsMultiSelecting && targets.Count > 1) {
				IsMultiSelecting = false;
			}
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_DownloadsLibrary_RemovedFromIndexToastFormat, removed));
			Refresh(reloadPageCount: false, resetScroll: false);
		}
	}

	private DelegateCommand<object?>? promptMoveToRecycleBinCommand;
	public IDelegateCommand PromptMoveToRecycleBinCommand => promptMoveToRecycleBinCommand ??= new(
		PromptMoveToRecycleBin,
		param => IsDownloadsTab && ResolveLocalLibraryActionTargets(param).Count > 0);

	private void PromptMoveToRecycleBin(object? parameter) {
		List<E621Post> targets = ResolveLocalLibraryActionTargets(parameter);
		if (targets.Count == 0) {
			return;
		}

		pendingRecycleBinTargets = targets;
		LocalizationService loc = LocalizationService.Instance;
		if (targets.Count == 1) {
			string fileName = Path.GetFileName(targets[0].LocalFilePath) ?? $"#{targets[0].ID}";
			RecycleBinConfirmText = loc.Format(LocKeys.E621_DownloadsLibrary_RecycleBinConfirmSingleFormat, fileName);
		} else {
			RecycleBinConfirmText = loc.Format(LocKeys.E621_DownloadsLibrary_RecycleBinConfirmMultipleFormat, targets.Count);
		}
		IsRecycleBinConfirmOpen = true;
	}

	private DelegateCommand? cancelMoveToRecycleBinCommand;
	public IDelegateCommand CancelMoveToRecycleBinCommand => cancelMoveToRecycleBinCommand ??= new(() => {
		IsRecycleBinConfirmOpen = false;
	});

	private DelegateCommand? confirmMoveToRecycleBinCommand;
	public IDelegateCommand ConfirmMoveToRecycleBinCommand => confirmMoveToRecycleBinCommand ??= new(ConfirmMoveToRecycleBin);

	private void ConfirmMoveToRecycleBin() {
		List<E621Post> targets = [.. pendingRecycleBinTargets];
		IsRecycleBinConfirmOpen = false;
		if (targets.Count == 0) {
			return;
		}

		// Step away from active detail view first so FlyleafHost releases any open file handle on .webm/.mp4 videos!
		AdvanceOrExitDetailBeforeRemovingLocalPosts(targets);

		string[] filePaths = targets
			.Select(static p => p.LocalFilePath)
			.Where(static p => !string.IsNullOrWhiteSpace(p))
			.Select(static p => p!)
			.ToArray();

		bool ok = RecycleBinHelper.TryMoveFilesToRecycleBin(filePaths, includeMatchingTxtSidecar: true, out int movedCount);
		string[] removedRecordIds = targets
			.Where(static p => string.IsNullOrWhiteSpace(p.LocalFilePath) || !System.IO.File.Exists(p.LocalFilePath))
			.Select(static p => p.LocalRecordId!)
			.ToArray();

		if (removedRecordIds.Length > 0) {
			_ = DownloadIndexService.RemoveRecords(removedRecordIds, deleteThumbnails: true);
		}

		LocalizationService loc = LocalizationService.Instance;
		if (!ok && movedCount == 0) {
			TabItem?.ParentViewModel.ShowToast(loc.GetString(LocKeys.E621_DownloadsLibrary_RecycleBinFailedToast));
			return;
		}

		if (IsMultiSelecting && targets.Count > 1) {
			IsMultiSelecting = false;
		}
		TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_DownloadsLibrary_MovedToRecycleBinToastFormat, Math.Max(movedCount, removedRecordIds.Length)));
		Refresh(reloadPageCount: false, resetScroll: false);
	}

	private void AdvanceOrExitDetailBeforeRemovingLocalPosts(IReadOnlyList<E621Post> removingTargets) {
		if (CurrentPost == null) {
			return;
		}

		HashSet<string> removingKeys = new(
			removingTargets.Select(static p => p.LocalRecordId).Where(static id => !string.IsNullOrWhiteSpace(id))!,
			StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrWhiteSpace(CurrentPost.LocalRecordId) || !removingKeys.Contains(CurrentPost.LocalRecordId)) {
			return;
		}

		IList<E621Post> nav = NavigationPosts;
		E621Post? nextCandidate = null;
		int curIdx = -1;
		for (int i = 0; i < nav.Count; i++) {
			if (string.Equals(nav[i].LocalRecordId, CurrentPost.LocalRecordId, StringComparison.OrdinalIgnoreCase)) {
				curIdx = i;
				break;
			}
		}

		if (curIdx >= 0) {
			for (int i = curIdx + 1; i < nav.Count; i++) {
				if (nav[i].LocalRecordId != null && !removingKeys.Contains(nav[i].LocalRecordId!)) {
					nextCandidate = nav[i];
					break;
				}
			}
			if (nextCandidate == null) {
				for (int i = curIdx - 1; i >= 0; i--) {
					if (nav[i].LocalRecordId != null && !removingKeys.Contains(nav[i].LocalRecordId!)) {
						nextCandidate = nav[i];
						break;
					}
				}
			}
		}

		if (nextCandidate != null) {
			ViewPostDetailDirect(nextCandidate);
		} else {
			QuitPostDetailView();
		}
	}

	private void RefreshDownloadsLibraryLocalization() {
		if (!IsDownloadsTab) {
			return;
		}
		RaisePropertyChanged(() => LibraryBackfillBannerText);
		if (HasConfiguredDownloadFolder) {
			Refresh(reloadPageCount: false, resetScroll: false);
		}
	}
}
