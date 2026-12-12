using DevExpress.Mvvm;
using HandyControl.Tools.Extension;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class PoolsPanel : UserControl {
	public PoolsPanel() {
		InitializeComponent();
	}
}

[DockPanelID(nameof(PoolsPanelItem), remainInstance: true)]
internal class PoolsPanelItem : DockPanelItemBase<PoolsPanel> {
	public PoolsPanelItem() {
		Name = "Pools & Sets";
		Icon = "\uE8F1";
	}
}

internal class PoolsPanelViewModel : DockPanelViewModelBase<PoolsPanelItem> {

	private const int PageSize = 25;
	private int loadVersion;

	public ObservableCollection<E621Pool> Pools { get; } = [];
	public ObservableCollection<E621PostSet> Sets { get; } = [];

	public LoadingStatus LoadingStatus { get; } = new();

	public int MaxPageCount {
		get => GetProperty(() => MaxPageCount);
		set => SetProperty(() => MaxPageCount, value);
	}

	public int PageIndex {
		get => GetProperty(() => PageIndex);
		set {
			if (LoadingStatus.ShowLoading) {
				RaisePropertyChanged(() => PageIndex);
				return;
			}

			SetProperty(() => PageIndex, value);
			_ = LoadAsync();
		}
	}

	public int SelectedCatalog {
		get => GetProperty(() => SelectedCatalog);
		set {
			int previous = GetProperty(() => SelectedCatalog);
			SetProperty(() => SelectedCatalog, value);
			if (previous != value) {
				ResetToFirstPageAndLoad();
			}
		}
	}

	public string SearchCondition {
		get => GetProperty(() => SearchCondition) ?? string.Empty;
		set => SetProperty(() => SearchCondition, value);
	}

	protected override void OnInitialized() {
		base.OnInitialized();
		MaxPageCount = 1;
		PageIndex = 1;
	}

	public void ShowCatalog(int catalogIndex) {
		SelectedCatalog = catalogIndex is 0 or 1 ? catalogIndex : 0;
	}

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(() => _ = LoadAsync());

	private DelegateCommand? searchCommand;
	public IDelegateCommand SearchCommand => searchCommand ??= new(ResetToFirstPageAndLoad);

	private void ResetToFirstPageAndLoad() {
		if (PageIndex != 1) {
			PageIndex = 1;
			return;
		}

		_ = LoadAsync();
	}

	private async Task LoadAsync() {
		if (ViewParameter == null) {
			return;
		}

		int version = Interlocked.Increment(ref loadVersion);
		int page = Math.Max(1, PageIndex);
		string query = SearchCondition.Trim();
		E621API api = E621API.GetAPI(ViewParameter.ModuleType);

		LoadingStatus.Initialize("Loading");
		try {
			if (SelectedCatalog == 0) {
				E621Pool[] items = await api.GetPoolsAsync(query, page, PageSize);
				if (version != loadVersion) {
					return;
				}

				Pools.Clear();
				Pools.AddRange(items);
				MaxPageCount = items.Length < PageSize ? Math.Max(1, page) : page + 1;
			} else {
				E621PostSet[] items = await api.GetPostSetsAsync(query, page, PageSize);
				if (version != loadVersion) {
					return;
				}

				Sets.Clear();
				Sets.AddRange(items);
				MaxPageCount = items.Length < PageSize ? Math.Max(1, page) : page + 1;
			}

			LoadingStatus.Done();
		} catch (Exception ex) {
			if (version == loadVersion) {
				LoadingStatus.ErrorClose(ex.Message);
			}
		}
	}

	private DelegateCommand<E621Pool>? openPoolCommand;
	public IDelegateCommand OpenPoolCommand => openPoolCommand ??= new(OpenPool, CanOpenPool);
	private void OpenPool(E621Pool pool) {
		if (CanOpenPool(pool)) {
			MainViewModel.OpenPoolTab(pool.ID);
		}
	}
	private bool CanOpenPool(E621Pool pool) => pool is { ID: > 0 };

	private DelegateCommand<E621PostSet>? openSetCommand;
	public IDelegateCommand OpenSetCommand => openSetCommand ??= new(OpenSet, CanOpenSet);
	private void OpenSet(E621PostSet set) {
		if (CanOpenSet(set)) {
			MainViewModel.SearchSubmit([set.SetTag]);
		}
	}
	private bool CanOpenSet(E621PostSet set) => set != null && set.SetTag.IsNotBlank();
}
