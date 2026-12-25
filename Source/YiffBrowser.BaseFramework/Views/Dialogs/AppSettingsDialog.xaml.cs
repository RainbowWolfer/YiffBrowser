using DevExpress.Mvvm;
using MapsterMapper;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Base.WPF.Interfaces;
using RW.Base.WPF.Services;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Resources;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.Resources.Icons;
using YiffBrowser.Strings;
using ProxyModeType = YiffBrowser.BaseFramework.Enums.ProxyMode;

namespace YiffBrowser.BaseFramework.Views.Dialogs;

public partial class AppSettingsDialog : UserControl {
	public AppSettingsDialog() => InitializeComponent();

	private void InsertFileNameMacro_Click(object sender, RoutedEventArgs e) {
		if (sender is not Button { Content: string macro } || DataContext is not AppSettingsDialogViewModel viewModel) {
			return;
		}

		TextBox textBox = FileNameTemplateTextBox;
		int selectionStart = textBox.SelectionStart;
		int selectionLength = textBox.SelectionLength;
		string current = viewModel.FileNameTemplate ?? string.Empty;

		if (selectionStart < 0) {
			selectionStart = current.Length;
		}
		if (selectionStart > current.Length) {
			selectionStart = current.Length;
		}
		if (selectionStart + selectionLength > current.Length) {
			selectionLength = current.Length - selectionStart;
		}

		string updated = current
			.Remove(selectionStart, selectionLength)
			.Insert(selectionStart, macro);

		viewModel.FileNameTemplate = updated;
		textBox.Focus();
		textBox.CaretIndex = selectionStart + macro.Length;
	}
}

