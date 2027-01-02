using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common.WPF.Utilities.Timers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal enum SubscriptionSidebarEntryKind {
	AllTimeline = 0,
	GroupHeader = 1,
	Item = 2,
}

internal sealed class SubscriptionSidebarEntry : BindableBase {
	public SubscriptionSidebarEntryKind Kind { get; init; }
	public string? GroupName { get; init; }
	public string? SubscriptionId { get; init; }
	public SubscriptionItemState? ItemState { get; init; }

	public string DisplayTitle { get; init; } = string.Empty;
	public int UnseenCount { get; init; }
	public int MemberCount { get; init; }
	public bool IsGroupCollapsed { get; init; }
	public bool IsIndentedInGroup { get; init; }
	public bool IsAutoDownload { get; init; }
	public bool IsNotify { get; init; }
	public bool IsPaused { get; init; }
	public bool IsPoolMissing { get; init; }
	public bool IsPool { get; init; }

	public bool IsAllTimeline => Kind == SubscriptionSidebarEntryKind.AllTimeline;
	public bool IsGroupHeader => Kind == SubscriptionSidebarEntryKind.GroupHeader;
	public bool IsCollapsibleGroupHeader => IsGroupHeader && !string.IsNullOrEmpty(GroupName);
	public bool IsItem => Kind == SubscriptionSidebarEntryKind.Item;
	public bool HasUnseen => UnseenCount > 0;

	public Thickness RowMargin => IsIndentedInGroup ? new Thickness(14, 1, 0, 1) : new Thickness(0, 1, 0, 1);

	public IconNameEnum ChevronIcon => IsGroupCollapsed ? IconNameEnum.ChevronRight_Regular : IconNameEnum.ChevronDown_Regular;

	public IconNameEnum LeadingIcon => Kind switch {
		SubscriptionSidebarEntryKind.AllTimeline => IconNameEnum.Star_Regular,
		SubscriptionSidebarEntryKind.GroupHeader => IsGroupCollapsed ? IconNameEnum.Folder_Regular : IconNameEnum.FolderOpen_Regular,
		_ when IsPoolMissing => IconNameEnum.Warning_Regular,
		_ when IsPaused => IconNameEnum.Pause_Regular,
		_ when IsPool => IconNameEnum.Apps_Regular,
		_ => IconNameEnum.Tag_Regular,
	};

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}
}

internal sealed class SubscriptionCardItem : BindableBase, IDisposable {
	private BitmapCacheItem? subscribedCacheItem;
	private readonly Dispatcher? uiDispatcher;

	public SubscriptionCardItem(string? coverUrl, Dispatcher? dispatcher) {
		CoverUrl = coverUrl;
		uiDispatcher = dispatcher;
		BindCoverCache(coverUrl);
	}

	public required SubscriptionItemState State { get; init; }
	public string SubscriptionId => State.Id;
	public string DisplayTitle { get; init; } = string.Empty;
	public string RawQuery { get; init; } = string.Empty;
	public string? GroupName { get; init; }
	public string? CoverUrl { get; }
	public ImageSource? CoverImageSource {
		get => GetProperty(() => CoverImageSource);
		private set {
			if (SetProperty(() => CoverImageSource, value)) {
				RaisePropertyChanged(() => HasCoverImage);
			}
		}
	}
	public bool HasCoverImage => CoverImageSource != null;
	public int UnseenCount { get; init; }
	public bool HasUnseen => UnseenCount > 0;
	public bool IsAutoDownload { get; init; }
	public bool IsNotify { get; init; }
	public bool IsPaused { get; init; }
	public bool IsPoolMissing { get; init; }
	public bool HasGroup => !string.IsNullOrWhiteSpace(GroupName);
	public string StatusMetaText { get; init; } = string.Empty;

	private void BindCoverCache(string? url) {
		if (string.IsNullOrWhiteSpace(url)) {
			return;
		}

		BitmapCacheItem item = BitmapCacheService.Get(url);
		if (item.IsNull) {
			return;
		}

		ImageSource? immediate = TabSwitcherEntry.ExtractStaticBitmap(item);
		if (immediate != null) {
			CoverImageSource = immediate;
			return;
		}

		subscribedCacheItem = item;
		item.Updated += OnCacheItemUpdated;
		if (!item.HasCompleted && !item.HasError) {
			item.Initialize(MediaDownloadPriority.Visible);
		}
	}

	private void OnCacheItemUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		void Apply() {
			if (!ReferenceEquals(subscribedCacheItem, sender)) {
				return;
			}
			sender.Updated -= OnCacheItemUpdated;
			subscribedCacheItem = null;
			CoverImageSource = TabSwitcherEntry.ExtractStaticBitmap(sender);
		}

		if (uiDispatcher == null || uiDispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = uiDispatcher.BeginInvoke(Apply);
		}
	}

	public void Dispose() {
		if (subscribedCacheItem != null) {
			subscribedCacheItem.Updated -= OnCacheItemUpdated;
			subscribedCacheItem = null;
		}
	}
}

internal partial class PostsViewModel {
	private SubscriptionService? subscribedSubscriptionService;
	private SubscriptionSyncService? subscribedSubscriptionSyncService;
	private DispatcherTimerController? subscriptionFilterDebounceTimer;
	private DispatcherTimerController? subscriptionLiveUpdateDebounceTimer;
	private E621Post[] currentSubscriptionTimelinePosts = [];
	private HashSet<int> transientJustVisitedUnseenPostIds = [];

	private string? editingSubscriptionId;
	private string? pendingDeleteSubscriptionId;
	private string? pendingDeleteGroupName;
	private string? renamingGroupOriginalName;

	public bool IsSubscriptionsTab => TabItem?.Kind == PostTabKind.Subscriptions;

	public bool IsSubscriptionsTimelineMode => IsSubscriptionsTab && SubscriptionsMode == SubscriptionsWorkspaceMode.Timeline;

	public bool IsSubscriptionsCardsMode => IsSubscriptionsTab && SubscriptionsMode == SubscriptionsWorkspaceMode.Cards;

	public bool IsStandardGridVisible => !IsSubscriptionsCardsMode;

	public bool ShowPostGridSubToolbar => !IsImmersiveFullScreen
		&& !IsSubscriptionsCardsMode
		&& !IsSubscriptionsEmptyNoItems
		&& !(IsDownloadsTab && !HasConfiguredDownloadFolder);

	public SubscriptionsWorkspaceMode SubscriptionsMode {
		get => GetProperty(() => SubscriptionsMode);
		set {
			if (SetProperty(() => SubscriptionsMode, value)) {
				RaisePropertyChanged(() => IsSubscriptionsTimelineMode);
				RaisePropertyChanged(() => IsSubscriptionsCardsMode);
				RaisePropertyChanged(() => IsStandardGridVisible);
				RaisePropertyChanged(() => ShowPostGridSubToolbar);
				RaisePropertyChanged(() => SubscriptionsFilterPlaceholder);
				RebuildSubscriptionCards();
				if (value == SubscriptionsWorkspaceMode.Timeline) {
					Refresh(reloadPageCount: false, resetScroll: false);
				}
			}
		}
	}

	public bool IsSubscriptionsSidebarOpen {
		get => GetProperty(() => IsSubscriptionsSidebarOpen);
		set {
			if (SetProperty(() => IsSubscriptionsSidebarOpen, value)) {
				RaisePropertyChanged(() => EffectiveSubscriptionsSidebarVisible);
			}
		}
	}

	public bool EffectiveSubscriptionsSidebarVisible => IsSubscriptionsTab && IsSubscriptionsSidebarOpen && !IsImmersiveFullScreen;

	public bool SubscriptionsUnseenOnly {
		get => GetProperty(() => SubscriptionsUnseenOnly);
		set {
			if (SetProperty(() => SubscriptionsUnseenOnly, value)) {
				transientJustVisitedUnseenPostIds.Clear();
				RebuildSubscriptionCards();
				if (IsSubscriptionsTimelineMode) {
					ScheduleSubscriptionsFilterRefresh(immediate: true);
				}
			}
		}
	}

