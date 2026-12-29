using DevExpress.Mvvm;
using GongSolutions.Wpf.DragDrop;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views.DockPanels;

internal partial class TagsManagementPanelViewModel : DockPanelViewModelBase<TagsManagementPanelItem> {
	private TagListsService? service;
	private HiddenPostsService? hiddenPostsService;
	private ExemptPostsService? exemptPostsService;
	private E621API? api;
	private int suppressServiceRebuild;
	private int suppressHiddenPostsRebuild;
	private int suppressExemptPostsRebuild;
	private readonly HashSet<int> selectedHiddenPostIds = [];
	private readonly HashSet<int> selectedExemptPostIds = [];
	private (int TabIndex, string? GroupId, string? RuleId)? pendingFocus;
	private CancellationTokenSource? autocompleteCts;
	private TagTokenSpan? activeTokenSpan;
	private string? lastCompletedText;
	private int suppressAutocompleteDepth;
	private System.Windows.Threading.DispatcherTimer? highlightEditDebounceTimer;
	private bool pendingHighlightEditUploadFollow;

	public ObservableCollection<BlockGroupItem> BlockGroups { get; } = [];
	public ObservableCollection<HighlightGroupItem> HighlightGroups { get; } = [];
	public ObservableCollection<HiddenPostRowItem> FilteredHiddenPosts { get; } = [];
	public ObservableCollection<ExemptPostRowItem> FilteredExemptPosts { get; } = [];
	public ObservableCollection<ColorSwatchItem> ColorSwatches { get; } = [];
	public ObservableCollection<GlyphChoiceItem> GlyphChoices { get; } = [];
	public ObservableCollection<SearchTagItem> AutocompleteSuggestions { get; } = [];

	public SearchTagItem? SelectedAutocompleteSuggestion {
		get => GetProperty(() => SelectedAutocompleteSuggestion);
		set => SetProperty(() => SelectedAutocompleteSuggestion, value);
	}

	public bool IsAutocompleteLoading {
		get => GetProperty(() => IsAutocompleteLoading);
		private set {
			if (SetProperty(() => IsAutocompleteLoading, value)) {
				RaiseAutocompleteOpenStates();
			}
		}
	}

	public RuleAutocompleteTarget ActiveAutocompleteTarget {
		get => GetProperty(() => ActiveAutocompleteTarget);
		private set {
			if (SetProperty(() => ActiveAutocompleteTarget, value)) {
				RaiseAutocompleteOpenStates();
			}
		}
	}

	public bool IsHighlightAutocompleteOpen =>
		ActiveAutocompleteTarget == RuleAutocompleteTarget.HighlightTags
		&& (AutocompleteSuggestions.Count > 0 || IsAutocompleteLoading);

	public bool IsBlockAutocompleteOpen =>
		ActiveAutocompleteTarget == RuleAutocompleteTarget.NewBlockRule
		&& (AutocompleteSuggestions.Count > 0 || IsAutocompleteLoading);

	private void RaiseAutocompleteOpenStates() {
		RaisePropertyChanged(() => IsHighlightAutocompleteOpen);
		RaisePropertyChanged(() => IsBlockAutocompleteOpen);
	}

	public void RunWithAutocompleteSuppressed(Action action) {
		suppressAutocompleteDepth++;
		try {
			action();
		} finally {
			suppressAutocompleteDepth--;
		}
	}

	public void ForceRefreshAutocomplete(RuleAutocompleteTarget target, string? text, int caretIndex) {
		lastCompletedText = null;
		UpdateAutocomplete(target, text, caretIndex);
	}

	public void UpdateAutocomplete(RuleAutocompleteTarget target, string? text, int caretIndex) {
		if (suppressAutocompleteDepth > 0) {
			return;
		}

		TagTokenSpan? span = TagAutocompleteTextHelper.GetCurrentToken(text, caretIndex);
		if (span == null) {
			lastCompletedText = null;
			CloseAutocomplete();
			return;
		}

		if (lastCompletedText != null && string.Equals(text, lastCompletedText, StringComparison.Ordinal)) {
			return;
		}

		lastCompletedText = null;
		activeTokenSpan = span;
		ActiveAutocompleteTarget = target;

		CancelAutocompleteRequest();
		E621AutoComplete[] meta = E621MetaCompletions.MatchForRules(span.Value.Query);
		SetAutocompleteSuggestions(meta);

		bool shouldQueryRemote = api != null
			&& span.Value.Query.Length >= 3
			&& !span.Value.Query.Contains(':');
		if (!shouldQueryRemote) {
			IsAutocompleteLoading = false;
			RaiseAutocompleteOpenStates();
			return;
		}

		CancellationTokenSource cts = new();
		autocompleteCts = cts;
		IsAutocompleteLoading = true;
		_ = FetchRemoteAutocompleteAsync(target, span.Value.Query, meta, cts.Token);
	}

