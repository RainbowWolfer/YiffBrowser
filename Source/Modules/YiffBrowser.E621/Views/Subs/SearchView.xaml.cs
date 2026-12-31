using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.ViewModelServices;
using RW.Common.Helpers;
using RW.Common.WPF.Models;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class SearchView : UserControl {
	public static readonly DependencyProperty IsTabEditHostProperty = DependencyProperty.Register(
		nameof(IsTabEditHost),
		typeof(bool),
		typeof(SearchView),
		new PropertyMetadata(false, OnIsTabEditHostChanged));

	public bool IsTabEditHost {
		get => (bool)GetValue(IsTabEditHostProperty);
		set => SetValue(IsTabEditHostProperty, value);
	}

	private static void OnIsTabEditHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is SearchView view && view.DataContext is SearchViewModel vm) {
			vm.IsTabEditHost = (bool)e.NewValue;
		}
	}

	public SearchView() {
		InitializeComponent();
		DataContextChanged += (_, _) => {
			if (DataContext is SearchViewModel vm) {
				vm.IsTabEditHost = IsTabEditHost;
			}
		};
	}

	private void NewPresetBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Enter && DataContext is SearchViewModel vm && vm.AddQuickPresetCommand.CanExecute(null)) {
			vm.AddQuickPresetCommand.Execute(null);
			e.Handled = true;
		}
	}
}

internal class SearchViewModel(IEventAggregator eventAggregator) : E621ViewModelBase, IDisposable {
	private SubscriptionToken? themeToken;
	private bool presetsSubscribed;
	private bool subscriptionsSubscribed;
	private int suppressPresetReload;

	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();

	public IUIObjectService<ListBox> MainListBoxService => GetService<ITypedUIObjectService>(nameof(MainListBoxService)).As<ListBox>();
	public IUIObjectService<TextBoxExtend> SearchBoxService => GetService<ITypedUIObjectService>(nameof(SearchBoxService)).As<TextBoxExtend>();

	public TagsSearchService TagsSearchService { get; } = new();

	public ObservableCollection<QuickTagsItem> QuickTagsItems { get; } = [];

	public bool HasQuickTags => QuickTagsItems.Count > 0;

	public bool IsQuickPresetsOpen {
		get => GetProperty(() => IsQuickPresetsOpen);
		set {
			if (SetProperty(() => IsQuickPresetsOpen, value) && !value) {
				IsManagingPresets = false;
			}
		}
	}

	public bool IsManagingPresets {
		get => GetProperty(() => IsManagingPresets);
		set {
			if (SetProperty(() => IsManagingPresets, value)) {
				RaisePropertyChanged(() => IsBrowsingPresets);
			}
		}
	}

	public bool IsBrowsingPresets => !IsManagingPresets;

	public string NewPresetName {
		get => GetProperty(() => NewPresetName);
		set => SetProperty(() => NewPresetName, value);
	}

	public string NewPresetTags {
		get => GetProperty(() => NewPresetTags);
		set {
			SetProperty(() => NewPresetTags, value);
			addQuickPresetCommand?.RaiseCanExecuteChanged();
		}
	}

	public bool CanSaveCurrentAsPreset => !string.IsNullOrWhiteSpace(TagsSearchService.SearchText);

	public E621API? Api { get; private set; }

	private E621MainViewModel? parentViewModel;
	private bool isTabEditHost;
	private PostTabItem? editingTab;

	public bool IsTabEditHost {
		get => isTabEditHost;
		set {
			if (isTabEditHost == value) {
				return;
			}

			isTabEditHost = value;
			RegisterWithParent();
		}
	}

	public PostTabItem? EditingTab {
		get => editingTab;
		private set {
			if (ReferenceEquals(editingTab, value)) {
				return;
			}

			editingTab = value;
			RaisePropertyChanged(() => EditingTab);
			RaisePropertyChanged(() => IsEditingTab);
			RaisePropertyChanged(() => EditingTabTitle);
			RaisePropertyChanged(() => SubmitToolTip);
			RaisePropertyChanged(() => SubmitIcon);
		}
	}