	public string SubscriptionsFilterQuery {
		get => GetProperty(() => SubscriptionsFilterQuery) ?? string.Empty;
		set {
			string next = value ?? string.Empty;
			if (SetProperty(() => SubscriptionsFilterQuery, next)) {
				RebuildSubscriptionCards();
				if (IsSubscriptionsTimelineMode) {
					ScheduleSubscriptionsFilterRefresh(immediate: false);
				}
			}
		}
	}

	public string SubscriptionsFilterPlaceholder => LocalizationService.Instance.GetString(
		IsSubscriptionsCardsMode
			? LocKeys.E621_Subscriptions_FilterCardsPlaceholder
			: LocKeys.E621_Subscriptions_FilterPlaceholder);

	/// <summary>Null when viewing All Timeline or a single item; non-null (empty = Ungrouped, non-empty = GroupName) when viewing a 1-level group.</summary>
	public string? SelectedSubscriptionGroupKey {
		get => GetProperty(() => SelectedSubscriptionGroupKey);
		private set => SetProperty(() => SelectedSubscriptionGroupKey, value);
	}

	/// <summary>Non-null when viewing a single subscription's feed.</summary>
	public string? SelectedSubscriptionItemId {
		get => GetProperty(() => SelectedSubscriptionItemId);
		private set => SetProperty(() => SelectedSubscriptionItemId, value);
	}

	public ObservableCollection<SubscriptionSidebarEntry> SubscriptionSidebarEntries { get; } = [];

	public ObservableCollection<SubscriptionCardItem> SubscriptionCards { get; } = [];

	public ObservableCollection<string> AvailableSubscriptionGroups { get; } = [];

	public int TotalSubscriptionsCount {
		get => GetProperty(() => TotalSubscriptionsCount);
		private set {
			if (SetProperty(() => TotalSubscriptionsCount, value)) {
				RaiseSubscriptionsEmptyStateProperties();
			}
		}
	}