	private async Task FetchRemoteAutocompleteAsync(
		RuleAutocompleteTarget target,
		string query,
		E621AutoComplete[] meta,
		CancellationToken token) {
		try {
			await Task.Delay(250, token);
			if (token.IsCancellationRequested || api == null) {
				return;
			}

			E621AutoComplete[]? remote = await api.GetE621AutoCompleteAsync(query, token);
			if (token.IsCancellationRequested || ActiveAutocompleteTarget != target) {
				return;
			}

			List<E621AutoComplete> merged = [];
			HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
			foreach (E621AutoComplete item in meta) {
				if (item.Name is { Length: > 0 } && seen.Add(item.Name)) {
					merged.Add(item);
				}
			}
			if (remote != null) {
				foreach (E621AutoComplete item in remote) {
					if (item.Name is { Length: > 0 } && seen.Add(item.Name)) {
						merged.Add(item);
					}
				}
			}

			SetAutocompleteSuggestions(merged);
			IsAutocompleteLoading = false;
		} catch (OperationCanceledException) {
		} catch {
			if (!token.IsCancellationRequested && ActiveAutocompleteTarget == target) {
				IsAutocompleteLoading = false;
			}
		}
	}

	private void SetAutocompleteSuggestions(IEnumerable<E621AutoComplete> items) {
		AutocompleteSuggestions.Clear();
		foreach (E621AutoComplete item in items) {
			AutocompleteSuggestions.Add(new SearchTagItem(item));
		}

		SelectedAutocompleteSuggestion = null;
		RaiseAutocompleteOpenStates();
	}

	public (string NewText, int NewCaret)? ApplyAutocompleteSuggestion(SearchTagItem? item, string? currentText, int caretIndex) {
		if (item?.AutoComplete.Name is not { Length: > 0 } tag) {
			return null;
		}

		string text = currentText ?? string.Empty;
		TagTokenSpan? span = TagAutocompleteTextHelper.GetCurrentToken(text, caretIndex) ?? activeTokenSpan;
		if (span == null) {
			return null;
		}

		(string newText, int newCaret) = TagAutocompleteTextHelper.ReplaceToken(text, span.Value, tag);
		lastCompletedText = newText;
		CloseAutocomplete();
		return (newText, newCaret);
	}

	public void CloseAutocomplete() {
		CancelAutocompleteRequest();
		ActiveAutocompleteTarget = RuleAutocompleteTarget.None;
		activeTokenSpan = null;
		SelectedAutocompleteSuggestion = null;
		AutocompleteSuggestions.Clear();
		IsAutocompleteLoading = false;
		RaiseAutocompleteOpenStates();
	}

	private void CancelAutocompleteRequest() {
		if (autocompleteCts != null) {
			try {
				autocompleteCts.Cancel();
				autocompleteCts.Dispose();
			} catch {
			}
			autocompleteCts = null;
		}
	}

	public IDropTarget BlockGroupsDropHandler => field ??= new BlockGroupsDropHandler(this);
	public IDropTarget HighlightGroupsDropHandler => field ??= new HighlightGroupsDropHandler(this);
	public IDropTarget HighlightRulesDropHandler => field ??= new HighlightRulesDropHandler(this);

	public TagsManagementPanelViewModel() {
		foreach (string hex in TagListDefaults.Colors) {
			ColorSwatches.Add(new ColorSwatchItem(hex));
		}

		foreach (HighlightGlyphOption option in TagListDefaults.Glyphs) {
			GlyphChoices.Add(new GlyphChoiceItem(option));
		}
	}

	public int SelectedTabIndex {
		get => GetProperty(() => SelectedTabIndex);
		set {
			if (SetProperty(() => SelectedTabIndex, value)) {
				CloseAutocomplete();
			}
		}
	}

