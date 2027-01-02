using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.Strings;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class PoolsPanel : UserControl {
	public PoolsPanel() => InitializeComponent();
}

[DockPanelID(nameof(PoolsPanelItem), remainInstance: true)]
internal class PoolsPanelItem : DockPanelItemBase<PoolsPanel> {
	public PoolsPanelItem() {
		SetLocalizedName(LocKeys.E621_Dock_Panels_PoolsAndSets);
		Icon = IconNameEnum.Tag_Regular;
	}
}

internal class PoolsPanelViewModel : DockPanelViewModelBase<PoolsPanelItem> {

	private const int PageSize = 25;
	private int loadVersion;
	private CancellationTokenSource? loadCts;
	private E621UserService? userService;
	private UserPostSetsService? userPostSetsService;
	private bool suppressAutoLoad;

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
			RaisePropertyChanged(() => IsPoolsCatalog);
			RaisePropertyChanged(() => IsSetsCatalog);
			RaisePropertyChanged(() => ShowMySetsToggle);
			RaisePropertyChanged(() => IsPoolsEmpty);
			RaisePropertyChanged(() => IsSetsEmpty);
			if (previous != value && !suppressAutoLoad) {
				ResetToFirstPageAndLoad();
			}
		}
	}

	public bool IsPoolsCatalog {
		get => SelectedCatalog == 0;
		set {
			if (value && SelectedCatalog != 0) {
				SelectedCatalog = 0;
			}
		}
	}

	public bool IsSetsCatalog {
		get => SelectedCatalog == 1;
		set {
			if (value && SelectedCatalog != 1) {
				SelectedCatalog = 1;
			}
		}
	}

	public bool IsPoolsEmpty => IsPoolsCatalog && !LoadingStatus.ShowLoading && Pools.Count == 0;
	public bool IsSetsEmpty => IsSetsCatalog && !LoadingStatus.ShowLoading && Sets.Count == 0;
	public bool IsLoggedIn => userService?.LoggedInUser != null;
	public bool ShowMySetsToggle => IsSetsCatalog && IsLoggedIn;

	public bool OnlyMySets {
		get => GetProperty(() => OnlyMySets);
		set {
			if (SetProperty(() => OnlyMySets, value) && !suppressAutoLoad) {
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
		if (ViewParameter != null) {
			userService = E621UserService.GetUserService(ViewParameter.ModuleType);
			userService.LoginChanged += OnUserLoginChanged;
			userPostSetsService = UserPostSetsService.Get(ViewParameter.ModuleType);
			userPostSetsService.SetMembershipChanged += OnSetMembershipChanged;
		}
		RaisePropertyChanged(() => IsLoggedIn);
		RaisePropertyChanged(() => ShowMySetsToggle);
		MaxPageCount = 1;
		PageIndex = 1;
	}

	private void OnUserLoginChanged(E621User? user, E621Post? avatar) {
		void Apply() {
			RaisePropertyChanged(() => IsLoggedIn);
			RaisePropertyChanged(() => ShowMySetsToggle);
			if (user == null && OnlyMySets) {
				OnlyMySets = false;
			} else if (IsSetsCatalog && OnlyMySets) {
				ResetToFirstPageAndLoad();
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	private void OnSetMembershipChanged(object? sender, PostSetMembershipChangedEventArgs e) {
		void Apply() {
			if (!IsSetsCatalog) {
				return;
			}
			int idx = Sets.ToList().FindIndex(s => s.ID == e.SetId);
			if (idx >= 0 && e.UpdatedSet != null) {
				Sets[idx] = e.UpdatedSet;
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = dispatcher.BeginInvoke(Apply);
		}
	}

	public void ShowCatalog(int catalogIndex, bool onlyMySets = false) {
		int targetCatalog = catalogIndex is 0 or 1 ? catalogIndex : 0;
		bool targetOnlyMySets = onlyMySets && IsLoggedIn && targetCatalog == 1;
		bool changed = SelectedCatalog != targetCatalog || (targetCatalog == 1 && OnlyMySets != targetOnlyMySets);

		suppressAutoLoad = true;
		try {
			SelectedCatalog = targetCatalog;
			if (targetCatalog == 1 && (onlyMySets || !IsLoggedIn)) {
				OnlyMySets = targetOnlyMySets;
			}
		} finally {
			suppressAutoLoad = false;
		}

		if (changed) {
			ResetToFirstPageAndLoad();
		}
	}

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(() => _ = LoadAsync());

	private DelegateCommand? searchCommand;
	public IDelegateCommand SearchCommand => searchCommand ??= new(ResetToFirstPageAndLoad);

	private void ResetToFirstPageAndLoad() {
		if (PageIndex != 1) {
			SetProperty(() => PageIndex, 1);
		}

		_ = LoadAsync();
	}

	private async Task LoadAsync() {
		if (ViewParameter == null) {
			return;
		}

		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		CancellationTokenSource cts = new();
		loadCts = cts;
		CancellationToken token = cts.Token;

		int version = Interlocked.Increment(ref loadVersion);
		int page = Math.Max(1, PageIndex);
		string query = SearchCondition.Trim();
		int catalog = SelectedCatalog;
		E621API api = E621API.GetAPI(ViewParameter.ModuleType);

		LoadingStatus.Initialize("Loading");
		RaisePropertyChanged(() => IsPoolsEmpty);
		RaisePropertyChanged(() => IsSetsEmpty);
		try {
			if (catalog == 0) {
				E621Pool[] items = await api.GetPoolsAsync(query, page, PageSize, token);
				if (version != loadVersion || token.IsCancellationRequested) {
					return;
				}

				if (ViewParameter.ModuleType == ModuleType.E926 && items.Length > 0) {
					items = await FilterSafePoolsAsync(api, items, token);
					if (version != loadVersion || token.IsCancellationRequested) {
						return;
					}
				}

				Pools.Clear();
				Pools.AddRange(items);
				MaxPageCount = items.Length < PageSize && ViewParameter.ModuleType != ModuleType.E926 ? Math.Max(1, page) : page + 1;
			} else {
				int? creatorId = OnlyMySets && userService?.LoggedInUser is { Id: > 0 } user ? user.Id : null;
				E621PostSet[] items = await api.GetPostSetsAsync(query, page, PageSize, token, creatorId);
				if (version != loadVersion || token.IsCancellationRequested) {
					return;
				}

				if (ViewParameter.ModuleType == ModuleType.E926 && items.Length > 0) {
					items = await FilterSafeSetsAsync(api, items, token);
					if (version != loadVersion || token.IsCancellationRequested) {
						return;
					}
				}

				Sets.Clear();
				Sets.AddRange(items);
				MaxPageCount = items.Length < PageSize && ViewParameter.ModuleType != ModuleType.E926 ? Math.Max(1, page) : page + 1;
			}

			LoadingStatus.Done();
			RaisePropertyChanged(() => IsPoolsEmpty);
			RaisePropertyChanged(() => IsSetsEmpty);
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (version == loadVersion && !token.IsCancellationRequested) {
				LoadingStatus.ErrorClose(ex);
				RaisePropertyChanged(() => IsPoolsEmpty);
				RaisePropertyChanged(() => IsSetsEmpty);
			}
		}
	}

	internal static async Task<E621Pool[]> FilterSafePoolsAsync(E621API api, E621Pool[] pools, CancellationToken token) {
		List<int> samplePostIds = CollectSamplePostIds(pools.Select(p => p.PostIDs));
		if (samplePostIds.Count == 0) {
			return [];
		}

		HashSet<int> safeIds = await FetchSafePostIdsAsync(api, samplePostIds, token);
		return FilterPoolsBySafePostIds(pools, safeIds);
	}

	internal static async Task<E621PostSet[]> FilterSafeSetsAsync(E621API api, E621PostSet[] sets, CancellationToken token) {
		List<int> samplePostIds = CollectSamplePostIds(sets.Select(s => s.PostIds));
		if (samplePostIds.Count == 0) {
			return [];
		}

		HashSet<int> safeIds = await FetchSafePostIdsAsync(api, samplePostIds, token);
		return FilterSetsBySafePostIds(sets, safeIds);
	}

	internal static List<int> CollectSamplePostIds(IEnumerable<IReadOnlyList<int>?> postIdCollections) {
		List<int> ids = [];
		HashSet<int> seen = [];
		foreach (IReadOnlyList<int>? postIds in postIdCollections) {
			if (postIds == null || postIds.Count == 0) {
				continue;
			}

			int taken = 0;
			for (int i = 0; i < postIds.Count && taken < 2; i++) {
				int id = postIds[i];
				if (id <= 0) {
					continue;
				}
				taken++;
				if (seen.Add(id)) {
					ids.Add(id);
				}
			}
		}

		return ids;
	}

	internal static E621Pool[] FilterPoolsBySafePostIds(IEnumerable<E621Pool> pools, IReadOnlySet<int> safePostIds) {
		return pools.Where(pool => HasSafeSamplePost(pool.PostIDs, safePostIds)).ToArray();
	}

	internal static E621PostSet[] FilterSetsBySafePostIds(IEnumerable<E621PostSet> sets, IReadOnlySet<int> safePostIds) {
		return sets.Where(set => HasSafeSamplePost(set.PostIds, safePostIds)).ToArray();
	}

	private static bool HasSafeSamplePost(IReadOnlyList<int>? postIds, IReadOnlySet<int> safePostIds) {
		if (postIds == null || postIds.Count == 0) {
			return false;
		}

		int checkedCount = 0;
		for (int i = 0; i < postIds.Count && checkedCount < 2; i++) {
			int id = postIds[i];
			if (id <= 0) {
				continue;
			}
			checkedCount++;
			if (safePostIds.Contains(id)) {
				return true;
			}
		}

		return false;
	}

	private static async Task<HashSet<int>> FetchSafePostIdsAsync(E621API api, List<int> samplePostIds, CancellationToken token) {
		HashSet<int> safeIds = [];
		E621Post[] safePosts = await api.GetPostsByIdsAsync(samplePostIds, token: token);
		foreach (E621Post post in safePosts) {
			if (post.Rating == E621Rating.Safe) {
				safeIds.Add(post.ID);
			}
		}

		return safeIds;
	}

	public override void Dispose() {
		if (userService != null) {
			userService.LoginChanged -= OnUserLoginChanged;
			userService = null;
		}
		if (userPostSetsService != null) {
			userPostSetsService.SetMembershipChanged -= OnSetMembershipChanged;
			userPostSetsService = null;
		}
		base.Dispose();
		if (loadCts is { } oldCts) {
			loadCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	private DelegateCommand<E621Pool>? openPoolCommand;
	public IDelegateCommand OpenPoolCommand => openPoolCommand ??= new(pool => OpenPool(pool, activate: true), CanOpenPool);

	private DelegateCommand<E621Pool>? openPoolInBackgroundCommand;
	public IDelegateCommand OpenPoolInBackgroundCommand => openPoolInBackgroundCommand ??= new(pool => OpenPool(pool, activate: false), CanOpenPool);

	private void OpenPool(E621Pool pool, bool activate) {
		if (CanOpenPool(pool)) {
			MainViewModel.OpenPoolTab(pool.ID, activate);
		}
	}
	private bool CanOpenPool(E621Pool pool) => pool is { ID: > 0 };

	private DelegateCommand<E621Pool>? bookmarkPoolCommand;
	public IDelegateCommand BookmarkPoolCommand => bookmarkPoolCommand ??= new(BookmarkPool, CanOpenPool);
	private void BookmarkPool(E621Pool pool) {
		if (CanOpenPool(pool)) {
			MainViewModel.AddOrFocusPoolBookmark(pool, pool.ID, page: 1);
		}
	}

	private DelegateCommand<E621PostSet>? openSetCommand;
	public IDelegateCommand OpenSetCommand => openSetCommand ??= new(set => OpenSet(set, activate: true), CanOpenSet);

	private DelegateCommand<E621PostSet>? openSetInBackgroundCommand;
	public IDelegateCommand OpenSetInBackgroundCommand => openSetInBackgroundCommand ??= new(set => OpenSet(set, activate: false), CanOpenSet);

	private void OpenSet(E621PostSet set, bool activate) {
		if (CanOpenSet(set)) {
			MainViewModel.OpenSetTab(set.ID, activate);
		}
	}
	private bool CanOpenSet(E621PostSet set) => set is { ID: > 0 };
}