	public int ScopedUnseenCount {
		get => GetProperty(() => ScopedUnseenCount);
		private set {
			if (SetProperty(() => ScopedUnseenCount, value)) {
				RaisePropertyChanged(() => HasScopedUnseenPosts);
				markCurrentScopeReadCommand?.RaiseCanExecuteChanged();
				downloadCurrentScopeUnseenCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public bool HasScopedUnseenPosts => ScopedUnseenCount > 0;

	public string SubscriptionsSummaryText {
		get => GetProperty(() => SubscriptionsSummaryText) ?? string.Empty;
		private set => SetProperty(() => SubscriptionsSummaryText, value);
	}

	public string MarkReadButtonLabel => LocalizationService.Instance.GetString(
		SelectedSubscriptionGroupKey == null && string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
			? LocKeys.E621_Subscriptions_MarkAllRead
			: LocKeys.E621_Subscriptions_MarkRead);

	public bool IsSubscriptionsEmptyNoItems => IsSubscriptionsTab && TotalSubscriptionsCount == 0;

	public bool IsSubscriptionsEmptyUnseenCaughtUp =>
		IsSubscriptionsTab && TotalSubscriptionsCount > 0 && SubscriptionsUnseenOnly && string.IsNullOrWhiteSpace(SubscriptionsFilterQuery);

	public bool IsSubscriptionsEmptyFiltered =>
		IsSubscriptionsTab && TotalSubscriptionsCount > 0 && !string.IsNullOrWhiteSpace(SubscriptionsFilterQuery);

	public bool IsSubscriptionsEmptyUncached =>
		IsSubscriptionsTab && TotalSubscriptionsCount > 0 && !SubscriptionsUnseenOnly && string.IsNullOrWhiteSpace(SubscriptionsFilterQuery);

	public bool IsSubscriptionsCardsEmpty => IsSubscriptionsCardsMode && SubscriptionCards.Count == 0;

	// ---- Sync Strip State ----
	public bool IsSubscriptionsSyncing {
		get => GetProperty(() => IsSubscriptionsSyncing);
		private set {
			if (SetProperty(() => IsSubscriptionsSyncing, value)) {
				RaisePropertyChanged(() => IsSubscriptionsSyncIndeterminate);
				checkSubscriptionsNowCommand?.RaiseCanExecuteChanged();
				cancelSubscriptionsSyncCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int SubscriptionsSyncCompleted {
		get => GetProperty(() => SubscriptionsSyncCompleted);
		private set => SetProperty(() => SubscriptionsSyncCompleted, value);
	}

	public int SubscriptionsSyncTotal {
		get => GetProperty(() => SubscriptionsSyncTotal);
		private set {
			if (SetProperty(() => SubscriptionsSyncTotal, value)) {
				RaisePropertyChanged(() => SubscriptionsSyncMaximum);
				RaisePropertyChanged(() => IsSubscriptionsSyncIndeterminate);
			}
		}
	}

	public int SubscriptionsSyncMaximum => Math.Max(1, SubscriptionsSyncTotal);

	public bool IsSubscriptionsSyncIndeterminate => IsSubscriptionsSyncing && SubscriptionsSyncTotal <= 0;

	public string SubscriptionsSyncStatusText {
		get => GetProperty(() => SubscriptionsSyncStatusText) ?? string.Empty;
		private set => SetProperty(() => SubscriptionsSyncStatusText, value);
	}

	// ---- Inline Add / Edit Subscription Popup ----
	public bool IsSubscriptionEditorOpen {
		get => GetProperty(() => IsSubscriptionEditorOpen);
		set => SetProperty(() => IsSubscriptionEditorOpen, value);
	}

	public string SubscriptionEditorHeader {
		get => GetProperty(() => SubscriptionEditorHeader) ?? string.Empty;
		private set => SetProperty(() => SubscriptionEditorHeader, value);
	}

	public string DraftSubscriptionQuery {
		get => GetProperty(() => DraftSubscriptionQuery) ?? string.Empty;
		set {
			if (SetProperty(() => DraftSubscriptionQuery, value)) {
				saveSubscriptionEditorCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public string DraftSubscriptionTitle {
		get => GetProperty(() => DraftSubscriptionTitle) ?? string.Empty;
		set => SetProperty(() => DraftSubscriptionTitle, value);
	}

	public string DraftSubscriptionGroup {
		get => GetProperty(() => DraftSubscriptionGroup) ?? string.Empty;
		set => SetProperty(() => DraftSubscriptionGroup, value);
	}

	public bool DraftSubscriptionNotify {
		get => GetProperty(() => DraftSubscriptionNotify);
		set => SetProperty(() => DraftSubscriptionNotify, value);
	}

	public bool DraftSubscriptionAutoDownload {
		get => GetProperty(() => DraftSubscriptionAutoDownload);
		set => SetProperty(() => DraftSubscriptionAutoDownload, value);
	}

	public string DraftSubscriptionSubFolder {
		get => GetProperty(() => DraftSubscriptionSubFolder) ?? string.Empty;
		set => SetProperty(() => DraftSubscriptionSubFolder, value);
	}

	public bool DraftSubscriptionIgnoreBlacklist {
		get => GetProperty(() => DraftSubscriptionIgnoreBlacklist);
		set => SetProperty(() => DraftSubscriptionIgnoreBlacklist, value);
	}

	public bool DraftSubscriptionPaused {
		get => GetProperty(() => DraftSubscriptionPaused);
		set => SetProperty(() => DraftSubscriptionPaused, value);
	}

	// ---- Batch Text Editor Popup ----
	public bool IsBatchSubscriptionsPopupOpen {
		get => GetProperty(() => IsBatchSubscriptionsPopupOpen);
		set => SetProperty(() => IsBatchSubscriptionsPopupOpen, value);
	}

	public string BatchSubscriptionsText {
		get => GetProperty(() => BatchSubscriptionsText) ?? string.Empty;
		set => SetProperty(() => BatchSubscriptionsText, value);
	}

	public bool BatchSubscriptionsReplaceMissing {
		get => GetProperty(() => BatchSubscriptionsReplaceMissing);
		set => SetProperty(() => BatchSubscriptionsReplaceMissing, value);
	}

	// ---- Group Create / Rename & Destructive Confirmation Popups ----
	public bool IsGroupNamePopupOpen {
		get => GetProperty(() => IsGroupNamePopupOpen);
		set => SetProperty(() => IsGroupNamePopupOpen, value);
	}

	public string GroupNamePopupTitle {
		get => GetProperty(() => GroupNamePopupTitle) ?? string.Empty;
		private set => SetProperty(() => GroupNamePopupTitle, value);
	}

	public string DraftGroupNameText {
		get => GetProperty(() => DraftGroupNameText) ?? string.Empty;
		set {
			if (SetProperty(() => DraftGroupNameText, value)) {
				confirmGroupNameCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public bool IsSubscriptionDeleteConfirmOpen {
		get => GetProperty(() => IsSubscriptionDeleteConfirmOpen);
		set {
			if (SetProperty(() => IsSubscriptionDeleteConfirmOpen, value) && !value) {
				pendingDeleteSubscriptionId = null;
				pendingDeleteGroupName = null;
			}
		}
	}

	public string SubscriptionDeleteConfirmText {
		get => GetProperty(() => SubscriptionDeleteConfirmText) ?? string.Empty;
		private set => SetProperty(() => SubscriptionDeleteConfirmText, value);
	}

	// ---- Pool Header Subscribe Touchpoint ----
	public bool IsCurrentPoolSubscribed =>
		IsPoolTab && TabItem?.PoolId is int pid and > 0 && SubscriptionService.Get(ModuleType).IsSubscribedPool(pid);

	public IconNameEnum SubscribePoolButtonIcon =>
		IsCurrentPoolSubscribed ? IconNameEnum.Rss_Filled : IconNameEnum.Rss_Regular;

	public string SubscribePoolButtonText => LocalizationService.Instance.GetString(
		IsCurrentPoolSubscribed ? LocKeys.E621_Subscriptions_SubscribedPool : LocKeys.E621_Subscriptions_SubscribePool);

	private DelegateCommand? toggleSubscribeCurrentPoolCommand;
	public IDelegateCommand ToggleSubscribeCurrentPoolCommand => toggleSubscribeCurrentPoolCommand ??= new(
		() => {
			if (!IsPoolTab || TabItem?.PoolId is not (int pid and > 0)) {
				return;
			}
			SubscriptionService svc = SubscriptionService.Get(ModuleType);
			string label = TabItem.Pool?.DisplayName ?? $"pool:{pid}";
			(SubscriptionItemState? created, bool added) = svc.TogglePoolSubscription(pid, TabItem.Pool?.Name);
			TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(
				added ? LocKeys.E621_Subscriptions_SubscribedToastFormat : LocKeys.E621_Subscriptions_UnsubscribedToastFormat,
				label));
			if (added && created != null) {
				_ = SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [created.Id]);
			}
			RaisePoolSubscriptionHeaderProperties();
		},
		() => IsPoolTab && TabItem?.PoolId is > 0);

	private void RaisePoolSubscriptionHeaderProperties() {
		RaisePropertyChanged(() => IsCurrentPoolSubscribed);
		RaisePropertyChanged(() => SubscribePoolButtonIcon);
		RaisePropertyChanged(() => SubscribePoolButtonText);
		toggleSubscribeCurrentPoolCommand?.RaiseCanExecuteChanged();
	}

	private void InitializeSubscriptionsTabDefaults() {
		SetProperty(() => IsSubscriptionsSidebarOpen, true);
		SetProperty(() => SubscriptionsMode, SubscriptionsWorkspaceMode.Timeline);
		SubscribeSubscriptionsServices();
		if (IsSubscriptionsTab) {
			SyncSubscriptionProgressProperties();
			RebuildSubscriptionsSidebarAndSummary();
			RebuildSubscriptionCards();
		}
	}

	private void SubscribeSubscriptionsServices() {
		UnsubscribeSubscriptionsServices();
		if (IoC.Container == null || ModuleType.IsRetired()) {
			return;
		}
		subscribedSubscriptionService = SubscriptionService.Get(ModuleType);
		subscribedSubscriptionSyncService = SubscriptionSyncService.Get(ModuleType);
		subscribedSubscriptionService.Changed += OnSubscriptionServiceDataChanged;
		subscribedSubscriptionSyncService.SyncStateChanged += OnSubscriptionSyncProgressChanged;
	}

	private void UnsubscribeSubscriptionsServices() {
		if (subscribedSubscriptionService != null) {
			subscribedSubscriptionService.Changed -= OnSubscriptionServiceDataChanged;
			subscribedSubscriptionService = null;
		}
		if (subscribedSubscriptionSyncService != null) {
			subscribedSubscriptionSyncService.SyncStateChanged -= OnSubscriptionSyncProgressChanged;
			subscribedSubscriptionSyncService = null;
		}
	}

	private void DisposeSubscriptionsTabResources() {
		UnsubscribeSubscriptionsServices();
		subscriptionFilterDebounceTimer?.Dispose();
		subscriptionFilterDebounceTimer = null;
		subscriptionLiveUpdateDebounceTimer?.Dispose();
		subscriptionLiveUpdateDebounceTimer = null;
		ClearSubscriptionCards();
		currentSubscriptionTimelinePosts = [];
		transientJustVisitedUnseenPostIds.Clear();
	}

	private void ClearSubscriptionCards() {
		foreach (SubscriptionCardItem card in SubscriptionCards) {
			card.Dispose();
		}
		SubscriptionCards.Clear();
	}

	private void OnSubscriptionSyncProgressChanged(object? sender, EventArgs e) {
		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			SyncSubscriptionProgressProperties();
		} else {
			_ = dispatcher.BeginInvoke(SyncSubscriptionProgressProperties);
		}
	}

	private void SyncSubscriptionProgressProperties() {
		if (disposed || subscribedSubscriptionSyncService == null) {
			return;
		}
		IsSubscriptionsSyncing = subscribedSubscriptionSyncService.IsSyncing;
		SubscriptionsSyncCompleted = subscribedSubscriptionSyncService.CompletedSteps;
		SubscriptionsSyncTotal = subscribedSubscriptionSyncService.TotalSteps;
		SubscriptionsSyncStatusText = subscribedSubscriptionSyncService.TotalSteps > 0 && !string.IsNullOrWhiteSpace(subscribedSubscriptionSyncService.StatusText)
			? LocalizationService.Instance.Format(
				LocKeys.E621_Subscriptions_SyncProgressFormat,
				subscribedSubscriptionSyncService.CompletedSteps,
				subscribedSubscriptionSyncService.TotalSteps,
				subscribedSubscriptionSyncService.StatusText)
			: subscribedSubscriptionSyncService.StatusText;
	}

	private void OnSubscriptionServiceDataChanged(object? sender, EventArgs e) {
		void Apply() {
			if (disposed) {
				return;
			}
			RaisePoolSubscriptionHeaderProperties();
			if (!IsSubscriptionsTab) {
				return;
			}
			ScheduleSubscriptionsLiveDataUpdate();
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void ScheduleSubscriptionsLiveDataUpdate() {
		if (!IsSubscriptionsTab || disposed || subscriptionLiveUpdateDebounceTimer != null) {
			return;
		}

		Dispatcher? dispatcher = ResolveUiDispatcher();
		if (isHeadlessHost || dispatcher == null) {
			ApplyLiveSubscriptionsUpdate();
			return;
		}

		subscriptionLiveUpdateDebounceTimer = new DispatcherTimerController(
			DispatcherPriority.Background,
			TimeSpan.FromMilliseconds(180),
			() => {
				subscriptionLiveUpdateDebounceTimer?.Dispose();
				subscriptionLiveUpdateDebounceTimer = null;
				if (!disposed && IsSubscriptionsTab) {
					ApplyLiveSubscriptionsUpdate();
				}
			},
			dispatcher);
		subscriptionLiveUpdateDebounceTimer.Start();
	}

	private void ApplyLiveSubscriptionsUpdate() {
		RebuildSubscriptionsSidebarAndSummary();
		RebuildSubscriptionCards();

		if (CurrentPost != null) {
			// Do not kick user out of open post detail when unseen counts or background checks update;
			// just refresh live NEW flags on existing timeline cards.
			RefreshLiveUnseenFlagsOnCurrentCards();
			return;
		}

		if (IsSubscriptionsTimelineMode) {
			Refresh(reloadPageCount: false, resetScroll: false);
		}
	}

	private void RefreshLiveUnseenFlagsOnCurrentCards() {
		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		HashSet<int> activeUnseen = [];
		foreach (SubscriptionItemState item in svc.GetItemsSnapshot()) {
			foreach (int id in item.UnseenPostIds) {
				activeUnseen.Add(id);
			}
		}

		foreach (PostCardControl card in Items) {
			if (card.Post != null) {
				card.Post.IsSubscriptionUnseen = activeUnseen.Contains(card.Post.ID) || transientJustVisitedUnseenPostIds.Contains(card.Post.ID);
			}
		}
	}

	internal void NotifyPostOpenedForSubscriptions(E621Post? post) {
		if (post == null || post.ID <= 0 || IoC.Container == null) {
			return;
		}

		if (SubscriptionService.Get(ModuleType).MarkPostSeen(post.ID)) {
			transientJustVisitedUnseenPostIds.Remove(post.ID);
			post.IsSubscriptionUnseen = false;
		}
	}

	private void RebuildSubscriptionsSidebarAndSummary() {
		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		IReadOnlyList<SubscriptionItemState> allItems = svc.GetItemsSnapshot();
		IReadOnlyList<SubscriptionGroupState> groups = svc.GetGroupsSnapshot();

		TotalSubscriptionsCount = allItems.Count;

		// Validate current selection still exists.
		if (!string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
			&& !allItems.Any(i => string.Equals(i.Id, SelectedSubscriptionItemId, StringComparison.OrdinalIgnoreCase))) {
			SelectedSubscriptionItemId = null;
		}
		if (!string.IsNullOrEmpty(SelectedSubscriptionGroupKey)
			&& !groups.Any(g => string.Equals(g.Name, SelectedSubscriptionGroupKey, StringComparison.OrdinalIgnoreCase))
			&& !allItems.Any(i => string.Equals(i.GroupName, SelectedSubscriptionGroupKey, StringComparison.OrdinalIgnoreCase))) {
			SelectedSubscriptionGroupKey = null;
		}

		AvailableSubscriptionGroups.Clear();
		foreach (string groupName in groups.Select(static g => g.Name)
			.Concat(allItems.Select(static i => i.GroupName).Where(static g => !string.IsNullOrWhiteSpace(g)).Select(static g => g!))
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy(static g => g, StringComparer.OrdinalIgnoreCase)) {
			AvailableSubscriptionGroups.Add(groupName);
		}

		LocalizationService loc = LocalizationService.Instance;
		int totalUnseen = svc.TotalUnseenCount;
		bool isAllSelected = SelectedSubscriptionGroupKey == null && string.IsNullOrWhiteSpace(SelectedSubscriptionItemId);

		List<SubscriptionSidebarEntry> entries = [
			new SubscriptionSidebarEntry {
				Kind = SubscriptionSidebarEntryKind.AllTimeline,
				DisplayTitle = loc.GetString(LocKeys.E621_Subscriptions_AllTimeline),
				UnseenCount = totalUnseen,
				MemberCount = allItems.Count,
				IsSelected = isAllSelected,
			},
		];

		// Ordered 1-level groups.
		List<SubscriptionGroupState> orderedGroups = [.. groups];
		foreach (SubscriptionItemState item in allItems) {
			if (!string.IsNullOrWhiteSpace(item.GroupName)
				&& !orderedGroups.Any(g => string.Equals(g.Name, item.GroupName, StringComparison.OrdinalIgnoreCase))) {
				orderedGroups.Add(new SubscriptionGroupState { Name = item.GroupName! });
			}
		}

		foreach (SubscriptionGroupState grp in orderedGroups) {
			List<SubscriptionItemState> members = allItems
				.Where(i => string.Equals(i.GroupName, grp.Name, StringComparison.OrdinalIgnoreCase))
				.ToList();
			HashSet<int> groupUnseenIds = [];
			foreach (SubscriptionItemState m in members) {
				foreach (int uid in m.UnseenPostIds) {
					if (uid > 0) {
						groupUnseenIds.Add(uid);
					}
				}
			}

			bool groupSelected = string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
				&& SelectedSubscriptionGroupKey != null
				&& string.Equals(SelectedSubscriptionGroupKey, grp.Name, StringComparison.OrdinalIgnoreCase);

			entries.Add(new SubscriptionSidebarEntry {
				Kind = SubscriptionSidebarEntryKind.GroupHeader,
				GroupName = grp.Name,
				DisplayTitle = grp.Name,
				UnseenCount = groupUnseenIds.Count,
				MemberCount = members.Count,
				IsGroupCollapsed = grp.IsCollapsed,
				IsSelected = groupSelected,
			});

			if (!grp.IsCollapsed) {
				foreach (SubscriptionItemState member in members) {
					entries.Add(CreateItemSidebarEntry(member, indented: true));
				}
			}
		}

		// Ungrouped subscriptions.
		List<SubscriptionItemState> ungrouped = allItems
			.Where(static i => string.IsNullOrWhiteSpace(i.GroupName))
			.ToList();
		if (ungrouped.Count > 0 && orderedGroups.Count > 0) {
			HashSet<int> ungroupedUnseen = [];
			foreach (SubscriptionItemState m in ungrouped) {
				foreach (int uid in m.UnseenPostIds) {
					if (uid > 0) {
						ungroupedUnseen.Add(uid);
					}
				}
			}

			bool ungroupedSelected = string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
				&& SelectedSubscriptionGroupKey is { Length: 0 };

			entries.Add(new SubscriptionSidebarEntry {
				Kind = SubscriptionSidebarEntryKind.GroupHeader,
				GroupName = string.Empty,
				DisplayTitle = loc.GetString(LocKeys.E621_Subscriptions_UngroupedHeader),
				UnseenCount = ungroupedUnseen.Count,
				MemberCount = ungrouped.Count,
				IsGroupCollapsed = false,
				IsSelected = ungroupedSelected,
			});

			foreach (SubscriptionItemState item in ungrouped) {
				entries.Add(CreateItemSidebarEntry(item, indented: true));
			}
		} else {
			foreach (SubscriptionItemState item in ungrouped) {
				entries.Add(CreateItemSidebarEntry(item, indented: false));
			}
		}

		SubscriptionSidebarEntries.Clear();
		foreach (SubscriptionSidebarEntry entry in entries) {
			SubscriptionSidebarEntries.Add(entry);
		}

		// Compute scoped summary & scoped unseen count.
		List<SubscriptionItemState> scopedItems = ResolveScopedItems(allItems);
		HashSet<int> scopedUnseenSet = [];
		foreach (SubscriptionItemState item in scopedItems) {
			foreach (int uid in item.UnseenPostIds) {
				if (uid > 0) {
					scopedUnseenSet.Add(uid);
				}
			}
		}
		ScopedUnseenCount = scopedUnseenSet.Count;
		SubscriptionsSummaryText = loc.Format(LocKeys.E621_Subscriptions_SummaryScopeFormat, scopedItems.Count, ScopedUnseenCount);
		RaisePropertyChanged(() => MarkReadButtonLabel);
		RaiseSubscriptionsEmptyStateProperties();
	}

	private SubscriptionSidebarEntry CreateItemSidebarEntry(SubscriptionItemState item, bool indented) => new() {
		Kind = SubscriptionSidebarEntryKind.Item,
		SubscriptionId = item.Id,
		GroupName = item.GroupName,
		ItemState = item,
		DisplayTitle = SubscriptionService.GetDisplayTitle(item),
		UnseenCount = item.UnseenPostIds.Count,
		IsIndentedInGroup = indented,
		IsAutoDownload = item.AutoDownload,
		IsNotify = item.NotifyOnUpdate,
		IsPaused = item.IsPaused,
		IsPoolMissing = item.IsPoolMissing,
		IsPool = item.PoolId is > 0,
		IsSelected = !string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
			&& string.Equals(SelectedSubscriptionItemId, item.Id, StringComparison.OrdinalIgnoreCase),
	};

	private List<SubscriptionItemState> ResolveScopedItems(IReadOnlyList<SubscriptionItemState> allItems) {
		if (!string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)) {
			return allItems.Where(i => string.Equals(i.Id, SelectedSubscriptionItemId, StringComparison.OrdinalIgnoreCase)).ToList();
		}
		if (SelectedSubscriptionGroupKey != null) {
			return SelectedSubscriptionGroupKey.Length == 0
				? allItems.Where(static i => string.IsNullOrWhiteSpace(i.GroupName)).ToList()
				: allItems.Where(i => string.Equals(i.GroupName, SelectedSubscriptionGroupKey, StringComparison.OrdinalIgnoreCase)).ToList();
		}
		return [.. allItems];
	}

	private void RebuildSubscriptionCards() {
		if (!IsSubscriptionsTab) {
			return;
		}

		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		IReadOnlyList<SubscriptionItemState> allItems = svc.GetItemsSnapshot();
		List<SubscriptionItemState> scoped = ResolveScopedItems(allItems);
		string filter = SubscriptionsFilterQuery.Trim();
		LocalizationService loc = LocalizationService.Instance;
		Dispatcher? dispatcher = ResolveUiDispatcher();

		ClearSubscriptionCards();
		foreach (SubscriptionItemState item in scoped) {
			if (SubscriptionsUnseenOnly && item.UnseenPostIds.Count == 0) {
				continue;
			}

			string title = SubscriptionService.GetDisplayTitle(item);
			if (filter.Length > 0
				&& !title.Contains(filter, StringComparison.OrdinalIgnoreCase)
				&& !item.Tags.Contains(filter, StringComparison.OrdinalIgnoreCase)
				&& (string.IsNullOrWhiteSpace(item.GroupName) || !item.GroupName.Contains(filter, StringComparison.OrdinalIgnoreCase))) {
				continue;
			}

			string? cover = item.CoverThumbnailUrl;
			if (string.IsNullOrWhiteSpace(cover) && item.CachedPosts.Count > 0) {
				cover = item.CachedPosts[0].RemotePreviewUrl ?? item.CachedPosts[0].RemoteSampleUrl ?? item.CachedPosts[0].RemoteFileUrl;
			}

			string meta = item.LastCheckedAt == null
				? loc.GetString(LocKeys.E621_Subscriptions_CardNeverChecked)
				: loc.Format(LocKeys.E621_Subscriptions_CardPostsCachedFormat, item.CachedPosts.Count);

			SubscriptionCards.Add(new SubscriptionCardItem(cover, dispatcher) {
				State = item,
				DisplayTitle = title,
				RawQuery = item.Tags,
				GroupName = item.GroupName,
				UnseenCount = item.UnseenPostIds.Count,
				IsAutoDownload = item.AutoDownload,
				IsNotify = item.NotifyOnUpdate,
				IsPaused = item.IsPaused,
				IsPoolMissing = item.IsPoolMissing,
				StatusMetaText = meta,
			});
		}

		RaisePropertyChanged(() => IsSubscriptionsCardsEmpty);
		RaiseSubscriptionsEmptyStateProperties();
	}

	private void RaiseSubscriptionsEmptyStateProperties() {
		RaisePropertyChanged(() => IsSubscriptionsEmptyNoItems);
		RaisePropertyChanged(() => IsSubscriptionsEmptyUnseenCaughtUp);
		RaisePropertyChanged(() => IsSubscriptionsEmptyFiltered);
		RaisePropertyChanged(() => IsSubscriptionsEmptyUncached);
		RaisePropertyChanged(() => IsSubscriptionsCardsEmpty);
		RaisePropertyChanged(() => ShowPostGridSubToolbar);
	}

	private async Task<E621Post[]> LoadSubscriptionsTimelinePageAsync(int pageLimit, CancellationToken token) {
		token.ThrowIfCancellationRequested();
		RebuildSubscriptionsSidebarAndSummary();
		RebuildSubscriptionCards();

		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		string? grpKey = SelectedSubscriptionGroupKey;
		string? itemId = SelectedSubscriptionItemId;
		bool unseenOnly = SubscriptionsUnseenOnly;
		string filter = SubscriptionsFilterQuery;
		HashSet<int> transientNew = [.. transientJustVisitedUnseenPostIds];

		E621Post[] timeline = await Task.Run(() => {
			token.ThrowIfCancellationRequested();
			E621Post[] posts = svc.BuildTimelinePosts(grpKey, itemId, unseenOnly: false, searchFilter: filter);
			if (transientNew.Count > 0) {
				foreach (E621Post p in posts) {
					if (transientNew.Contains(p.ID)) {
						p.IsSubscriptionUnseen = true;
					}
				}
			}
			return unseenOnly
				? posts.Where(static p => p.IsSubscriptionUnseen).ToArray()
				: posts;
		}, token);

		currentSubscriptionTimelinePosts = timeline;
		int maxPage = Math.Max(1, (int)Math.Ceiling(timeline.Length / (double)pageLimit));
		MaxPage = maxPage;
		IsMaxPageKnown = true;
		if (CurrentPage > maxPage) {
			CurrentPage = maxPage;
		}

		int skip = Math.Max(0, (CurrentPage - 1) * pageLimit);
		return timeline.Skip(skip).Take(pageLimit).ToArray();
	}

	private async Task<E621Post[]> FetchSubscriptionsTimelineSliceAsync(int page, int pageLimit, CancellationToken token) {
		if (currentSubscriptionTimelinePosts.Length == 0) {
			await Task.Yield();
			return [];
		}
		token.ThrowIfCancellationRequested();
		int skip = Math.Max(0, (page - 1) * pageLimit);
		return currentSubscriptionTimelinePosts.Skip(skip).Take(pageLimit).ToArray();
	}

	private void ScheduleSubscriptionsFilterRefresh(bool immediate) {
		if (!IsSubscriptionsTab || disposed) {
			return;
		}

		subscriptionFilterDebounceTimer?.Dispose();
		subscriptionFilterDebounceTimer = null;

		void Execute() {
			if (disposed || !IsSubscriptionsTab) {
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

		subscriptionFilterDebounceTimer = new DispatcherTimerController(
			DispatcherPriority.Normal,
			TimeSpan.FromMilliseconds(180),
			() => {
				subscriptionFilterDebounceTimer?.Dispose();
				subscriptionFilterDebounceTimer = null;
				Execute();
			},
			dispatcher);
		subscriptionFilterDebounceTimer.Start();
	}

	public void SubmitSubscriptionsFilterImmediate() {
		RebuildSubscriptionCards();
		if (IsSubscriptionsTimelineMode) {
			ScheduleSubscriptionsFilterRefresh(immediate: true);
		}
	}

	// ---- Sidebar & Workspace Commands ----

	private DelegateCommand? toggleSubscriptionsSidebarCommand;
	public IDelegateCommand ToggleSubscriptionsSidebarCommand => toggleSubscriptionsSidebarCommand ??= new(() => {
		IsSubscriptionsSidebarOpen = !IsSubscriptionsSidebarOpen;
	});

	private DelegateCommand? switchToTimelineModeCommand;
	public IDelegateCommand SwitchToTimelineModeCommand => switchToTimelineModeCommand ??= new(() => {
		SubscriptionsMode = SubscriptionsWorkspaceMode.Timeline;
	});

	private DelegateCommand? switchToCardsModeCommand;
	public IDelegateCommand SwitchToCardsModeCommand => switchToCardsModeCommand ??= new(() => {
		SubscriptionsMode = SubscriptionsWorkspaceMode.Cards;
	});

	private DelegateCommand? clearSubscriptionsFilterCommand;
	public IDelegateCommand ClearSubscriptionsFilterCommand => clearSubscriptionsFilterCommand ??= new(() => {
		SetProperty(() => SubscriptionsFilterQuery, string.Empty);
		SetProperty(() => SubscriptionsUnseenOnly, false);
		RebuildSubscriptionCards();
		if (IsSubscriptionsTimelineMode) {
			ScheduleSubscriptionsFilterRefresh(immediate: true);
		}
	});

	private DelegateCommand<SubscriptionSidebarEntry?>? selectSubscriptionSidebarEntryCommand;
	public IDelegateCommand SelectSubscriptionSidebarEntryCommand => selectSubscriptionSidebarEntryCommand ??= new(entry => {
		if (entry == null) {
			return;
		}

		transientJustVisitedUnseenPostIds.Clear();

		if (entry.IsAllTimeline) {
			SelectedSubscriptionGroupKey = null;
			SelectedSubscriptionItemId = null;
		} else if (entry.IsGroupHeader) {
			// Per spec: clicking a 1-level group header displays that group's aggregated Timeline while preserving Unseen counts!
			SelectedSubscriptionGroupKey = entry.GroupName ?? string.Empty;
			SelectedSubscriptionItemId = null;
		} else if (entry.IsItem && !string.IsNullOrWhiteSpace(entry.SubscriptionId)) {
			SelectedSubscriptionGroupKey = null;
			SelectedSubscriptionItemId = entry.SubscriptionId;
			if (SubscriptionsMode == SubscriptionsWorkspaceMode.Cards) {
				SetProperty(() => SubscriptionsMode, SubscriptionsWorkspaceMode.Timeline);
				RaisePropertyChanged(() => IsSubscriptionsTimelineMode);
				RaisePropertyChanged(() => IsSubscriptionsCardsMode);
				RaisePropertyChanged(() => IsStandardGridVisible);
				RaisePropertyChanged(() => ShowPostGridSubToolbar);
				RaisePropertyChanged(() => SubscriptionsFilterPlaceholder);
			}

			// Per spec: opening an individual subscription's dedicated feed clears its unseen counter
			// (while preserving transient NEW badges on the cards rendered in this visit).
			SubscriptionItemState? target = SubscriptionService.Get(ModuleType).FindById(entry.SubscriptionId);
			if (target is { UnseenPostIds.Count: > 0 }) {
				foreach (int uid in target.UnseenPostIds) {
					transientJustVisitedUnseenPostIds.Add(uid);
				}
				_ = SubscriptionService.Get(ModuleType).MarkSubscriptionRead(target.Id);
			}
		}

		RebuildSubscriptionsSidebarAndSummary();
		RebuildSubscriptionCards();
		if (IsSubscriptionsTimelineMode) {
			ScheduleSubscriptionsFilterRefresh(immediate: true);
		}
	});

	private DelegateCommand<SubscriptionSidebarEntry?>? toggleSubscriptionGroupCollapseCommand;
	public IDelegateCommand ToggleSubscriptionGroupCollapseCommand => toggleSubscriptionGroupCollapseCommand ??= new(entry => {
		if (entry is { IsGroupHeader: true } && !string.IsNullOrEmpty(entry.GroupName)) {
			SubscriptionService.Get(ModuleType).SetGroupCollapsed(entry.GroupName, !entry.IsGroupCollapsed);
		}
	});

	private DelegateCommand<SubscriptionCardItem?>? openSubscriptionCardFeedCommand;
	public IDelegateCommand OpenSubscriptionCardFeedCommand => openSubscriptionCardFeedCommand ??= new(card => {
		if (card == null) {
			return;
		}
		transientJustVisitedUnseenPostIds.Clear();
		SelectedSubscriptionGroupKey = null;
		SelectedSubscriptionItemId = card.SubscriptionId;

		SubscriptionItemState? target = SubscriptionService.Get(ModuleType).FindById(card.SubscriptionId);
		if (target is { UnseenPostIds.Count: > 0 }) {
			foreach (int uid in target.UnseenPostIds) {
				transientJustVisitedUnseenPostIds.Add(uid);
			}
			_ = SubscriptionService.Get(ModuleType).MarkSubscriptionRead(target.Id);
		}

		SubscriptionsMode = SubscriptionsWorkspaceMode.Timeline;
		RebuildSubscriptionsSidebarAndSummary();
		ScheduleSubscriptionsFilterRefresh(immediate: true);
	});

	private AsyncCommand? checkSubscriptionsNowCommand;
	public IDelegateCommand CheckSubscriptionsNowCommand => checkSubscriptionsNowCommand ??= new(
		async () => {
			_ = await SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: true);
		},
		() => !IsSubscriptionsSyncing);

	private DelegateCommand? cancelSubscriptionsSyncCommand;
	public IDelegateCommand CancelSubscriptionsSyncCommand => cancelSubscriptionsSyncCommand ??= new(
		() => SubscriptionSyncService.Get(ModuleType).CancelActiveSync(),
		() => IsSubscriptionsSyncing);

	private DelegateCommand<object?>? checkSingleSubscriptionNowCommand;
	public IDelegateCommand CheckSingleSubscriptionNowCommand => checkSingleSubscriptionNowCommand ??= new(param => {
		SubscriptionItemState? item = ResolveSubscriptionItemFromParam(param);
		if (item != null) {
			_ = SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: true, targetSubscriptionIds: [item.Id]);
		}
	});

	private DelegateCommand? markCurrentScopeReadCommand;
	public IDelegateCommand MarkCurrentScopeReadCommand => markCurrentScopeReadCommand ??= new(() => {
		transientJustVisitedUnseenPostIds.Clear();
		int cleared = SubscriptionService.Get(ModuleType).MarkScopeRead(SelectedSubscriptionGroupKey, SelectedSubscriptionItemId);
		RefreshLiveUnseenFlagsOnCurrentCards();
		if (cleared > 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Subscriptions_MarkedReadToastFormat, cleared));
		}
	}, () => HasScopedUnseenPosts);

	private DelegateCommand<object?>? markSingleOrGroupReadCommand;
	public IDelegateCommand MarkSingleOrGroupReadCommand => markSingleOrGroupReadCommand ??= new(param => {
		transientJustVisitedUnseenPostIds.Clear();
		int cleared = 0;
		if (param is SubscriptionSidebarEntry { IsGroupHeader: true } grpEntry) {
			cleared = SubscriptionService.Get(ModuleType).MarkScopeRead(grpEntry.GroupName ?? string.Empty, null);
		} else if (ResolveSubscriptionItemFromParam(param) is { } item) {
			cleared = SubscriptionService.Get(ModuleType).MarkScopeRead(null, item.Id);
		}
		RefreshLiveUnseenFlagsOnCurrentCards();
		if (cleared > 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Subscriptions_MarkedReadToastFormat, cleared));
		}
	});

	private DelegateCommand? downloadCurrentScopeUnseenCommand;
	public IDelegateCommand DownloadCurrentScopeUnseenCommand => downloadCurrentScopeUnseenCommand ??= new(() => {
		if (string.IsNullOrWhiteSpace(appSettingsService.Model.DownloadFolderPath)) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_NoDownloadFolderToast));
			OpenSettings();
			return;
		}

		IReadOnlyList<(SubscriptionItemState Subscription, E621Post Post)> unseenPairs =
			SubscriptionService.Get(ModuleType).CollectUnseenPostsForDownload(SelectedSubscriptionGroupKey, SelectedSubscriptionItemId);
		if (unseenPairs.Count == 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_NoUnseenToDownloadToast));
			return;
		}

		int queued = SubscriptionSyncService.Get(ModuleType).EnqueueSubscriptionDownloads(unseenPairs);
		TabItem?.ParentViewModel.ShowToast(queued > 0
			? LocalizationService.Instance.Format(LocKeys.E621_Subscriptions_QueuedUnseenDownloadsToastFormat, queued)
			: LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_NoUnseenToDownloadToast));
	}, () => HasScopedUnseenPosts);