	public bool IsEditingTab => editingTab != null;

	public string EditingTabTitle => editingTab?.Title ?? string.Empty;

	public string SubmitToolTip => LocalizationService.Instance.GetString(
		IsEditingTab ? LocKeys.E621_Search_UpdateTabTagsToolTip : LocKeys.E621_Search_SearchToolTip);

	public IconNameEnum SubmitIcon => IsEditingTab ? IconNameEnum.Checkmark_Regular : IconNameEnum.Search_Regular;

	public void BeginEditTab(PostTabItem tab) {
		EditingTab = tab;
		IsQuickPresetsOpen = false;
		Prefill(tab.Tags);
	}

	public void ClearEditTab() {
		EditingTab = null;
		IsQuickPresetsOpen = false;
	}

	private DelegateCommand? cancelEditTabCommand;
	public ICommand CancelEditTabCommand => cancelEditTabCommand ??= new DelegateCommand(() => {
		IsQuickPresetsOpen = false;
		parentViewModel?.CloseEditTabTagsPopup();
	});

	protected override void OnInitialize() {
		Api = E621API.GetAPI(ViewParameter.ModuleType);
		TagsSearchService.Api = Api;
		TagsSearchService.PropertyChanged -= TagsSearchService_PropertyChanged;
		TagsSearchService.PropertyChanged += TagsSearchService_PropertyChanged;

		themeToken ??= eventAggregator.GetEvent<ThemeChangedEvent>().Subscribe(OnThemeChanged);
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (!presetsSubscribed) {
			presetsSubscribed = true;
			QuickSearchPresetsService.Instance.Changed += OnPresetsChanged;
		}
		if (!subscriptionsSubscribed && ViewParameter != null) {
			subscriptionsSubscribed = true;
			SubscriptionService.Get(ViewParameter.ModuleType).Changed += OnSubscriptionsChanged;
		}

		ReloadQuickPresets();
		RaiseSubscribeQueryProperties();
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RaisePropertyChanged(() => SubmitToolTip);
		RaiseSubscribeQueryProperties();
		foreach (QuickTagsItem item in QuickTagsItems) {
			item.RefreshLocalization();
		}
	}

	public void Dispose() {
		TagsSearchService.CancelLoading();
		TagsSearchService.PropertyChanged -= TagsSearchService_PropertyChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (themeToken != null) {
			eventAggregator.GetEvent<ThemeChangedEvent>().Unsubscribe(themeToken);
			themeToken = null;
		}
		if (presetsSubscribed) {
			presetsSubscribed = false;
			QuickSearchPresetsService.Instance.Changed -= OnPresetsChanged;
		}
		if (subscriptionsSubscribed && ViewParameter != null) {
			subscriptionsSubscribed = false;
			SubscriptionService.Get(ViewParameter.ModuleType).Changed -= OnSubscriptionsChanged;
		}
	}

