using DevExpress.Mvvm;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class ClosedTabsPanel : UserControl {
	public ClosedTabsPanel() => InitializeComponent();
}

[DockPanelID(nameof(ClosedTabsPanelItem), remainInstance: true)]
internal class ClosedTabsPanelItem : DockPanelItemBase<ClosedTabsPanel> {
	public ClosedTabsPanelItem() {
		SetLocalizedName(LocKeys.E621_Dock_Panels_ClosedTabs);
		Icon = IconNameEnum.ArrowUndo_Regular;
	}

	public override void Focus() {
		base.Focus();
		if (Content.DataContext is ClosedTabsPanelViewModel vm) {
			vm.RefreshCommand.Execute(null);
		}
	}
}

internal class ClosedTabsPanelViewModel : DockPanelViewModelBase<ClosedTabsPanelItem> {

	public ObservableCollection<ClosedTabGridRow> RecordList { get; } = [];

	public string FilterQuery {
		get => GetProperty(() => FilterQuery) ?? string.Empty;
		set {
			string next = value ?? string.Empty;
			if (SetProperty(() => FilterQuery, next)) {
				if (PageIndex != 1) {
					SetProperty(() => PageIndex, 1);
				}
				Refresh();
			}
		}
	}

	public bool HasAnyClosedTabs { get; private set; }
	public bool HasRecords => RecordList.Count > 0;
	public string ClearConfirmText => LocalizationService.Instance.Format(
		LocKeys.E621_ClosedTabsPanel_ClearConfirmFormat,
		totalUnfilteredCount);

	private int totalUnfilteredCount;

	public int MaxPageCount {
		get => GetProperty(() => MaxPageCount);
		set => SetProperty(() => MaxPageCount, value);
	}

	public int PageIndex {
		get => GetProperty(() => PageIndex);
		set {
			SetProperty(() => PageIndex, value);
			Refresh();
		}
	}

	private const int PageSize = 50;
	private bool isListening;

	protected override void OnInitialized() {
		base.OnInitialized();
		EnsureListening();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		PageIndex = 1;
	}

	public override void Dispose() {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (isListening) {
			MainViewModel.RecentClosedTabsChanged -= MainViewModel_RecentClosedTabsChanged;
			isListening = false;
		}

		base.Dispose();
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		foreach (ClosedTabGridRow row in RecordList) {
			row.RefreshLocalization();
		}
		RaisePropertyChanged(() => ClearConfirmText);
	}

	private void EnsureListening() {
		if (isListening) {
			return;
		}

		MainViewModel.RecentClosedTabsChanged += MainViewModel_RecentClosedTabsChanged;
		isListening = true;
	}

	private void MainViewModel_RecentClosedTabsChanged(object? sender, EventArgs e) => Refresh();

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(Refresh);
	private void Refresh() {
		EnsureListening();

		List<ClosedTabGridRow> allRows = MainViewModel.GetClosedTabGridRows();
		totalUnfilteredCount = allRows.Count;
		HasAnyClosedTabs = totalUnfilteredCount > 0;

		string query = FilterQuery.Trim();
		if (query.Length > 0) {
			allRows = allRows
				.Where(r => r.Summary.Contains(query, StringComparison.OrdinalIgnoreCase)
					|| r.Links.Any(l => l.Text.Contains(query, StringComparison.OrdinalIgnoreCase)))
				.ToList();
		}

		int total = allRows.Count;
		MaxPageCount = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));

		int page = Math.Clamp(PageIndex <= 0 ? 1 : PageIndex, 1, MaxPageCount);
		if (page != PageIndex) {
			SetProperty(() => PageIndex, page);
		}

		RecordList.Clear();
		foreach (ClosedTabGridRow row in allRows.Skip((page - 1) * PageSize).Take(PageSize)) {
			RecordList.Add(row);
		}
		RaisePropertyChanged(() => HasAnyClosedTabs);
		RaisePropertyChanged(() => HasRecords);
		RaisePropertyChanged(() => ClearConfirmText);
		clearAllCommand?.RaiseCanExecuteChanged();
	}

	private DelegateCommand? clearAllCommand;
	public IDelegateCommand ClearAllCommand => clearAllCommand ??= new(() => {
		MainViewModel.ClearClosedTabs();
	}, () => HasAnyClosedTabs);

	private DelegateCommand<ClosedTabGridRow>? restoreBatchCommand;
	public IDelegateCommand RestoreBatchCommand => restoreBatchCommand ??= new(RestoreBatch, CanRestoreBatch);
	private void RestoreBatch(ClosedTabGridRow row) {
		if (CanRestoreBatch(row)) {
			MainViewModel.RestoreClosedBatchCommand.Execute(row.Batch);
		}
	}
	private bool CanRestoreBatch(ClosedTabGridRow row) => row?.Batch is { Tabs.Count: > 0 };

	private DelegateCommand<ClosedTabLink>? openClosedTabCommand;
	public IDelegateCommand OpenClosedTabCommand => openClosedTabCommand ??= new(OpenClosedTab, CanUseClosedTabLink);
	private void OpenClosedTab(ClosedTabLink link) {
		if (CanUseClosedTabLink(link)) {
			MainViewModel.RestoreClosedTabCommand.Execute(link.Record);
		}
	}

	private DelegateCommand<ClosedTabLink>? copyClosedTabCommand;
	public IDelegateCommand CopyClosedTabCommand => copyClosedTabCommand ??= new(CopyClosedTab, CanUseClosedTabLink);
	private void CopyClosedTab(ClosedTabLink link) {
		if (CanUseClosedTabLink(link)) {
			link.Text.CopyToClipboard();
		}
	}

	private DelegateCommand<ClosedTabBatch>? openAllClosedTabsCommand;
	public IDelegateCommand OpenAllClosedTabsCommand => openAllClosedTabsCommand ??= new(OpenAllClosedTabs, CanUseClosedTabBatch);
	private void OpenAllClosedTabs(ClosedTabBatch batch) {
		if (CanUseClosedTabBatch(batch)) {
			MainViewModel.RestoreClosedBatchCommand.Execute(batch);
		}
	}

	private DelegateCommand<ClosedTabBatch>? copyAllClosedTabsCommand;
	public IDelegateCommand CopyAllClosedTabsCommand => copyAllClosedTabsCommand ??= new(CopyAllClosedTabs, CanUseClosedTabBatch);
	private void CopyAllClosedTabs(ClosedTabBatch batch) {
		if (CanUseClosedTabBatch(batch)) {
			string.Join(Environment.NewLine, batch.Tabs.Select(tab => tab.DisplayText)).CopyToClipboard();
		}
	}

	private bool CanUseClosedTabLink(ClosedTabLink link) => link?.Record != null;

	private bool CanUseClosedTabBatch(ClosedTabBatch batch) => batch is { Tabs.Count: > 0 };
}