	private DelegateCommand<object?>? openSubscriptionOnlineTabCommand;
	public IDelegateCommand OpenSubscriptionOnlineTabCommand => openSubscriptionOnlineTabCommand ??= new(param => {
		OpenSubscriptionInOnlineTab(ResolveSubscriptionItemFromParam(param), activate: true);
	});

	private DelegateCommand<object?>? openSubscriptionOnlineBackgroundTabCommand;
	public IDelegateCommand OpenSubscriptionOnlineBackgroundTabCommand => openSubscriptionOnlineBackgroundTabCommand ??= new(param => {
		OpenSubscriptionInOnlineTab(ResolveSubscriptionItemFromParam(param), activate: false);
	});

	internal void OpenSubscriptionInOnlineTab(SubscriptionItemState? item, bool activate) {
		if (item == null || TabItem?.ParentViewModel is not { } mainVm) {
			return;
		}
		if (item.PoolId is int pid and > 0) {
			mainVm.OpenPoolTab(pid, activate: activate);
			return;
		}
		string[] tokens = SubscriptionService.GetSearchTokens(item);
		if (tokens.Length == 0) {
			return;
		}
		PostTabItem createdTab = new(mainVm, tokens);
		if (activate) {
			mainVm.Tabs.Add(createdTab);
			mainVm.TabSelectedIndex = mainVm.Tabs.Count - 1;
		} else {
			mainVm.Tabs.Add(createdTab);
			mainVm.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Tabs_OpenedNamedBgToast, createdTab.Title));
		}
	}

	// ---- Add / Edit Subscription Popup Commands ----

	private DelegateCommand? openNewSubscriptionPopupCommand;
	public IDelegateCommand OpenNewSubscriptionPopupCommand => openNewSubscriptionPopupCommand ??= new(() => {
		editingSubscriptionId = null;
		SubscriptionEditorHeader = LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_NewSubscriptionTitle);
		DraftSubscriptionQuery = string.Empty;
		DraftSubscriptionTitle = string.Empty;
		DraftSubscriptionGroup = !string.IsNullOrEmpty(SelectedSubscriptionGroupKey) ? SelectedSubscriptionGroupKey! : string.Empty;
		DraftSubscriptionNotify = false;
		DraftSubscriptionAutoDownload = false;
		DraftSubscriptionSubFolder = string.Empty;
		DraftSubscriptionIgnoreBlacklist = false;
		DraftSubscriptionPaused = false;
		IsSubscriptionEditorOpen = true;
	});

	private DelegateCommand<object?>? openEditSubscriptionPopupCommand;
	public IDelegateCommand OpenEditSubscriptionPopupCommand => openEditSubscriptionPopupCommand ??= new(param => {
		SubscriptionItemState? item = ResolveSubscriptionItemFromParam(param);
		if (item == null) {
			return;
		}
		editingSubscriptionId = item.Id;
		SubscriptionEditorHeader = LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_EditSubscriptionTitle);
		DraftSubscriptionQuery = item.Tags;
		DraftSubscriptionTitle = item.CustomTitle ?? string.Empty;
		DraftSubscriptionGroup = item.GroupName ?? string.Empty;
		DraftSubscriptionNotify = item.NotifyOnUpdate;
		DraftSubscriptionAutoDownload = item.AutoDownload;
		DraftSubscriptionSubFolder = item.CustomSubFolder ?? string.Empty;
		DraftSubscriptionIgnoreBlacklist = item.IgnoreBlacklist;
		DraftSubscriptionPaused = item.IsPaused;
		IsSubscriptionEditorOpen = true;
	});

	private DelegateCommand? saveSubscriptionEditorCommand;
	public IDelegateCommand SaveSubscriptionEditorCommand => saveSubscriptionEditorCommand ??= new(
		() => {
			(string normTags, int? normPool, string key) = SubscriptionService.NormalizeQuery(DraftSubscriptionQuery, null);
			if (key.Length == 0) {
				return;
			}

			bool wasNew = string.IsNullOrWhiteSpace(editingSubscriptionId);
			SubscriptionItemState? saved = SubscriptionService.Get(ModuleType).SubscribeOrUpdate(
				normTags,
				normPool,
				new SubscriptionUpsertOptions(
					CustomTitle: DraftSubscriptionTitle,
					GroupName: DraftSubscriptionGroup,
					NotifyOnUpdate: DraftSubscriptionNotify,
					AutoDownload: DraftSubscriptionAutoDownload,
					CustomSubFolder: DraftSubscriptionSubFolder,
					IgnoreBlacklist: DraftSubscriptionIgnoreBlacklist,
					IsPaused: DraftSubscriptionPaused),
				existingId: editingSubscriptionId);

			IsSubscriptionEditorOpen = false;
			if (saved != null && (wasNew || saved.BaselinePostId <= 0) && !saved.IsPaused) {
				_ = SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [saved.Id]);
			}
		},
		() => SubscriptionService.NormalizeQuery(DraftSubscriptionQuery, null).IdentityKey.Length > 0);

	private DelegateCommand? cancelSubscriptionEditorCommand;
	public IDelegateCommand CancelSubscriptionEditorCommand => cancelSubscriptionEditorCommand ??= new(() => {
		IsSubscriptionEditorOpen = false;
	});

	// ---- Import from Bookmarks & Batch Text Edit ----

	private DelegateCommand? importBookmarksToSubscriptionsCommand;
	public IDelegateCommand ImportBookmarksToSubscriptionsCommand => importBookmarksToSubscriptionsCommand ??= new(() => {
		IAppProfileService profileSvc = IoC.GetService<IAppProfileService>();
		string modName = ModuleType.ToString();
		ModuleBookmarksState? bmState = profileSvc.Model.ModuleBookmarks
			.FirstOrDefault(m => string.Equals(m.Module, modName, StringComparison.OrdinalIgnoreCase));

		int imported = SubscriptionService.Get(ModuleType).ImportFromBookmarks(bmState?.Roots);
		LocalizationService loc = LocalizationService.Instance;
		TabItem?.ParentViewModel.ShowToast(imported > 0
			? loc.Format(LocKeys.E621_Subscriptions_ImportedBookmarksToastFormat, imported)
			: loc.GetString(LocKeys.E621_Subscriptions_ImportedBookmarksNoneToast));

		if (imported > 0) {
			_ = SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: false);
		}
	});

	private DelegateCommand? openBatchSubscriptionsPopupCommand;
	public IDelegateCommand OpenBatchSubscriptionsPopupCommand => openBatchSubscriptionsPopupCommand ??= new(() => {
		BatchSubscriptionsText = SubscriptionService.Get(ModuleType).FormatBatchText();
		BatchSubscriptionsReplaceMissing = false;
		IsBatchSubscriptionsPopupOpen = true;
	});

	private DelegateCommand? saveBatchSubscriptionsCommand;
	public IDelegateCommand SaveBatchSubscriptionsCommand => saveBatchSubscriptionsCommand ??= new(() => {
		SubscriptionBatchImportResult res = SubscriptionService.Get(ModuleType).ApplyBatchText(
			BatchSubscriptionsText,
			BatchSubscriptionsReplaceMissing);
		IsBatchSubscriptionsPopupOpen = false;

		if (res.AddedCount > 0 || res.UpdatedCount > 0 || res.RemovedCount > 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(
				LocKeys.E621_Subscriptions_BatchSavedToastFormat,
				res.AddedCount,
				res.UpdatedCount,
				res.RemovedCount));
		}
		if (res.AddedCount > 0) {
			_ = SubscriptionSyncService.Get(ModuleType).CheckNowAsync(isManualUserTrigger: false);
		}
	});

	private DelegateCommand? cancelBatchSubscriptionsCommand;
	public IDelegateCommand CancelBatchSubscriptionsCommand => cancelBatchSubscriptionsCommand ??= new(() => {
		IsBatchSubscriptionsPopupOpen = false;
	});

	// ---- Group Create / Rename & Delete Confirmation ----

	private DelegateCommand? openCreateGroupPopupCommand;
	public IDelegateCommand OpenCreateGroupPopupCommand => openCreateGroupPopupCommand ??= new(() => {
		renamingGroupOriginalName = null;
		GroupNamePopupTitle = LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_NewGroup);
		DraftGroupNameText = string.Empty;
		IsGroupNamePopupOpen = true;
	});

	private DelegateCommand<SubscriptionSidebarEntry?>? openRenameGroupPopupCommand;
	public IDelegateCommand OpenRenameGroupPopupCommand => openRenameGroupPopupCommand ??= new(entry => {
		if (entry is not { IsGroupHeader: true } || string.IsNullOrEmpty(entry.GroupName)) {
			return;
		}
		renamingGroupOriginalName = entry.GroupName;
		GroupNamePopupTitle = LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_RenameGroupTitle);
		DraftGroupNameText = entry.GroupName;
		IsGroupNamePopupOpen = true;
	});

	private DelegateCommand? confirmGroupNameCommand;
	public IDelegateCommand ConfirmGroupNameCommand => confirmGroupNameCommand ??= new(() => {
		string clean = DraftGroupNameText.Trim();
		if (clean.Length == 0) {
			return;
		}
		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		if (string.IsNullOrEmpty(renamingGroupOriginalName)) {
			_ = svc.EnsureGroup(clean);
		} else {
			if (svc.RenameGroup(renamingGroupOriginalName, clean)
				&& string.Equals(SelectedSubscriptionGroupKey, renamingGroupOriginalName, StringComparison.OrdinalIgnoreCase)) {
				SelectedSubscriptionGroupKey = clean;
			}
		}
		IsGroupNamePopupOpen = false;
	}, () => !string.IsNullOrWhiteSpace(DraftGroupNameText));

	private DelegateCommand? cancelGroupNamePopupCommand;
	public IDelegateCommand CancelGroupNamePopupCommand => cancelGroupNamePopupCommand ??= new(() => {
		IsGroupNamePopupOpen = false;
	});

	private DelegateCommand<SubscriptionSidebarEntry?>? removeGroupKeepItemsCommand;
	public IDelegateCommand RemoveGroupKeepItemsCommand => removeGroupKeepItemsCommand ??= new(entry => {
		if (entry is { IsGroupHeader: true } && !string.IsNullOrEmpty(entry.GroupName)) {
			if (string.Equals(SelectedSubscriptionGroupKey, entry.GroupName, StringComparison.OrdinalIgnoreCase)) {
				SelectedSubscriptionGroupKey = null;
			}
			SubscriptionService.Get(ModuleType).DeleteGroup(entry.GroupName, deleteSubscriptionsInGroup: false);
		}
	});

	private DelegateCommand<SubscriptionSidebarEntry?>? promptDeleteGroupAndItemsCommand;
	public IDelegateCommand PromptDeleteGroupAndItemsCommand => promptDeleteGroupAndItemsCommand ??= new(entry => {
		if (entry is not { IsGroupHeader: true } || string.IsNullOrEmpty(entry.GroupName)) {
			return;
		}
		pendingDeleteSubscriptionId = null;
		pendingDeleteGroupName = entry.GroupName;
		SubscriptionDeleteConfirmText = LocalizationService.Instance.Format(
			LocKeys.E621_Subscriptions_DeleteGroupConfirmFormat,
			entry.GroupName,
			entry.MemberCount);
		IsSubscriptionDeleteConfirmOpen = true;
	});

	private DelegateCommand<object?>? promptDeleteSubscriptionCommand;
	public IDelegateCommand PromptDeleteSubscriptionCommand => promptDeleteSubscriptionCommand ??= new(param => {
		SubscriptionItemState? item = ResolveSubscriptionItemFromParam(param);
		if (item == null) {
			return;
		}
		pendingDeleteGroupName = null;
		pendingDeleteSubscriptionId = item.Id;
		SubscriptionDeleteConfirmText = LocalizationService.Instance.Format(
			LocKeys.E621_Subscriptions_DeleteConfirmFormat,
			SubscriptionService.GetDisplayTitle(item));
		IsSubscriptionDeleteConfirmOpen = true;
	});

	private DelegateCommand? confirmSubscriptionDeleteCommand;
	public IDelegateCommand ConfirmSubscriptionDeleteCommand => confirmSubscriptionDeleteCommand ??= new(() => {
		SubscriptionService svc = SubscriptionService.Get(ModuleType);
		LocalizationService loc = LocalizationService.Instance;

		if (!string.IsNullOrEmpty(pendingDeleteGroupName)) {
			string grp = pendingDeleteGroupName;
			if (string.Equals(SelectedSubscriptionGroupKey, grp, StringComparison.OrdinalIgnoreCase)) {
				SelectedSubscriptionGroupKey = null;
			}
			svc.DeleteGroup(grp, deleteSubscriptionsInGroup: true);
		} else if (!string.IsNullOrWhiteSpace(pendingDeleteSubscriptionId)) {
			SubscriptionItemState? target = svc.FindById(pendingDeleteSubscriptionId);
			string title = target != null ? SubscriptionService.GetDisplayTitle(target) : string.Empty;
			if (string.Equals(SelectedSubscriptionItemId, pendingDeleteSubscriptionId, StringComparison.OrdinalIgnoreCase)) {
				SelectedSubscriptionItemId = null;
			}
			if (svc.RemoveSubscriptions([pendingDeleteSubscriptionId]) > 0 && title.Length > 0) {
				TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_Subscriptions_UnsubscribedToastFormat, title));
			}
		}

		IsSubscriptionDeleteConfirmOpen = false;
	});

	private DelegateCommand? cancelSubscriptionDeleteCommand;
	public IDelegateCommand CancelSubscriptionDeleteCommand => cancelSubscriptionDeleteCommand ??= new(() => {
		IsSubscriptionDeleteConfirmOpen = false;
	});

	private SubscriptionItemState? ResolveSubscriptionItemFromParam(object? param) => param switch {
		SubscriptionItemState state => state,
		SubscriptionSidebarEntry { ItemState: { } s } => s,
		SubscriptionSidebarEntry { SubscriptionId: { Length: > 0 } id } => SubscriptionService.Get(ModuleType).FindById(id),
		SubscriptionCardItem card => card.State,
		string id when !string.IsNullOrWhiteSpace(id) => SubscriptionService.Get(ModuleType).FindById(id),
		_ => !string.IsNullOrWhiteSpace(SelectedSubscriptionItemId)
			? SubscriptionService.Get(ModuleType).FindById(SelectedSubscriptionItemId)
			: null,
	};

	private void RefreshSubscriptionsLocalization() {
		RaisePoolSubscriptionHeaderProperties();
		if (!IsSubscriptionsTab) {
			return;
		}
		RaisePropertyChanged(() => SubscriptionsFilterPlaceholder);
		RaisePropertyChanged(() => MarkReadButtonLabel);
		RebuildSubscriptionsSidebarAndSummary();
		RebuildSubscriptionCards();
	}
}