	private void OnSubscriptionsChanged(object? sender, EventArgs e) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			RaiseSubscribeQueryProperties();
		} else {
			_ = dispatcher.BeginInvoke(RaiseSubscribeQueryProperties);
		}
	}

	public bool IsCurrentQuerySubscribed =>
		ViewParameter != null
		&& !string.IsNullOrWhiteSpace(TagsSearchService.SearchText)
		&& SubscriptionService.Get(ViewParameter.ModuleType).FindByQuery(TagsSearchService.SearchText, null) != null;

	public IconNameEnum SubscribeQueryIcon =>
		IsCurrentQuerySubscribed ? IconNameEnum.Rss_Filled : IconNameEnum.Rss_Regular;

	public string SubscribeQueryToolTip =>
		LocalizationService.Instance.GetString(IsCurrentQuerySubscribed
			? LocKeys.E621_Search_UnsubscribeCurrentQueryToolTip
			: LocKeys.E621_Search_SubscribeCurrentQueryToolTip);

	private DelegateCommand? toggleSubscribeCurrentQueryCommand;
	public ICommand ToggleSubscribeCurrentQueryCommand => toggleSubscribeCurrentQueryCommand ??= new DelegateCommand(
		() => {
			if (ViewParameter == null || string.IsNullOrWhiteSpace(TagsSearchService.SearchText)) {
				return;
			}
			string[] tokens = TagsSearchService.SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (tokens.Length == 0) {
				return;
			}
			SubscriptionService subSvc = SubscriptionService.Get(ViewParameter.ModuleType);
			(SubscriptionItemState? created, bool added) = subSvc.ToggleQuerySubscription(tokens);
			string label = string.Join(' ', tokens);
			parentViewModel?.ShowToast(LocalizationService.Instance.Format(
				added ? LocKeys.E621_Subscriptions_SubscribedToastFormat : LocKeys.E621_Subscriptions_UnsubscribedToastFormat,
				label));
			if (added && created != null) {
				_ = SubscriptionSyncService.Get(ViewParameter.ModuleType).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [created.Id]);
			}
			RaiseSubscribeQueryProperties();
		},
		() => !string.IsNullOrWhiteSpace(TagsSearchService.SearchText));

	private void RaiseSubscribeQueryProperties() {
		RaisePropertyChanged(() => IsCurrentQuerySubscribed);
		RaisePropertyChanged(() => SubscribeQueryIcon);
		RaisePropertyChanged(() => SubscribeQueryToolTip);
		toggleSubscribeCurrentQueryCommand?.RaiseCanExecuteChanged();
	}

	private void TagsSearchService_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(TagsSearchService.SearchText)) {
			RaisePropertyChanged(() => CanSaveCurrentAsPreset);
			saveCurrentPresetCommand?.RaiseCanExecuteChanged();
			RaiseSubscribeQueryProperties();
		}
	}

	private void OnPresetsChanged(object? sender, EventArgs e) {
		if (suppressPresetReload > 0) {
			return;
		}

		ReloadQuickPresets();
	}

	private void ReloadQuickPresets() {
		QuickTagsItems.Clear();
		foreach (QuickSearchPresetState state in QuickSearchPresetsService.Instance.EnsureLoaded()) {
			QuickTagsItems.Add(new QuickTagsItem(state, NotifyPresetEdited));
		}

		RaisePropertyChanged(() => HasQuickTags);
	}

	private void NotifyPresetEdited() {
		suppressPresetReload++;
		try {
			QuickSearchPresetsService.Instance.NotifyEdited();
		} finally {
			suppressPresetReload--;
		}
	}

	private void OnThemeChanged(ThemeChangedEventArgs args) {
		foreach (object? item in MainListBoxService.Object.Items) {
			if (MainListBoxService.Object.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem listBoxItem
				&& RW.Common.WPF.Helpers.ViewHelper.FindChild<SearchTagItemControl>(listBoxItem) is SearchTagItemControl control
			) {
				control.Refresh();
			}
		}
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);
		this.parentViewModel = (E621MainViewModel?)parentViewModel;
		RegisterWithParent();
	}

	private void RegisterWithParent() {
		if (parentViewModel == null) {
			return;
		}

		if (isTabEditHost) {
			if (ReferenceEquals(parentViewModel.SearchPopupViewModel, this)) {
				parentViewModel.SearchPopupViewModel = null;
			}
			parentViewModel.EditTabSearchPopupViewModel = this;
		} else {
			parentViewModel.SearchPopupViewModel = this;
		}
	}

	private DelegateCommand? loadedCommand;
	public IDelegateCommand LoadedCommand => loadedCommand ??= new(Loaded);
	private void Loaded() {
		if (SearchBoxService?.Object is { IsVisible: true }) {
			SearchBoxService.Focus();
		}
	}

	public ICommand SubmitCommand => field ??= new DelegateCommand(Submit);
	private void Submit() {
		string[] tags = TagsSearchService.GetSearchTags();
		IsQuickPresetsOpen = false;
		if (editingTab is { } target) {
			parentViewModel?.ReplaceTabTags(target, tags);
		} else {
			parentViewModel?.SearchSubmit(tags);
		}
	}

	public ICommand FeelingLuckyCommand => field ??= new DelegateCommand(FeelingLucky);
	private void FeelingLucky() {
		string[] tags = TagsSearchService.GetSearchTags()
			.Where(t => !t.StartsWith("order:", StringComparison.OrdinalIgnoreCase))
			.Append("order:random")
			.ToArray();
		IsQuickPresetsOpen = false;
		if (editingTab is { } target) {
			parentViewModel?.ReplaceTabTags(target, tags);
		} else {
			parentViewModel?.SearchSubmit(tags);
		}
	}

	public ICommand OnSearchTextSelectionChangedCommand => field ??= new DelegateCommand<RoutedEventArgs>(_ => {
		TagsSearchService.OnSearchTextSelectionChanged();
	});

	public ICommand OnSearchTextBoxPreviewKeyDownCommand => field ??= new DelegateCommand<CommandEventArgs>(OnSearchTextBoxPreviewKeyDown);
	private void OnSearchTextBoxPreviewKeyDown(CommandEventArgs args) {
		if (args.TryGetArgs(out KeyEventArgs? e)) {
			ListBox mainListBox = MainListBoxService.Object;
			if (e.Key == Key.Up && mainListBox.Items.IsNotEmpty()) {
				mainListBox.SelectedIndex = NumberHelper.Clamp(mainListBox.SelectedIndex - 1, 0, mainListBox.Items.Count - 1);
				e.Handled = true;
			} else if (e.Key == Key.Down && mainListBox.Items.IsNotEmpty()) {
				mainListBox.SelectedIndex = NumberHelper.Clamp(mainListBox.SelectedIndex + 1, 0, mainListBox.Items.Count - 1);
				e.Handled = true;
			} else if (e.Key == Key.Enter) {
				if (TagsSearchService.SelectedItem != null) {
					HandleItem(TagsSearchService.SelectedItem);
				} else {
					Submit();
				}
				e.Handled = true;
			} else if (e.Key == Key.Escape) {
				if (IsQuickPresetsOpen) {
					IsQuickPresetsOpen = false;
					e.Handled = true;
				} else if (TagsSearchService.SelectedItem != null) {
					mainListBox.UnselectAll();
					e.Handled = true;
				} else if (IsEditingTab) {
					parentViewModel?.CloseEditTabTagsPopup();
					e.Handled = true;
				} else {
					parentViewModel?.SearchPopupService?.Object?.Hide();
					e.Handled = true;
				}
			}
		}
	}

	public ICommand HandleItemCommand => field ??= new DelegateCommand<SearchTagItem?>(HandleItem);
	private async void HandleItem(SearchTagItem? item) {
		if (item is null) {
			return;
		}

		string tag = item.AutoComplete.Name ?? string.Empty;
		TagsSearchService.ReplaceCurrentWord(tag);
		string snapshotText = TagsSearchService.SearchText;

		FocusSearchBox();

		try {
			// Delay slightly so double-clicking does not cause popup to lose focus and auto close prematurely.
			await Task.Delay(100);
			if (TagsSearchService.SearchText == snapshotText) {
				TagsSearchService.AutoCompletes.Clear();
			}
		} catch {
		}
	}

	public void Prefill(string[]? tags) {
		TagsSearchService.PrefillTags(tags);
		MoveCaretToEnd();
	}

	private void MoveCaretToEnd() {
		void Apply() {
			TagsSearchService.PutSelectionAtTheEnd();
			TextBoxExtend? box = SearchBoxService.Object;
			if (box == null) {
				return;
			}

			box.Focus();
			Keyboard.Focus(box);
			box.CaretIndex = TagsSearchService.SearchText.Length;
			box.SelectionLength = 0;
		}

		DispatcherService.Dispatcher.BeginInvoke(Apply, DispatcherPriority.Loaded);
		DispatcherService.Dispatcher.BeginInvoke(Apply, DispatcherPriority.Input);
	}

	public ICommand OnSearchTextBoxLoadedCommand => field ??= new DelegateCommand(OnSearchTextBoxLoaded);
	private void OnSearchTextBoxLoaded() => FocusSearchBox();

	public void FocusSearchBox() => DispatcherService?.Dispatcher.BeginInvoke(() => {
		if (SearchBoxService?.Object is { IsVisible: true }) {
			SearchBoxService.Focus();
		}
	}, DispatcherPriority.Loaded);

	private DelegateCommand? openSearchPanelCommand;
	public IDelegateCommand OpenSearchPanelCommand => openSearchPanelCommand ??= new(OpenSearchPanel);
	private void OpenSearchPanel() {
		IsQuickPresetsOpen = false;
		parentViewModel?.ShowSearchPanel();
	}

	private DelegateCommand? openSearchHistoryPanelCommand;
	public IDelegateCommand OpenSearchHistoryPanelCommand => openSearchHistoryPanelCommand ??= new(OpenSearchHistoryPanel);
	private void OpenSearchHistoryPanel() {
		IsQuickPresetsOpen = false;
		parentViewModel?.ShowSearchHistoryPanel();
	}

	private DelegateCommand<QuickTagsItem?>? quickTagsCommand;
	public IDelegateCommand QuickTagsCommand => quickTagsCommand ??= new(item => {
		if (item == null) {
			return;
		}

		TagsSearchService.SearchText = QuickSearchPresetsService.MergeIntoSearchText(TagsSearchService.SearchText, item.Tags);
		MoveCaretToEnd();
	});

	private DelegateCommand<QuickTagsItem?>? quickSearchNowCommand;
	public IDelegateCommand QuickSearchNowCommand => quickSearchNowCommand ??= new(item => {
		if (item == null) {
			return;
		}

		string[] tags = TagMatcher.SplitTokens(item.Tags);
		if (tags.Length == 0) {
			return;
		}

		IsQuickPresetsOpen = false;
		if (editingTab is { } target) {
			parentViewModel?.ReplaceTabTags(target, tags);
		} else {
			parentViewModel?.SearchSubmit(tags);
		}
	});

	private DelegateCommand? saveCurrentPresetCommand;
	public IDelegateCommand SaveCurrentPresetCommand => saveCurrentPresetCommand ??= new(SaveCurrentPreset, () => CanSaveCurrentAsPreset);
	private void SaveCurrentPreset() {
		string normalized = QuickSearchPresetsService.NormalizeTags(TagsSearchService.SearchText);
		if (normalized.Length == 0) {
			return;
		}

		QuickSearchPresetsService.Instance.Add(string.Empty, normalized);
		parentViewModel?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Search_SavedPresetToast, normalized));
	}

	private DelegateCommand? addQuickPresetCommand;
	public IDelegateCommand AddQuickPresetCommand => addQuickPresetCommand ??= new(AddQuickPreset, () => !string.IsNullOrWhiteSpace(NewPresetTags));
	private void AddQuickPreset() {
		if (QuickSearchPresetsService.Instance.Add(NewPresetName, NewPresetTags) != null) {
			NewPresetName = string.Empty;
			NewPresetTags = string.Empty;
		}
	}

	private DelegateCommand<QuickTagsItem?>? deleteQuickPresetCommand;
	public IDelegateCommand DeleteQuickPresetCommand => deleteQuickPresetCommand ??= new(item => {
		if (item != null) {
			QuickSearchPresetsService.Instance.Remove(item.State);
		}
	});

	private DelegateCommand<QuickTagsItem?>? moveQuickPresetUpCommand;
	public IDelegateCommand MoveQuickPresetUpCommand => moveQuickPresetUpCommand ??= new(item => {
		if (item != null) {
			QuickSearchPresetsService.Instance.Move(item.State, -1);
		}
	});

	private DelegateCommand<QuickTagsItem?>? moveQuickPresetDownCommand;
	public IDelegateCommand MoveQuickPresetDownCommand => moveQuickPresetDownCommand ??= new(item => {
		if (item != null) {
			QuickSearchPresetsService.Instance.Move(item.State, 1);
		}
	});

	private DelegateCommand? resetQuickPresetsCommand;
	public IDelegateCommand ResetQuickPresetsCommand => resetQuickPresetsCommand ??= new(() => {
		QuickSearchPresetsService.Instance.ResetDefaults();
	});

	private DelegateCommand? finishManagingPresetsCommand;
	public IDelegateCommand FinishManagingPresetsCommand => finishManagingPresetsCommand ??= new(() => {
		IsManagingPresets = false;
	});
}