	public BlockGroupItem? SelectedBlockGroup {
		get => GetProperty(() => SelectedBlockGroup);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedBlockGroup), value)) {
				return;
			}

			SetProperty(() => SelectedBlockGroup, value);
			value?.EnsureTrailingNewline();
			RaisePropertyChanged(() => HasSelectedBlockGroup);
			RaisePropertyChanged(() => IsSelectedBlockGroupSyncing);
			RaisePropertyChanged(() => CanEditSelectedBlockGroup);
			NewBlockRuleText = string.Empty;
			CloseAutocomplete();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedBlockGroup => SelectedBlockGroup != null;

	public bool IsBlockTextMode {
		get => GetProperty(() => IsBlockTextMode);
		set {
			if (SetProperty(() => IsBlockTextMode, value)) {
				RaisePropertyChanged(() => IsBlockListMode);
				if (value) {
					SelectedBlockGroup?.EnsureTrailingNewline();
				}
			}
		}
	}

	public bool IsBlockListMode {
		get => !IsBlockTextMode;
		set {
			if (value) {
				IsBlockTextMode = false;
			}
		}
	}

	public string NewBlockRuleText {
		get => GetProperty(() => NewBlockRuleText);
		set {
			SetProperty(() => NewBlockRuleText, value);
			addBlockRuleCommand?.RaiseCanExecuteChanged();
		}
	}

	public HighlightGroupItem? SelectedHighlightGroup {
		get => GetProperty(() => SelectedHighlightGroup);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedHighlightGroup), value)) {
				return;
			}

			SetProperty(() => SelectedHighlightGroup, value);
			RaisePropertyChanged(() => HasSelectedHighlightGroup);
			RaisePropertyChanged(() => IsSelectedHighlightGroupSyncing);
			RaisePropertyChanged(() => CanEditSelectedHighlightGroup);
			SelectedHighlightRule = value?.Rules.FirstOrDefault();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedHighlightGroup => SelectedHighlightGroup != null;

	public HighlightRuleItem? SelectedHighlightRule {
		get => GetProperty(() => SelectedHighlightRule);
		set {
			if (ReferenceEquals(GetProperty(() => SelectedHighlightRule), value)) {
				return;
			}

			FlushPendingHighlightEditNotify();
			CloseAutocomplete();
			lastCompletedText = null;
			SetProperty(() => SelectedHighlightRule, value);
			RaisePropertyChanged(() => HasSelectedHighlightRule);
			SyncPickerSelections();
			RaiseCommandStates();
		}
	}

	public bool HasSelectedHighlightRule => SelectedHighlightRule != null;

	public bool IsLoggedIn => service?.IsLoggedIn == true;
	public bool IsAccountSyncing => service?.IsAccountSyncing == true;
	public bool HasPendingAccountUpload => service?.HasPendingAccountUpload == true;
	public string AccountSyncStatusText => service?.AccountSyncStatusText ?? string.Empty;
	public bool CanSyncAccount => IsLoggedIn && !IsAccountSyncing;
	public bool IsSelectedBlockGroupSyncing => SelectedBlockGroup?.IsAccount == true && IsAccountSyncing;
	public bool CanEditSelectedBlockGroup => SelectedBlockGroup != null && !IsSelectedBlockGroupSyncing;
	public string PushAccountToolTip => LocalizationService.Instance.GetString(
		HasPendingAccountUpload
			? LocKeys.E621_TagsManagement_PushAccountPendingToolTip
			: LocKeys.E621_TagsManagement_PushAccountToolTip);

	public bool IsFollowSyncing => service?.IsFollowSyncing == true;
	public bool HasPendingFollowUpload => service?.HasPendingFollowUpload == true;
	public string FollowSyncStatusText => service?.FollowSyncStatusText ?? string.Empty;
	public bool CanSyncFollow => IsLoggedIn && !IsFollowSyncing;
	public bool IsSelectedHighlightGroupSyncing => SelectedHighlightGroup?.IsFollow == true && IsFollowSyncing;
	public bool CanEditSelectedHighlightGroup => SelectedHighlightGroup != null && !IsSelectedHighlightGroupSyncing;
	public string PushFollowToolTip => LocalizationService.Instance.GetString(
		HasPendingFollowUpload
			? LocKeys.E621_TagsManagement_PushFollowPendingToolTip
			: LocKeys.E621_TagsManagement_PushFollowToolTip);

	public string? BlacklistSyncError => service?.BlacklistSyncError;
	public string? FollowSyncError => service?.FollowSyncError;
	public bool CanUndoAccountPull => service?.CanUndoAccountPull == true && !IsAccountSyncing;
	public bool CanUndoFollowPull => service?.CanUndoFollowPull == true && !IsFollowSyncing;
	public string UndoAccountPullToolTip => service?.CanUndoAccountPull == true
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_UndoLastPullCount, service.AccountUndoRuleCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_UndoLastPull);
	public string UndoFollowPullToolTip => service?.CanUndoFollowPull == true
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_UndoLastPullCount, service.FollowUndoRuleCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_UndoLastPull);
	public int TotalBlockRuleCount => BlockGroups.Sum(g => g.RuleCount);
	public int TotalHighlightRuleCount => HighlightGroups.Sum(g => g.RuleCount);

	public int TotalHiddenPostsCount {
		get => GetProperty(() => TotalHiddenPostsCount);
		private set {
			if (SetProperty(() => TotalHiddenPostsCount, value)) {
				RaisePropertyChanged(() => HasHiddenPosts);
				RaisePropertyChanged(() => HiddenPostsEmptyMessage);
			}
		}
	}

	public bool HasHiddenPosts => TotalHiddenPostsCount > 0;
	public bool HasFilteredHiddenPosts => FilteredHiddenPosts.Count > 0;
	public string HiddenPostsEmptyMessage => LocalizationService.Instance.GetString(
		TotalHiddenPostsCount == 0
			? LocKeys.E621_TagsManagement_HiddenEmpty
			: LocKeys.E621_TagsManagement_HiddenEmptyFiltered);

	public string HiddenPostsFilterText {
		get => GetProperty(() => HiddenPostsFilterText);
		set {
			if (SetProperty(() => HiddenPostsFilterText, value ?? string.Empty)) {
				RebuildHiddenPosts();
			}
		}
	}

	public string AddHiddenPostIdText {
		get => GetProperty(() => AddHiddenPostIdText);
		set {
			if (SetProperty(() => AddHiddenPostIdText, value ?? string.Empty)) {
				hidePostByIdInputCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int SelectedHiddenPostCount => selectedHiddenPostIds.Count;
	public bool HasSelectedHiddenPosts => selectedHiddenPostIds.Count > 0;
	public string UnhideSelectedHeader => SelectedHiddenPostCount > 0
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_HiddenUnhideSelectedCount, SelectedHiddenPostCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_HiddenUnhideSelected);

	public bool IsClearAllHiddenConfirmOpen {
		get => GetProperty(() => IsClearAllHiddenConfirmOpen);
		set => SetProperty(() => IsClearAllHiddenConfirmOpen, value);
	}

	public int TotalExemptPostsCount {
		get => GetProperty(() => TotalExemptPostsCount);
		private set {
			if (SetProperty(() => TotalExemptPostsCount, value)) {
				RaisePropertyChanged(() => HasExemptPosts);
				RaisePropertyChanged(() => ExemptPostsEmptyMessage);
			}
		}
	}

	public bool HasExemptPosts => TotalExemptPostsCount > 0;
	public bool HasFilteredExemptPosts => FilteredExemptPosts.Count > 0;
	public string ExemptPostsEmptyMessage => LocalizationService.Instance.GetString(
		TotalExemptPostsCount == 0
			? LocKeys.E621_TagsManagement_ExemptEmpty
			: LocKeys.E621_TagsManagement_ExemptEmptyFiltered);

	public string ExemptPostsFilterText {
		get => GetProperty(() => ExemptPostsFilterText);
		set {
			if (SetProperty(() => ExemptPostsFilterText, value ?? string.Empty)) {
				RebuildExemptPosts();
			}
		}
	}

	public string AddExemptPostIdText {
		get => GetProperty(() => AddExemptPostIdText);
		set {
			if (SetProperty(() => AddExemptPostIdText, value ?? string.Empty)) {
				exemptPostByIdInputCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public int SelectedExemptPostCount => selectedExemptPostIds.Count;
	public bool HasSelectedExemptPosts => selectedExemptPostIds.Count > 0;
	public string UnexemptSelectedHeader => SelectedExemptPostCount > 0
		? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_ExemptRemoveSelectedCount, SelectedExemptPostCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_ExemptRemoveSelected);

	public bool IsClearAllExemptConfirmOpen {
		get => GetProperty(() => IsClearAllExemptConfirmOpen);
		set => SetProperty(() => IsClearAllExemptConfirmOpen, value);
	}

	protected override void OnInitialized() {
		base.OnInitialized();
		if (ViewParameter == null) {
			return;
		}

		if (service != null) {
			service.Changed -= OnServiceChanged;
			service.SyncStateChanged -= OnServiceSyncStateChanged;
		}

		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
		}

		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
		}

		api = E621API.GetAPI(ViewParameter.ModuleType);
		service = TagListsService.Get(ViewParameter.ModuleType);
		service.Changed += OnServiceChanged;
		service.SyncStateChanged += OnServiceSyncStateChanged;
		hiddenPostsService = HiddenPostsService.Get(ViewParameter.ModuleType);
		hiddenPostsService.Changed += OnHiddenPostsChanged;
		exemptPostsService = ExemptPostsService.Get(ViewParameter.ModuleType);
		exemptPostsService.Changed += OnExemptPostsChanged;

		if (pendingFocus is { } target) {
			pendingFocus = null;
			SelectedTabIndex = target.TabIndex;
			RebuildAll(selectHighlightGroupId: target.GroupId, selectHighlightRuleId: target.RuleId);
		} else {
			RebuildAll();
		}

		RebuildHiddenPosts();
		RebuildExemptPosts();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		foreach (BlockGroupItem group in BlockGroups) {
			group.RefreshLocalization();
		}
		foreach (HighlightGroupItem group in HighlightGroups) {
			group.RefreshLocalization();
		}
		foreach (GlyphChoiceItem glyph in GlyphChoices) {
			glyph.RefreshLocalization();
		}
		RaiseSyncProperties();
		RaiseHiddenPostsUiProperties();
		RaiseExemptPostsUiProperties();
	}

	public void FocusHighlightRule(string? groupId = null, string? ruleId = null) {
		SelectedTabIndex = 1;
		if (service == null) {
			pendingFocus = (1, groupId, ruleId);
			return;
		}

		RebuildAll(selectHighlightGroupId: groupId, selectHighlightRuleId: ruleId);
	}

	public void FocusHiddenPosts() {
		SelectedTabIndex = 2;
		if (hiddenPostsService == null) {
			pendingFocus = (2, null, null);
			return;
		}

		RebuildHiddenPosts();
	}

	public void FocusExemptPosts() {
		SelectedTabIndex = 3;
		if (exemptPostsService == null) {
			pendingFocus = (3, null, null);
			return;
		}

		RebuildExemptPosts();
	}

	public override void Dispose() {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		FlushPendingHighlightEditNotify();
		CloseAutocomplete();
		if (service != null) {
			service.Changed -= OnServiceChanged;
			service.SyncStateChanged -= OnServiceSyncStateChanged;
			service = null;
		}

		if (hiddenPostsService != null) {
			hiddenPostsService.Changed -= OnHiddenPostsChanged;
			hiddenPostsService = null;
		}

		if (exemptPostsService != null) {
			exemptPostsService.Changed -= OnExemptPostsChanged;
			exemptPostsService = null;
		}

		api = null;
		base.Dispose();
	}

	private void OnServiceSyncStateChanged(object? sender, EventArgs e) {
		RaiseSyncProperties();
		RaiseCommandStates();
	}

	private void OnServiceChanged(object? sender, EventArgs e) {
		RaiseSyncProperties();
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
		RaiseCommandStates();

		if (suppressServiceRebuild > 0) {
			return;
		}

		RebuildAll();
	}

	private void RaiseSyncProperties() {
		RaisePropertyChanged(() => IsLoggedIn);
		RaisePropertyChanged(() => IsAccountSyncing);
		RaisePropertyChanged(() => HasPendingAccountUpload);
		RaisePropertyChanged(() => PushAccountToolTip);
		RaisePropertyChanged(() => AccountSyncStatusText);
		RaisePropertyChanged(() => CanSyncAccount);
		RaisePropertyChanged(() => IsSelectedBlockGroupSyncing);
		RaisePropertyChanged(() => CanEditSelectedBlockGroup);
		RaisePropertyChanged(() => IsFollowSyncing);
		RaisePropertyChanged(() => HasPendingFollowUpload);
		RaisePropertyChanged(() => PushFollowToolTip);
		RaisePropertyChanged(() => FollowSyncStatusText);
		RaisePropertyChanged(() => CanSyncFollow);
		RaisePropertyChanged(() => IsSelectedHighlightGroupSyncing);
		RaisePropertyChanged(() => CanEditSelectedHighlightGroup);
		RaisePropertyChanged(() => BlacklistSyncError);
		RaisePropertyChanged(() => FollowSyncError);
		RaisePropertyChanged(() => CanUndoAccountPull);
		RaisePropertyChanged(() => CanUndoFollowPull);
		RaisePropertyChanged(() => UndoAccountPullToolTip);
		RaisePropertyChanged(() => UndoFollowPullToolTip);
	}

	private void CancelPendingHighlightEditNotify() {
		highlightEditDebounceTimer?.Stop();
		pendingHighlightEditUploadFollow = false;
	}

	private void ScheduleHighlightEditNotify(bool uploadFollow) {
		pendingHighlightEditUploadFollow |= uploadFollow;
		if (highlightEditDebounceTimer == null) {
			highlightEditDebounceTimer = new System.Windows.Threading.DispatcherTimer {
				Interval = TimeSpan.FromMilliseconds(220),
			};
			highlightEditDebounceTimer.Tick += (_, _) => FlushPendingHighlightEditNotify();
		}

		highlightEditDebounceTimer.Stop();
		highlightEditDebounceTimer.Start();
	}

	private void FlushPendingHighlightEditNotify() {
		if (highlightEditDebounceTimer is not { IsEnabled: true }) {
			return;
		}

		highlightEditDebounceTimer.Stop();
		bool uploadFollow = pendingHighlightEditUploadFollow;
		pendingHighlightEditUploadFollow = false;
		NotifyService(uploadFollow: uploadFollow);
	}

	private void NotifyService(bool uploadAccount = false, bool uploadFollow = false) {
		if (service == null) {
			return;
		}

		suppressServiceRebuild++;
		try {
			service.NotifyChanged(uploadAccount: uploadAccount, uploadFollow: uploadFollow);
		} finally {
			suppressServiceRebuild--;
		}

		RaiseSyncProperties();
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
	}

	private void RebuildAll(string? selectBlockGroupId = null, string? selectHighlightGroupId = null, string? selectHighlightRuleId = null) {
		if (service == null) {
			return;
		}

		string? targetBlockId = selectBlockGroupId ?? SelectedBlockGroup?.Id;
		string? targetHighlightGroupId = selectHighlightGroupId ?? SelectedHighlightGroup?.Id;
		string? targetHighlightRuleId = selectHighlightRuleId ?? SelectedHighlightRule?.Id;

		ModuleTagListsState state = service.EnsureLoaded();

		BlockGroups.Clear();
		foreach (TagBlockGroupState group in state.BlockGroups) {
			BlockGroups.Add(new BlockGroupItem(group, uploadAccount => NotifyService(uploadAccount: uploadAccount)));
		}

		HighlightGroups.Clear();
		foreach (HighlightGroupState group in state.HighlightGroups) {
			HighlightGroups.Add(new HighlightGroupItem(group, ScheduleHighlightEditNotify));
		}

		SelectedBlockGroup = BlockGroups.FirstOrDefault(g => g.Id == targetBlockId) ?? BlockGroups.FirstOrDefault();

		HighlightGroupItem? nextHighlightGroup = HighlightGroups.FirstOrDefault(g => g.Id == targetHighlightGroupId)
			?? HighlightGroups.FirstOrDefault();
		SetProperty(() => SelectedHighlightGroup, nextHighlightGroup);
		RaisePropertyChanged(() => HasSelectedHighlightGroup);
		SelectedHighlightRule = nextHighlightGroup?.Rules.FirstOrDefault(r => r.Id == targetHighlightRuleId)
			?? nextHighlightGroup?.Rules.FirstOrDefault();
		RaisePropertyChanged(() => HasSelectedHighlightRule);

		SyncPickerSelections();
		RaiseSyncProperties();
		RaisePropertyChanged(() => TotalBlockRuleCount);
		RaisePropertyChanged(() => TotalHighlightRuleCount);
		RaiseCommandStates();
	}

	private void SyncPickerSelections() {
		string? activeColor = SelectedHighlightRule?.Color;
		foreach (ColorSwatchItem swatch in ColorSwatches) {
			swatch.IsSelected = activeColor != null && string.Equals(swatch.Hex, activeColor, StringComparison.OrdinalIgnoreCase);
		}

		string? activeGlyph = SelectedHighlightRule?.Glyph;
		IconNameEnum activeIcon = SelectedHighlightRule?.Icon ?? IconNameEnum.Empty;
		foreach (GlyphChoiceItem glyph in GlyphChoices) {
			glyph.IsSelected = activeGlyph != null && (
				string.Equals(glyph.Glyph, activeGlyph, StringComparison.OrdinalIgnoreCase)
				|| (activeIcon != IconNameEnum.Empty && glyph.Icon == activeIcon));
		}
	}

	private void RaiseCommandStates() {
		addBlockGroupCommand?.RaiseCanExecuteChanged();
		deleteBlockGroupCommand?.RaiseCanExecuteChanged();
		duplicateBlockGroupCommand?.RaiseCanExecuteChanged();
		addBlockRuleCommand?.RaiseCanExecuteChanged();
		removeBlockRuleCommand?.RaiseCanExecuteChanged();
		beginEditBlockRuleCommand?.RaiseCanExecuteChanged();
		pullAccountCommand?.RaiseCanExecuteChanged();
		pushAccountCommand?.RaiseCanExecuteChanged();
		undoAccountPullCommand?.RaiseCanExecuteChanged();
		addHighlightGroupCommand?.RaiseCanExecuteChanged();
		deleteHighlightGroupCommand?.RaiseCanExecuteChanged();
		addHighlightRuleCommand?.RaiseCanExecuteChanged();
		deleteHighlightRuleCommand?.RaiseCanExecuteChanged();
		duplicateHighlightRuleCommand?.RaiseCanExecuteChanged();
		setHighlightColorCommand?.RaiseCanExecuteChanged();
		setHighlightGlyphCommand?.RaiseCanExecuteChanged();
		pullFollowCommand?.RaiseCanExecuteChanged();
		pushFollowCommand?.RaiseCanExecuteChanged();
		undoFollowPullCommand?.RaiseCanExecuteChanged();
		RaiseHiddenPostCommandStates();
		RaiseExemptPostCommandStates();
	}

	// Block commands
	// Drag-and-drop operations

	public void MoveBlockGroup(BlockGroupItem moving, BlockGroupItem target, bool before) {
		if (service == null || ReferenceEquals(moving, target)) {
			return;
		}

		ModuleTagListsState state = service.EnsureLoaded();
		MoveInList(state.BlockGroups, moving.State, target.State, before);
		NotifyService();
		RebuildAll(selectBlockGroupId: moving.Id);
	}

	public void MoveHighlightGroup(HighlightGroupItem moving, HighlightGroupItem target, bool before) {
		if (service == null || ReferenceEquals(moving, target)) {
			return;
		}

		ModuleTagListsState state = service.EnsureLoaded();
		MoveInList(state.HighlightGroups, moving.State, target.State, before);
		NotifyService();
		RebuildAll(selectHighlightGroupId: moving.Id, selectHighlightRuleId: SelectedHighlightRule?.Id);
	}

	public void ReorderHighlightRule(HighlightRuleItem moving, HighlightRuleItem target, bool before) {
		if (service == null || SelectedHighlightGroup == null || ReferenceEquals(moving, target) || !CanEditSelectedHighlightGroup) {
			return;
		}

		MoveInList(SelectedHighlightGroup.State.Rules, moving.State, target.State, before);
		NotifyService(uploadFollow: SelectedHighlightGroup.IsFollow);
		RebuildAll(selectHighlightGroupId: SelectedHighlightGroup.Id, selectHighlightRuleId: moving.Id);
	}

	public void MoveHighlightRuleToGroup(HighlightRuleItem moving, HighlightGroupItem destination) {
		if (service == null || ReferenceEquals(moving.Group, destination.State)) {
			return;
		}

		bool followTouched = moving.Group.IsFollow || destination.IsFollow;
		if (followTouched && IsFollowSyncing) {
			return;
		}
		moving.Group.Rules.Remove(moving.State);
		destination.State.Rules.Add(moving.State);
		moving.Group = destination.State;

		NotifyService(uploadFollow: followTouched);
		RebuildAll(selectHighlightGroupId: destination.Id, selectHighlightRuleId: moving.Id);
	}

	private static void MoveInList<T>(List<T> list, T item, T target, bool before) where T : class {
		if (!list.Remove(item)) {
			return;
		}

		int index = list.IndexOf(target);
		if (index < 0) {
			list.Add(item);
			return;
		}

		if (!before) {
			index++;
		}

		list.Insert(Math.Min(index, list.Count), item);
	}
}