public class AppSettingsDialogViewModel(
	IEventAggregator eventAggregator,
	IApplication application,
	IAppSettingsService appSettingsService,
	ILocalizationService localizationService,
	IVideoControlsService videoControlsService,
	IDownloadService downloadService,
	IShortcutService shortcutService,
	ISettingsPackageService settingsPackageService,
	IMapper mapper,
	AppManagerEx appManager,
	AppFolderConfig appFolderConfig
) : DialogViewModelOkCancel<object> {

	public AppManagerEx AppManager { get; } = appManager;
	public AppFolderConfig AppFolderConfig { get; } = appFolderConfig;
	public VideoControlsParameters VideoControls { get; } = new();

	private Window? hostDialogWindow;
	private string initialLanguage = AppLanguageCodes.Auto;
	private bool isLanguageCommitted;
	private bool suppressLanguagePreview;
	private bool languageSubscribed;

	public IReadOnlyList<LanguageOptionItem> LanguageOptions => localizationService.AvailableLanguages;

	public string SelectedLanguage {
		get => GetProperty(() => SelectedLanguage) ?? AppLanguageCodes.Auto;
		set {
			string normalized = string.IsNullOrWhiteSpace(value) ? AppLanguageCodes.Auto : value.Trim();
			if (SetProperty(() => SelectedLanguage, normalized)) {
				Model?.Language = normalized;
				if (!suppressLanguagePreview) {
					localizationService.ApplyLanguage(normalized, persist: false);
				}
			}
		}
	}

	private DelegateCommand? openLanguagesFolderCommand;
	public IDelegateCommand OpenLanguagesFolderCommand => openLanguagesFolderCommand ??= new(OpenLanguagesFolder);
	private void OpenLanguagesFolder() {
		try {
			string dir = localizationService.ExternalLanguagesFolder;
			Directory.CreateDirectory(dir);
			dir.OpenPathInSystemDefault();
		} catch (Exception ex) {
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_General_Language_OpenFolderError), ex);
		}
	}

	public override void OnWindowInitialized(Window window) {
		base.OnWindowInitialized(window);
		hostDialogWindow = window;
		EnsureLanguageSubscribed();
	}

	public override void OnWindowClosed() {
		UnsubscribeLanguage();
		if (!isLanguageCommitted && !string.Equals(localizationService.RequestedLanguageCode, initialLanguage, StringComparison.OrdinalIgnoreCase)) {
			localizationService.ApplyLanguage(initialLanguage, persist: false);
		}
		base.OnWindowClosed();
	}

	private void EnsureLanguageSubscribed() {
		if (!languageSubscribed) {
			localizationService.LanguageChanged += OnLocalizationChanged;
			languageSubscribed = true;
		}
	}

	private void UnsubscribeLanguage() {
		if (languageSubscribed) {
			localizationService.LanguageChanged -= OnLocalizationChanged;
			languageSubscribed = false;
		}
	}

	private void OnLocalizationChanged(object? sender, LanguageChangedEventArgs e) => RefreshLocalizedText();

	private void RefreshLocalizedText() {
		DialogTitle = localizationService.Format(LocKeys.Settings_DialogTitle, AppConfig.DisplayAppName);
		RaisePropertyChanged(nameof(StorageModeTitle));
		RaisePropertyChanged(nameof(StorageModeDescription));
		RaisePropertyChanged(nameof(SwitchStorageModeButtonText));

		AvailablePostsPerPagePresets = BuildPostsPerPagePresets();
		RaisePropertyChanged(nameof(AvailablePostsPerPagePresets));

		AvailableCommentsPerPagePresets = BuildCommentsPerPagePresets();
		RaisePropertyChanged(nameof(AvailableCommentsPerPagePresets));

		foreach (ShortcutScopeFilterOption option in ShortcutScopeFilters) {
			option.RefreshDisplay();
		}
		foreach (ShortcutEditorItemViewModel item in allShortcutItems) {
			item.RefreshLocalization();
		}
		RecomputeShortcutConflicts();
		RefreshFileNameTemplateState();
		if (PlaygroundHint != null && appIconTapCount > 0) {
			int remaining = Math.Max(1, 5 - appIconTapCount);
			PlaygroundHint = localizationService.FormatNamed(LocKeys.Settings_About_PlaygroundHint, ("count", remaining));
		}
	}

	private IReadOnlyList<PostsPerPagePreset> BuildPostsPerPagePresets() => [
		new(25, "25"),
		new(50, "50"),
		new(AppSettingsModel.DefaultPostsPerPage, localizationService.Format(LocKeys.Settings_Browsing_PostsPerPage_PresetDefault, AppSettingsModel.DefaultPostsPerPage)),
		new(100, "100"),
		new(150, "150"),
		new(200, "200"),
		new(AppSettingsModel.MaxPostsPerPage, localizationService.Format(LocKeys.Settings_Browsing_PostsPerPage_PresetMax, AppSettingsModel.MaxPostsPerPage)),
	];

	private IReadOnlyList<PostsPerPagePreset> BuildCommentsPerPagePresets() => [
		new(20, "20"),
		new(AppSettingsModel.DefaultCommentsPerPage, localizationService.Format(LocKeys.Settings_Browsing_CommentsPerPage_PresetDefault, AppSettingsModel.DefaultCommentsPerPage)),
		new(50, "50"),
		new(75, "75"),
		new(100, "100"),
		new(AppSettingsModel.MaxCommentsPerPage, localizationService.Format(LocKeys.Settings_Browsing_CommentsPerPage_PresetMax, AppSettingsModel.MaxCommentsPerPage)),
	];

	public string StorageModeTitle => AppFolderConfig.IsPortableMode
		? localizationService.GetString(LocKeys.Settings_Storage_ModePortableTitle)
		: localizationService.GetString(LocKeys.Settings_Storage_ModeStandardTitle);

	public string StorageModeDescription {
		get {
			if (!AppFolderConfig.CanSwitchStorageMode(out string unavailableReason)) {
				return unavailableReason;
			}

			return AppFolderConfig.IsPortableMode
				? localizationService.GetString(LocKeys.Settings_Storage_ModePortableDesc)
				: localizationService.GetString(LocKeys.Settings_Storage_ModeStandardDesc);
		}
	}

	public bool CanSwitchStorageMode => AppFolderConfig.CanSwitchStorageMode(out _);

	public string SwitchStorageModeButtonText => AppFolderConfig.IsPortableMode
		? localizationService.GetString(LocKeys.Settings_Storage_SwitchToAppData)
		: localizationService.GetString(LocKeys.Settings_Storage_SwitchToPortable);

	public ISaveFileDialogService SaveFileDialogService => GetService<ISaveFileDialogService>();
	public IOpenFileDialogService OpenFileDialogService => GetService<IOpenFileDialogService>();

	public int SelectedTabIndex {
		get => GetProperty(() => SelectedTabIndex);
		set => SetProperty(() => SelectedTabIndex, value);
	}

	private readonly List<ShortcutEditorItemViewModel> allShortcutItems = [];
	public ObservableCollection<ShortcutEditorItemViewModel> FilteredShortcutItems { get; } = [];

	public IReadOnlyList<ShortcutScopeFilterOption> ShortcutScopeFilters { get; } = [
		new(null),
		new(ShortcutScope.Navigation),
		new(ShortcutScope.Global),
		new(ShortcutScope.PostsGrid),
		new(ShortcutScope.PostDetail),
		new(ShortcutScope.ImageViewer),
		new(ShortcutScope.VideoPlayer),
		new(ShortcutScope.RelationsGraph),
	];

	public ShortcutScopeFilterOption? SelectedShortcutScopeFilter {
		get => GetProperty(() => SelectedShortcutScopeFilter);
		set {
			if (SetProperty(() => SelectedShortcutScopeFilter, value)) {
				RefreshFilteredShortcuts();
			}
		}
	}

	public string ShortcutSearchText {
		get => GetProperty(() => ShortcutSearchText) ?? string.Empty;
		set {
			if (SetProperty(() => ShortcutSearchText, value)) {
				RefreshFilteredShortcuts();
			}
		}
	}

	public bool ShowConflictsOnly {
		get => GetProperty(() => ShowConflictsOnly);
		set {
			if (SetProperty(() => ShowConflictsOnly, value)) {
				RefreshFilteredShortcuts();
			}
		}
	}

	public bool HasShortcutConflicts {
		get => GetProperty(() => HasShortcutConflicts);
		private set => SetProperty(() => HasShortcutConflicts, value);
	}

	public string ShortcutConflictBannerText {
		get => GetProperty(() => ShortcutConflictBannerText) ?? string.Empty;
		private set => SetProperty(() => ShortcutConflictBannerText, value);
	}

	public IReadOnlyList<ServiceProviderInfo> ServiceProviders { get; } = [
		new("E621", "e621.net", "https://e621.net", IconResources.Sites.E621_PNG, true),
		new("E926", "e926.net", "https://e926.net", IconResources.Sites.E621_PNG, true),
		new("Floofgens", "floofgens.net", "https://floofgens.net", IconResources.Sites.Floofgens_PNG, true),
		new("Blep.art", "blep.art", "https://blep.art", IconResources.Sites.BlepArt_PNG, true),
	];

	private int appIconTapCount;

	public bool IsPlaygroundVisible {
		get => GetProperty(() => IsPlaygroundVisible);
		private set => SetProperty(() => IsPlaygroundVisible, value);
	}

	public string? PlaygroundHint {
		get => GetProperty(() => PlaygroundHint);
		private set => SetProperty(() => PlaygroundHint, value);
	}

	public HolidayOverrideMode HolidayOverride {
		get => AppConfig.HolidayOverride;
		set {
			if (AppConfig.HolidayOverride != value) {
				AppConfig.HolidayOverride = value;
				RaisePropertyChanged(() => HolidayOverride);
			}
		}
	}

	private DelegateCommand? appIconClickCommand;
	public IDelegateCommand AppIconClickCommand => appIconClickCommand ??= new(OnAppIconClicked);
	private void OnAppIconClicked() {
		if (IsPlaygroundVisible) {
			AppConfig.RequestConfetti();
			return;
		}

		appIconTapCount++;
		int remaining = 5 - appIconTapCount;
		if (remaining <= 0) {
			appIconTapCount = 0;
			AppConfig.IsPlaygroundUnlocked = true;
			IsPlaygroundVisible = true;
			PlaygroundHint = null;
			AppConfig.RequestConfetti();
		} else if (remaining <= 2) {
			PlaygroundHint = localizationService.FormatNamed(LocKeys.Settings_About_PlaygroundHint, ("count", remaining));
		}
	}

	private DelegateCommand? hidePlaygroundCommand;
	public IDelegateCommand HidePlaygroundCommand => hidePlaygroundCommand ??= new(() => {
		appIconTapCount = 0;
		AppConfig.IsPlaygroundUnlocked = false;
		IsPlaygroundVisible = false;
		PlaygroundHint = null;
	});

	private DelegateCommand? fireTestConfettiCommand;
	public IDelegateCommand FireTestConfettiCommand => fireTestConfettiCommand ??= new(AppConfig.RequestConfetti);

	private DelegateCommand<ServiceProviderInfo>? openServiceProviderCommand;
	public IDelegateCommand OpenServiceProviderCommand => openServiceProviderCommand ??= new(OpenServiceProvider, CanOpenServiceProvider);
	private void OpenServiceProvider(ServiceProviderInfo provider) {
		if (CanOpenServiceProvider(provider)) {
			provider.Website.OpenInBrowser();
		}
	}
	private bool CanOpenServiceProvider(ServiceProviderInfo provider) => provider?.Website.IsNotBlank() == true;

	public IReadOnlyList<string> AvailableFileNameMacros => NameTemplateHandler.AvailableMacros;

	public IReadOnlyList<string> AvailableFileNamePresets => NameTemplateHandler.AvailablePresets;

	public IReadOnlyList<PostsPerPagePreset> AvailablePostsPerPagePresets { get; private set; } = [];

	public IReadOnlyList<PostsPerPagePreset> AvailableCommentsPerPagePresets { get; private set; } = [];

	public int PostsPerPage {
		get => GetProperty(() => PostsPerPage);
		set {
			int clamped = Math.Clamp(value, AppSettingsModel.MinPostsPerPage, AppSettingsModel.MaxPostsPerPage);
			if (SetProperty(() => PostsPerPage, clamped) && Model is not null) {
				Model.PostsPerPage = clamped;
			}
		}
	}

	public int CommentsPerPage {
		get => GetProperty(() => CommentsPerPage);
		set {
			int clamped = Math.Clamp(value, AppSettingsModel.MinCommentsPerPage, AppSettingsModel.MaxCommentsPerPage);
			if (SetProperty(() => CommentsPerPage, clamped) && Model is not null) {
				Model.CommentsPerPage = clamped;
			}
		}
	}

	private DelegateCommand<PostsPerPagePreset>? applyPostsPerPagePresetCommand;
	public IDelegateCommand ApplyPostsPerPagePresetCommand => applyPostsPerPagePresetCommand ??= new(ApplyPostsPerPagePreset);
	private void ApplyPostsPerPagePreset(PostsPerPagePreset? preset) {
		if (preset != null) {
			PostsPerPage = preset.Value;
		}
	}

	private DelegateCommand<PostsPerPagePreset>? applyCommentsPerPagePresetCommand;
	public IDelegateCommand ApplyCommentsPerPagePresetCommand => applyCommentsPerPagePresetCommand ??= new(ApplyCommentsPerPagePreset);
	private void ApplyCommentsPerPagePreset(PostsPerPagePreset? preset) {
		if (preset != null) {
			CommentsPerPage = preset.Value;
		}
	}

	public AppSettingsModel Model {
		get => GetProperty(() => Model);
		set => SetProperty(() => Model, value);
	}

	public string FileNameTemplate {
		get => GetProperty(() => FileNameTemplate);
		set {
			if (SetProperty(() => FileNameTemplate, value)) {
				Model?.FileNameTemplate = value;
				RefreshFileNameTemplateState();
			}
		}
	}

	public string FileNameTemplateError {
		get => GetProperty(() => FileNameTemplateError);
		private set => SetProperty(() => FileNameTemplateError, value);
	}

	public string FileNameTemplatePreview {
		get => GetProperty(() => FileNameTemplatePreview);
		private set => SetProperty(() => FileNameTemplatePreview, value);
	}

	public bool HasFileNameTemplateError {
		get => GetProperty(() => HasFileNameTemplateError);
		private set => SetProperty(() => HasFileNameTemplateError, value);
	}

	private DelegateCommand<string>? applyFileNamePresetCommand;
	public IDelegateCommand ApplyFileNamePresetCommand => applyFileNamePresetCommand ??= new(ApplyFileNamePreset);
	private void ApplyFileNamePreset(string? preset) {
		if (preset.IsNotBlank()) {
			FileNameTemplate = preset;
		}
	}

	public ProxyModeType ProxyMode {
		get => GetProperty(() => ProxyMode);
		set {
			if (SetProperty(() => ProxyMode, value)) {
				Model?.ProxyMode = value;
				RaisePropertyChanged(nameof(IsCustomProxyEnabled));
			}
		}
	}

	public bool IsCustomProxyEnabled => ProxyMode == ProxyModeType.Custom;

	public bool IsGeneratingDiagnosticsFile {
		get => GetProperty(() => IsGeneratingDiagnosticsFile);
		set => SetProperty(() => IsGeneratingDiagnosticsFile, value);
	}

	public bool EnableMediaCache {
		get => GetProperty(() => EnableMediaCache);
		set {
			if (SetProperty(() => EnableMediaCache, value) && Model is not null) {
				Model.EnableMediaCache = value;
			}
		}
	}

	public int MediaCacheMaxGigabytes {
		get => GetProperty(() => MediaCacheMaxGigabytes);
		set {
			int clamped = Math.Clamp(value, 1, 512);
			if (SetProperty(() => MediaCacheMaxGigabytes, clamped) && Model is not null) {
				Model.MediaCacheMaxBytes = MediaDiskCache.GigabytesToBytes(clamped);
			}
		}
	}

	public bool IsClearingMediaCache {
		get => GetProperty(() => IsClearingMediaCache);
		set => SetProperty(() => IsClearingMediaCache, value);
	}

	protected override void OnInitialized() {
		base.OnInitialized();

		EnsureLanguageSubscribed();
		localizationService.ReloadLanguagePacks();
		initialLanguage = string.IsNullOrWhiteSpace(appSettingsService.Model.Language)
			? AppLanguageCodes.Auto
			: appSettingsService.Model.Language.Trim();
		isLanguageCommitted = false;

		AvailablePostsPerPagePresets = BuildPostsPerPagePresets();
		AvailableCommentsPerPagePresets = BuildCommentsPerPagePresets();
		DialogTitle = localizationService.Format(LocKeys.Settings_DialogTitle, AppConfig.DisplayAppName);

		if (Parameter is string tabName && string.Equals(tabName, "Shortcuts", StringComparison.OrdinalIgnoreCase)) {
			SelectedTabIndex = 1;
		}
		SelectedShortcutScopeFilter = ShortcutScopeFilters[0];
		ReloadDraftFromServices();
		IsPlaygroundVisible = AppConfig.IsPlaygroundUnlocked;
		RaisePropertyChanged(() => HolidayOverride);
	}

	private void ReloadDraftFromServices() {
		Model = mapper.Map<AppSettingsModel>(appSettingsService.Model);
		suppressLanguagePreview = true;
		SelectedLanguage = string.IsNullOrWhiteSpace(Model.Language) ? AppLanguageCodes.Auto : Model.Language.Trim();
		suppressLanguagePreview = false;
		PostsPerPage = AppSettingsModel.NormalizePostsPerPage(Model.PostsPerPage);
		Model.PostsPerPage = PostsPerPage;
		CommentsPerPage = AppSettingsModel.NormalizeCommentsPerPage(Model.CommentsPerPage);
		Model.CommentsPerPage = CommentsPerPage;
		ProxyMode = Model.ProxyMode;
		FileNameTemplate = Model.FileNameTemplate.IsBlank() ? "<id>" : Model.FileNameTemplate;
		EnableMediaCache = Model.EnableMediaCache;
		MediaCacheMaxGigabytes = MediaDiskCache.BytesToGigabytes(Model.MediaCacheMaxBytes);
		VideoControlsState videoSnapshot = new();
		videoControlsService.Parameters.WriteTo(videoSnapshot);
		VideoControls.Apply(videoSnapshot);
		LoadShortcutEditorItems();
	}

	private void LoadShortcutEditorItems() {
		IReadOnlyDictionary<string, ShortcutBindingPair> effective = shortcutService.CreateEffectiveSnapshot();
		allShortcutItems.Clear();
		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			ShortcutBindingPair pair = effective.TryGetValue(def.Id, out ShortcutBindingPair? existing)
				? existing.Clone()
				: def.CreateDefaultPair();
			allShortcutItems.Add(new ShortcutEditorItemViewModel(
				def,
				pair,
				OnShortcutSlotChanged,
				OnOverrideShortcutConflicts,
				OnSwapShortcutConflict));
		}
		RecomputeShortcutConflicts();
		RefreshFilteredShortcuts();
	}

	private void OnShortcutSlotChanged(ShortcutEditorItemViewModel item, ShortcutSlot slot, ShortcutGesture? previous) {
		RecomputeShortcutConflicts();
		if (ShowConflictsOnly) {
			RefreshFilteredShortcuts();
		}
	}

	private void OnOverrideShortcutConflicts(ShortcutEditorItemViewModel source) {
		Dictionary<string, ShortcutBindingPair> map = BuildDraftShortcutMap();
		IReadOnlyList<ShortcutConflict> conflicts = ShortcutService.FindConflicts(map);
		List<ShortcutConflict> mine = conflicts.Where(c => c.ActionId == source.Id).ToList();
		foreach (ShortcutConflict conflict in mine) {
			ShortcutEditorItemViewModel? other = allShortcutItems.FirstOrDefault(i => i.Id == conflict.ConflictingActionId);
			other?.SetSlotSilently(conflict.ConflictingSlot, null);
		}
		RecomputeShortcutConflicts();
		RefreshFilteredShortcuts();
	}

	private void OnSwapShortcutConflict(ShortcutEditorItemViewModel source) {
		Dictionary<string, ShortcutBindingPair> map = BuildDraftShortcutMap();
		IReadOnlyList<ShortcutConflict> conflicts = ShortcutService.FindConflicts(map);
		ShortcutConflict? target = conflicts.FirstOrDefault(c => c.ActionId == source.Id && c.Slot == source.LastEditedSlot)
			?? conflicts.FirstOrDefault(c => c.ActionId == source.Id);
		if (target == null) {
			return;
		}
		ShortcutEditorItemViewModel? other = allShortcutItems.FirstOrDefault(i => i.Id == target.ConflictingActionId);
		if (other == null) {
			return;
		}
		ShortcutGesture? previous = target.Slot == ShortcutSlot.Primary
			? source.LastPreviousPrimary
			: source.LastPreviousSecondary;
		other.SetSlotSilently(target.ConflictingSlot, previous);
		RecomputeShortcutConflicts();
		RefreshFilteredShortcuts();
	}

	private Dictionary<string, ShortcutBindingPair> BuildDraftShortcutMap() {
		Dictionary<string, ShortcutBindingPair> map = new(StringComparer.Ordinal);
		foreach (ShortcutEditorItemViewModel item in allShortcutItems) {
			map[item.Id] = item.ToPair();
		}
		return map;
	}

	private void RecomputeShortcutConflicts() {
		Dictionary<string, ShortcutBindingPair> map = BuildDraftShortcutMap();
		IReadOnlyList<ShortcutConflict> conflicts = ShortcutService.FindConflicts(map);
		ILookup<string, ShortcutConflict> byAction = conflicts.ToLookup(c => c.ActionId, StringComparer.Ordinal);

		int conflictedRows = 0;
		foreach (ShortcutEditorItemViewModel item in allShortcutItems) {
			List<ShortcutConflict> list = [.. byAction[item.Id]];
			bool primaryConflict = list.Any(c => c.Slot == ShortcutSlot.Primary);
			bool secondaryConflict = list.Any(c => c.Slot == ShortcutSlot.Secondary);
			string summary = string.Empty;
			if (list.Count > 0) {
				conflictedRows++;
				IEnumerable<string> descriptions = list.Select(c => {
					ShortcutActionDefinition? other = ShortcutRegistry.Find(c.ConflictingActionId);
					string otherTitle = other?.GetLocalizedTitle() ?? c.ConflictingActionId;
					return localizationService.FormatNamed(
						LocKeys.Settings_Shortcuts_ConflictItem,
						("gesture", c.Gesture.ToDisplayString()),
						("title", otherTitle));
				}).Distinct();
				summary = string.Join("; ", descriptions);
			}
			item.ApplyConflictState(primaryConflict, secondaryConflict, summary);
		}

		HasShortcutConflicts = conflictedRows > 0;
		ShortcutConflictBannerText = conflictedRows > 0
			? localizationService.FormatNamed(LocKeys.Settings_Shortcuts_ConflictBanner, ("count", conflictedRows))
			: string.Empty;
		if (!HasShortcutConflicts && ShowConflictsOnly) {
			ShowConflictsOnly = false;
		}
	}

	private void RefreshFilteredShortcuts() {
		ShortcutScope? scopeFilter = SelectedShortcutScopeFilter?.Scope;
		string query = (ShortcutSearchText ?? string.Empty).Trim();

		FilteredShortcutItems.Clear();
		foreach (ShortcutEditorItemViewModel item in allShortcutItems) {
			if (scopeFilter.HasValue && item.Scope != scopeFilter.Value) {
				continue;
			}
			if (ShowConflictsOnly && !item.HasAnyConflict) {
				continue;
			}
			if (query.Length > 0) {
				string englishScope = ShortcutRegistry.GetScopeDisplayName(item.Scope);
				bool match = item.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| item.Definition.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| item.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| item.Definition.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| item.ScopeName.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| englishScope.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| (item.Primary?.ToDisplayString().Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
					|| (item.Secondary?.ToDisplayString().Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
				if (!match) {
					continue;
				}
			}
			FilteredShortcutItems.Add(item);
		}
	}

	private DelegateCommand? resetAllShortcutsCommand;
	public IDelegateCommand ResetAllShortcutsCommand => resetAllShortcutsCommand ??= new(ResetAllShortcuts);
	private void ResetAllShortcuts() {
		MessageResult confirm = MessageBoxService.Show(
			localizationService.GetString(LocKeys.Settings_Shortcuts_ResetConfirmMessage),
			localizationService.GetString(LocKeys.Settings_Shortcuts_ResetConfirmTitle),
			MessageButton.YesNo,
			MessageIcon.Question,
			MessageResult.No);
		if (confirm != MessageResult.Yes) {
			return;
		}

		foreach (ShortcutEditorItemViewModel item in allShortcutItems) {
			item.SetSilently(item.Definition.CreateDefaultPair());
		}
		RecomputeShortcutConflicts();
		RefreshFilteredShortcuts();
	}

	private DelegateCommand? exportSettingsPackageCommand;
	public IDelegateCommand ExportSettingsPackageCommand => exportSettingsPackageCommand ??= new(() => ExportPackage(SettingsPackageSections.All));

	private DelegateCommand? exportShortcutsPackageCommand;
	public IDelegateCommand ExportShortcutsPackageCommand => exportShortcutsPackageCommand ??= new(() => ExportPackage(SettingsPackageSections.Shortcuts));

	private void ExportPackage(SettingsPackageSections initialSelection) {
		try {
			SettingsPackageDialog picker = new(isImport: false, SettingsPackageSections.All, initialSelection) {
				Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow,
			};
			if (picker.ShowDialog() != true) {
				return;
			}

			bool shortcutsOnly = picker.SelectedSections == SettingsPackageSections.Shortcuts;
			SaveFileDialogService.Title = localizationService.GetString(LocKeys.Settings_Package_ExportTitle);
			SaveFileDialogService.DefaultExt = "json";
			SaveFileDialogService.DefaultFileName = shortcutsOnly
				? $"YiffBrowser_Shortcuts_{DateTime.Now:yyyy_MM_dd}.json"
				: $"YiffBrowser_Settings_{DateTime.Now:yyyy_MM_dd}.json";
			SaveFileDialogService.Filter = localizationService.GetString(LocKeys.Common_JsonFileFilter);

			if (!SaveFileDialogService.ShowDialog()) {
				return;
			}

			string filePath = SaveFileDialogService.GetFullFileName();
			settingsPackageService.ExportToFile(filePath, picker.SelectedSections);
			MessageBoxService.Show(
				localizationService.Format(LocKeys.Settings_Package_ExportCompleteMessage, filePath),
				localizationService.GetString(LocKeys.Settings_Package_ExportCompleteTitle),
				MessageButton.OK,
				MessageIcon.Information,
				MessageResult.OK);
		} catch (Exception ex) {
			DebugLog.LogHandledException(ex);
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_Package_ExportError), ex);
		}
	}

	private DelegateCommand? importSettingsPackageCommand;
	public IDelegateCommand ImportSettingsPackageCommand => importSettingsPackageCommand ??= new(ImportPackage);

	private void ImportPackage() {
		try {
			OpenFileDialogService.Title = localizationService.GetString(LocKeys.Settings_Package_ImportTitle);
			OpenFileDialogService.Filter = localizationService.GetString(LocKeys.Common_JsonFileFilter);
			if (!OpenFileDialogService.ShowDialog()) {
				return;
			}

			string filePath = OpenFileDialogService.GetFullFileName();
			SettingsPackageModel package = settingsPackageService.LoadFromFile(filePath);
			SettingsPackageSections available = package.GetAvailableSections();

			SettingsPackageDialog picker = new(isImport: true, available, available, Path.GetFileName(filePath)) {
				Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow,
			};
			if (picker.ShowDialog() != true) {
				return;
			}

			string replaceWarning = picker.SelectedListMode == ListImportMode.Replace
				? localizationService.GetString(LocKeys.Settings_Package_ImportReplaceWarning)
				: string.Empty;
			MessageResult confirm = MessageBoxService.Show(
				localizationService.Format(LocKeys.Settings_Package_ImportConfirmMessage, replaceWarning),
				localizationService.GetString(LocKeys.Settings_Package_ImportConfirmTitle),
				MessageButton.YesNo,
				MessageIcon.Question,
				MessageResult.Yes);
			if (confirm != MessageResult.Yes) {
				return;
			}

			SettingsImportSummary summary = settingsPackageService.ImportPackage(package, picker.SelectedSections, picker.SelectedListMode);
			ReloadDraftFromServices();
			initialLanguage = SelectedLanguage;
			MessageBoxService.Show(
				summary.ToDisplayMessage(),
				localizationService.GetString(LocKeys.Settings_Package_ImportCompleteTitle),
				MessageButton.OK,
				MessageIcon.Information,
				MessageResult.OK);
		} catch (Exception ex) {
			DebugLog.LogHandledException(ex);
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_Package_ImportError), ex);
		}
	}

	protected override bool Validate(out string message) {
		if (ProxyMode == ProxyModeType.Custom && string.IsNullOrWhiteSpace(Model.ProxyHost)) {
			message = localizationService.GetString(LocKeys.Settings_Network_ProxyHostRequired);
			return false;
		}

		if (!NameTemplateHandler.ValidateTemplate(FileNameTemplate, out string templateError)) {
			message = templateError;
			return false;
		}

		return base.Validate(out message);
	}

	protected override bool OnConfirmed() {
		try {
			Model.Language = SelectedLanguage;
			Model.PostsPerPage = AppSettingsModel.NormalizePostsPerPage(PostsPerPage);
			Model.CommentsPerPage = AppSettingsModel.NormalizeCommentsPerPage(CommentsPerPage);
			Model.ProxyMode = ProxyMode;
			Model.FileNameTemplate = FileNameTemplate;
			Model.EnableMediaCache = EnableMediaCache;
			Model.MediaCacheMaxBytes = MediaDiskCache.GigabytesToBytes(MediaCacheMaxGigabytes);
			Model.MediaMemoryLimitMegabytes = Math.Clamp(Model.MediaMemoryLimitMegabytes, 0, MediaMemoryCache.MaxLimitMegabytes);

			string oldRoot = MediaDiskCache.ResolveRoot(appSettingsService.Model);
			string newRoot = MediaDiskCache.ResolveRoot(Model);
			if (MediaDiskCache.IsNestedCachePath(oldRoot, newRoot)) {
				MessageBoxService.Show(
					localizationService.GetString(LocKeys.Settings_Storage_CacheFolderNestedError),
					localizationService.GetString(LocKeys.Settings_Storage_CacheFolderTitle),
					MessageButton.OK,
					MessageIcon.Warning,
					MessageResult.OK);
				return false;
			}

			if (MediaDiskCache.ShouldOfferMigration(oldRoot, newRoot)) {
				MessageResult move = MessageBoxService.Show(
					localizationService.Format(LocKeys.Settings_Storage_MigrateCacheMessage, newRoot),
					localizationService.GetString(LocKeys.Settings_Storage_MigrateCacheTitle),
					MessageButton.YesNo,
					MessageIcon.Question,
					MessageResult.No);
				if (move == MessageResult.Yes) {
					System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
					try {
						RunWithResponsiveUi(() => MediaDiskCache.Migrate(oldRoot, newRoot));
					} finally {
						System.Windows.Input.Mouse.OverrideCursor = null;
					}
				}
			}

			mapper.Map(Model, appSettingsService.Model);
			appSettingsService.Model.Language = SelectedLanguage;
			isLanguageCommitted = true;
			initialLanguage = SelectedLanguage;
			ShortcutSettingsModel draftShortcuts = ShortcutService.ExtractOverrides(BuildDraftShortcutMap());
			shortcutService.ApplyOverrides(draftShortcuts, saveSettings: false);
			appSettingsService.SaveSettings();
			localizationService.ApplyLanguage(SelectedLanguage, persist: false);
			VideoControlsState updatedVideoControls = new();
			VideoControls.WriteTo(updatedVideoControls);
			videoControlsService.Parameters.Apply(updatedVideoControls);
			eventAggregator.GetEvent<AppSettingsChangedEvent>().Publish(new AppSettingsChangedEventArgs(appSettingsService.Model));
			if (appSettingsService.Model.EnableMediaCache) {
				BitmapCacheService.BackfillDisk();
				VideoCacheService.BackfillDisk();
			}
			MediaMemoryCache.Trim();

			NetCode.CreateNewClient();
			MediaDownloadService.ResetClient();
			downloadService.RecreateHttpClient();
			downloadService.ApplyConcurrencyLimit();

			return true;
		} catch (Exception ex) {
			DebugLog.LogHandledException(ex);
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_SaveError), ex);
			return false;
		}
	}

	private void RefreshFileNameTemplateState() {
		bool isValid = NameTemplateHandler.ValidateTemplate(FileNameTemplate, out string errorMessage);
		HasFileNameTemplateError = !isValid;
		FileNameTemplateError = isValid ? string.Empty : errorMessage;
		FileNameTemplatePreview = isValid
			? NameTemplateHandler.GeneratePreviewFilename(FileNameTemplate)
			: string.Empty;
	}



	private static void RunWithResponsiveUi(Action work) {
		System.Windows.Threading.DispatcherFrame frame = new();
		Exception? error = null;
		_ = Task.Run(() => {
			try {
				work();
			} catch (Exception ex) {
				error = ex;
			} finally {
				frame.Continue = false;
			}
		});
		System.Windows.Threading.Dispatcher.PushFrame(frame);
		if (error != null) {
			System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
		}
	}

	private DelegateCommand? switchStorageModeCommand;
	public IDelegateCommand SwitchStorageModeCommand => switchStorageModeCommand ??= new(SwitchStorageMode, () => CanSwitchStorageMode);

	private void SwitchStorageMode() {
		if (!AppFolderConfig.CanSwitchStorageMode(out string unavailableReason)) {
			MessageBoxService.Show(
				unavailableReason,
				localizationService.GetString(LocKeys.Settings_Storage_ModeDialogTitle),
				MessageButton.OK,
				MessageIcon.Information,
				MessageResult.OK);
			return;
		}

		if (!Validate(out string validationError)) {
			ShowErrorDialog(validationError);
			return;
		}

		bool targetPortable = !AppFolderConfig.IsPortableMode;
		string targetModeName = targetPortable
			? localizationService.GetString(LocKeys.Settings_Storage_ModeNamePortable)
			: localizationService.GetString(LocKeys.Settings_Storage_ModeNameStandard);
		string currentDataRoot = AppFolderConfig.TargetFolder;
		string targetDataRoot = targetPortable ? AppFolderConfig.PortableTargetFolder : AppFolderConfig.StandardTargetFolder;

		MessageResult choice = MessageBoxService.Show(
			localizationService.FormatNamed(
				LocKeys.Settings_Storage_SwitchConfirmMessage,
				("mode", targetModeName),
				("current", currentDataRoot),
				("target", targetDataRoot)),
			localizationService.GetString(LocKeys.Settings_Storage_SwitchConfirmTitle),
			MessageButton.YesNoCancel,
			MessageIcon.Question,
			MessageResult.Yes);

		if (choice is not (MessageResult.Yes or MessageResult.No)) {
			return;
		}

		if (!OnConfirmed()) {
			return;
		}

		bool copyData = choice == MessageResult.Yes;
		AppFolderConfig.ScheduleStorageModeSwitch(targetPortable, copyData, Environment.ProcessPath);
		hostDialogWindow?.Close();
		_ = application.Dispatcher.BeginInvoke(application.TotalShutdown);
	}

	private DelegateCommand? openMediaCacheFolderCommand;
	public IDelegateCommand OpenMediaCacheFolderCommand => openMediaCacheFolderCommand ??= new(OpenMediaCacheFolder);
	private void OpenMediaCacheFolder() {
		try {
			string root = MediaDiskCache.ResolveRoot(Model);
			string savedRoot = MediaDiskCache.ResolveRoot(appSettingsService.Model);
			if (!Directory.Exists(root)) {
				if (string.Equals(root, savedRoot, StringComparison.OrdinalIgnoreCase)) {
					Directory.CreateDirectory(root);
				} else {
					MessageBoxService.Show(
						localizationService.Format(LocKeys.Settings_Storage_CacheFolderMissing, root),
						localizationService.GetString(LocKeys.Settings_Storage_CacheFolderTitle),
						MessageButton.OK,
						MessageIcon.Information,
						MessageResult.OK);
					return;
				}
			}
			root.OpenPathInSystemDefault();
		} catch (Exception ex) {
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_Storage_CacheFolderOpenError), ex);
		}
	}

	private AsyncCommand? clearMediaCacheCommand;
	public IDelegateCommand ClearMediaCacheCommand => clearMediaCacheCommand ??= new(ClearMediaCache, CanClearMediaCache);
	private bool CanClearMediaCache() => !IsClearingMediaCache;

	private async Task ClearMediaCache() {
		if (!CanClearMediaCache()) {
			return;
		}

		string root = MediaDiskCache.ResolveRoot(appSettingsService.Model);
		string pending = MediaDiskCache.ResolveRoot(Model);
		string pendingNote = string.Equals(root, pending, StringComparison.OrdinalIgnoreCase)
			? string.Empty
			: localizationService.Format(LocKeys.Settings_Storage_ClearCachePendingNote, root);
		MessageResult confirm = MessageBoxService.Show(
			localizationService.FormatNamed(
				LocKeys.Settings_Storage_ClearCacheConfirmMessage,
				("path", root),
				("note", pendingNote)),
			localizationService.GetString(LocKeys.Settings_Storage_ClearCacheConfirmTitle),
			MessageButton.YesNo,
			MessageIcon.Warning,
			MessageResult.No);
		if (confirm != MessageResult.Yes) {
			return;
		}

		IsClearingMediaCache = true;
		clearMediaCacheCommand?.RaiseCanExecuteChanged();
		try {
			MediaCacheClearResult result = await Task.Run(() => MediaDiskCache.Clear(root));
			MediaMemoryCache.ReleaseUnused();
			string summary = result.Skipped == 0
				? localizationService.FormatNamed(LocKeys.Settings_Storage_ClearCacheSuccess, ("deleted", result.Deleted))
				: localizationService.FormatNamed(
					LocKeys.Settings_Storage_ClearCacheSuccessWithSkipped,
					("deleted", result.Deleted),
					("skipped", result.Skipped));
			MessageBoxService.Show(summary, localizationService.GetString(LocKeys.Settings_Storage_ClearCacheTitle), MessageButton.OK, MessageIcon.Information, MessageResult.OK);
		} catch (Exception ex) {
			MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_Storage_ClearCacheError), ex);
		} finally {
			IsClearingMediaCache = false;
			clearMediaCacheCommand?.RaiseCanExecuteChanged();
		}
	}

	private AsyncCommand? generateDiagnosticsFileCommand;
	public IDelegateCommand GenerateDiagnosticsFileCommand => generateDiagnosticsFileCommand ??= new(GenerateDiagnosticsFile, CanGenerateDiagnosticsFile);
	private async Task GenerateDiagnosticsFile() {
		if (CanGenerateDiagnosticsFile()) {
			SaveFileDialogService.Title = localizationService.GetString(LocKeys.Settings_About_DiagnosticsDialogTitle);
			SaveFileDialogService.DefaultExt = "zip";
			SaveFileDialogService.DefaultFileName = $"Diagnostics Info - {AppConfig.DisplayAppName} - {DateTime.Now:yyyy_MM_dd HH_mm_ss}.zip";
			SaveFileDialogService.Filter = localizationService.GetString(LocKeys.Common_ZipFileFilter);

			if (!SaveFileDialogService.ShowDialog()) {
				return;
			}

			string filePath = SaveFileDialogService.GetFullFileName();

			IsGeneratingDiagnosticsFile = true;
			generateDiagnosticsFileCommand?.RaiseCanExecuteChanged();
			Stopwatch stopwatch = Stopwatch.StartNew();
			try {
				await Task.Run(() => {
					DiagnosticsService.CreateDiagnosticsZip(application, stopwatch, new DiagnosticsService.Parameter(
						ZipPath: filePath,
						Folders: [
							new DiagnosticsService.Folder(AppFolderConfig.LoggingFolder, SearchOption:
							SearchOption.AllDirectories, CutOffTimeSpan: TimeSpan.FromDays(30)),
							new DiagnosticsService.Folder(AppFolderConfig.DebugFolder, SearchOption:
							SearchOption.AllDirectories, CutOffTimeSpan: TimeSpan.FromDays(30)),
							new DiagnosticsService.Folder(AppFolderConfig.DataFolder, SearchOption:
							SearchOption.AllDirectories),
						]
					));
				});

				filePath.OpenPathInSystemDefault();
			} catch (Exception ex) {
				MessageBoxService.ShowError(localizationService.GetString(LocKeys.Settings_About_DiagnosticsError), ex);
				DebugLog.LogHandledException(ex);
			} finally {
				stopwatch.Stop();
				IsGeneratingDiagnosticsFile = false;
				generateDiagnosticsFileCommand?.RaiseCanExecuteChanged();
			}
		}
	}
	private bool CanGenerateDiagnosticsFile() => !IsGeneratingDiagnosticsFile;
}

public sealed record PostsPerPagePreset(int Value, string Label);