public class SearchTagItem : BindableBase {
	public E621AutoComplete AutoComplete { get; }

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}

	public SearchTagItem(E621AutoComplete autoComplete) {
		AutoComplete = autoComplete;
		IsSelected = false;
	}
}

public enum PostSearch {
	None,
	URL,
	PostID,
}

public class QuickTagsItem : BindableBase {
	private readonly Action? onEdited;

	public QuickTagsItem() : this(new QuickSearchPresetState(), null) { }

	public QuickTagsItem(QuickSearchPresetState state, Action? onEdited) {
		State = state;
		this.onEdited = onEdited;
	}

	public QuickSearchPresetState State { get; }

	public string Name {
		get => State.Name;
		set {
			string next = value ?? string.Empty;
			if (string.Equals(State.Name, next, StringComparison.Ordinal)) {
				return;
			}

			State.Name = next;
			RaisePropertyChanged(() => Name);
			RaisePropertyChanged(() => DisplayName);
			RaisePropertyChanged(() => HasDistinctTags);
			onEdited?.Invoke();
		}
	}

	public string Tags {
		get => State.Tags;
		set {
			string next = value ?? string.Empty;
			if (string.Equals(State.Tags, next, StringComparison.Ordinal)) {
				return;
			}

			State.Tags = next;
			RaisePropertyChanged(() => Tags);
			RaisePropertyChanged(() => DisplayName);
			RaisePropertyChanged(() => HasDistinctTags);
			onEdited?.Invoke();
		}
	}

	public string DisplayName => string.IsNullOrWhiteSpace(Name)
		? Tags
		: ResolveDefaultPresetDisplayName(Name, Tags) ?? Name;

	public void RefreshLocalization() => RaisePropertyChanged(() => DisplayName);

	private static string? ResolveDefaultPresetDisplayName(string name, string tags) => (name.Trim(), tags.Trim()) switch {
		("Hot", "order:rank") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_Hot),
		("Top Score", "order:score") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_TopScore),
		("Most Favorited", "order:favcount") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_MostFavorited),
		("Random", "order:random") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_Random),
		("Videos (WEBM)", "type:webm") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_VideosWebm),
		("Animated (GIF)", "type:gif") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_AnimatedGif),
		("Safe", "rating:s") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_Safe),
		("High Score", "score:>=100") => LocalizationService.Instance.GetString(LocKeys.E621_Search_DefaultPreset_HighScore),
		_ => null,
	};

	public bool HasDistinctTags => !string.IsNullOrWhiteSpace(Name)
		&& !string.IsNullOrWhiteSpace(Tags)
		&& !string.Equals(Name.Trim(), Tags.Trim(), StringComparison.OrdinalIgnoreCase);
}
