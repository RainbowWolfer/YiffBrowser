using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.ViewModels;

internal partial class E621MainViewModel {
	private bool isRestoringDockLayout;
	private bool dockLayoutListening;
	private double dockPanelHeight = 300;

	public double DockPanelHeight {
		get => dockPanelHeight;
		set {
			double clamped = Math.Clamp(double.IsFinite(value) ? value : 300, 100, 600);
			if (Math.Abs(dockPanelHeight - clamped) > 0.5) {
				dockPanelHeight = clamped;
				RaisePropertyChanged(() => DockPanelHeight);
				ScheduleDockLayoutSave();
			}
		}
	}

	private void RevealDockPanelForUserAction() {
		if (IsImmersiveFullScreen) {
			ImmersiveShowBottomDock = true;
		} else {
			IsDockPanelCollapsed = false;
		}
	}

	private void ToggleOrShowDockPanel<TPanel>(bool allowToggle) where TPanel : class, IDockPanel, new() {
		if (allowToggle
			&& DockPanelManager.DockPanels.OfType<TPanel>().FirstOrDefault() is { } existing
			&& ReferenceEquals(SelectedDockPanelItem, existing)
			&& !EffectiveIsDockPanelCollapsed) {
			CollapseDockPanel();
			return;
		}

		SelectedDockPanelItem = DockPanelManager.ShowSingle<TPanel>();
		RevealDockPanelForUserAction();
	}

	private DelegateCommand<object?>? openTagsManagementPanelCommand;
	public IDelegateCommand OpenTagsManagementPanelCommand => openTagsManagementPanelCommand ??= new(param =>
		ToggleOrShowDockPanel<TagsManagementPanelItem>(allowToggle: Equals(param, "Toggle")));

	public void ShowTagsManagementHighlight(string? groupId = null, string? ruleId = null) {
		TagsManagementPanelItem panel = DockPanelManager.ShowSingle<TagsManagementPanelItem>();
		SelectedDockPanelItem = panel;
		RevealDockPanelForUserAction();
		if (panel.Content.DataContext is TagsManagementPanelViewModel vm) {
			vm.FocusHighlightRule(groupId, ruleId);
		}
	}

	public void ShowTagsManagementTab(int tabIndex) {
		TagsManagementPanelItem panel = DockPanelManager.ShowSingle<TagsManagementPanelItem>();
		SelectedDockPanelItem = panel;
		RevealDockPanelForUserAction();
		if (panel.Content.DataContext is TagsManagementPanelViewModel vm) {
			switch (tabIndex) {
				case 1:
					vm.FocusHighlightRule();
					break;
				case 2:
					vm.FocusHiddenPosts();
					break;
				case 3:
					vm.FocusExemptPosts();
					break;
				default:
					vm.SelectedTabIndex = 0;
					break;
			}
		}
	}




	private DelegateCommand<IDockPanel>? closeDockPanelCommand;
	public IDelegateCommand CloseDockPanelCommand => closeDockPanelCommand ??= new(CloseDockPanel, CanCloseDockPanel);
	private void CloseDockPanel(IDockPanel dockPanel) {
		if (CanCloseDockPanel(dockPanel)) {
			DockPanelManager.Close(dockPanel);
		}
	}
	private bool CanCloseDockPanel(IDockPanel dockPanel) => dockPanel != null;

	private DelegateCommand? closeAllDockPanelsCommand;
	public IDelegateCommand CloseAllDockPanelsCommand => closeAllDockPanelsCommand ??= new(CloseAllDockPanels);
	private void CloseAllDockPanels() => DockPanelManager.CloseAll();

	public void ShowSearchPanel() {
		SelectedDockPanelItem = DockPanelManager.ShowSingle<SearchPanelItem>();
		SearchPopupService.Object.Hide();
		CloseEditTabTagsPopup();
		RevealDockPanelForUserAction();
	}

	public void ShowSearchPopup(string[]? tags = null) {
		CloseEditTabTagsPopup();
		if (SearchPopupService.Object is { } popup) {
			if (IsImmersiveFullScreen && UserControl?.Object is { IsVisible: true } uc) {
				popup.PlacementTarget = uc;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
				popup.HorizontalOffset = Math.Max(16, (uc.ActualWidth - 400) * 0.5);
				popup.VerticalOffset = 24;
			} else if (popup.SourceButton != null) {
				popup.PlacementTarget = popup.SourceButton;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
				popup.HorizontalOffset = 8;
				popup.VerticalOffset = 0;
			}
			popup.Show();
		}
		void Fill() => SearchPopupViewModel?.Prefill(tags);

		Fill();
		_ = DispatcherService.Dispatcher.BeginInvoke(Fill, DispatcherPriority.Loaded);
	}

	public void ShowSearchHistoryPanel() {
		SelectedDockPanelItem = DockPanelManager.ShowSingle<SearchHistoryPanelItem>();
		SearchPopupService.Object.Hide();
		CloseEditTabTagsPopup();
		RevealDockPanelForUserAction();
	}

	public void ShowClosedTabsPanel() {
		SelectedDockPanelItem = DockPanelManager.ShowSingle<ClosedTabsPanelItem>();
		RevealDockPanelForUserAction();
	}

	public void ShowCollectionsPanel() {
		SelectedDockPanelItem = DockPanelManager.ShowSingle<CollectionsPanelItem>();
		RevealDockPanelForUserAction();
	}

	public void ShowViewedHistoryPanel() {
		SelectedDockPanelItem = DockPanelManager.ShowSingle<ViewedHistoryPanelItem>();
		RevealDockPanelForUserAction();
	}

	public void ShowPoolsPanel(int catalogIndex = 0, bool onlyMySets = false) {
		PoolsPanelItem panel = DockPanelManager.ShowSingle<PoolsPanelItem>();
		SelectedDockPanelItem = panel;
		RevealDockPanelForUserAction();
		if (panel.Content.DataContext is PoolsPanelViewModel vm) {
			vm.ShowCatalog(catalogIndex, onlyMySets);
		}
	}

	private DelegateCommand<object?>? openPoolsPanelCommand;
	public IDelegateCommand OpenPoolsPanelCommand => openPoolsPanelCommand ??= new(param => {
		if (Equals(param, "Toggle")) {
			ToggleOrShowDockPanel<PoolsPanelItem>(allowToggle: true);
		} else {
			ShowPoolsPanel();
		}
	});

	private DelegateCommand<object?>? openSearchHistoryPanelCommand;
	public IDelegateCommand OpenSearchHistoryPanelCommand => openSearchHistoryPanelCommand ??= new(param => {
		if (Equals(param, "Toggle")
			&& DockPanelManager.DockPanels.OfType<SearchHistoryPanelItem>().FirstOrDefault() is { } existing
			&& ReferenceEquals(SelectedDockPanelItem, existing)
			&& !EffectiveIsDockPanelCollapsed) {
			CollapseDockPanel();
			return;
		}
		ShowSearchHistoryPanel();
	});

	private DelegateCommand<object?>? openClosedTabsPanelCommand;
	public IDelegateCommand OpenClosedTabsPanelCommand => openClosedTabsPanelCommand ??= new(param =>
		ToggleOrShowDockPanel<ClosedTabsPanelItem>(allowToggle: Equals(param, "Toggle")));

	private DelegateCommand<object?>? openCollectionsPanelCommand;
	public IDelegateCommand OpenCollectionsPanelCommand => openCollectionsPanelCommand ??= new(param =>
		ToggleOrShowDockPanel<CollectionsPanelItem>(allowToggle: Equals(param, "Toggle")));

	private DelegateCommand<object?>? openViewedHistoryPanelCommand;
	public IDelegateCommand OpenViewedHistoryPanelCommand => openViewedHistoryPanelCommand ??= new(param =>
		ToggleOrShowDockPanel<ViewedHistoryPanelItem>(allowToggle: Equals(param, "Toggle")));


	private DelegateCommand? collapseDockPanelCommand;
	public IDelegateCommand CollapseDockPanelCommand => collapseDockPanelCommand ??= new(CollapseDockPanel);
	private void CollapseDockPanel() {
		if (IsImmersiveFullScreen) {
			ImmersiveShowBottomDock = false;
		} else {
			IsDockPanelCollapsed = true;
		}
	}

	private DelegateCommand? expandDockPanelCommand;
	public IDelegateCommand ExpandDockPanelCommand => expandDockPanelCommand ??= new(ExpandDockPanel, CanExpandDockPanel);
	private void ExpandDockPanel() {
		if (CanExpandDockPanel()) {
			RevealDockPanelForUserAction();
		}
	}
	private bool CanExpandDockPanel() => EffectiveIsDockPanelCollapsed;

	private DelegateCommand? dockPanelGridSplitterDoubleClickCommand;
	public IDelegateCommand DockPanelGridSplitterDoubleClickCommand => dockPanelGridSplitterDoubleClickCommand ??= new(DockPanelGridSplitterDoubleClick);
	private void DockPanelGridSplitterDoubleClick() => CollapseDockPanel();


	private DelegateCommand? dockPanelTabItemHeaderDoubleClickCommand;
	public IDelegateCommand DockPanelTabItemHeaderDoubleClickCommand => dockPanelTabItemHeaderDoubleClickCommand ??= new(DockPanelTabItemHeaderDoubleClick);
	private void DockPanelTabItemHeaderDoubleClick() => ToggleDockCollapse();

	private void EnsureDockLayoutListening() {
		if (dockLayoutListening) {
			return;
		}

		dockLayoutListening = true;
		DockPanelManager.DockPanels.CollectionChanged += (_, _) => {
			if (!DockPanelManager.HasDockPanels && ImmersiveShowBottomDock) {
				ImmersiveShowBottomDock = false;
			}
			RaiseDockEffectiveProperties();
			ScheduleDockLayoutSave();
		};
	}

	private void RestoreDockLayout() {
		if (ViewParameter == null) {
			return;
		}

		isRestoringDockLayout = true;
		try {
			string module = ViewParameter.ModuleType.ToString();
			ModuleDockLayoutState? saved = appProfileService.Model.ModuleDockLayouts
				.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));
			if (saved == null) {
				return;
			}

			if (saved.Height >= 100) {
				DockPanelHeight = saved.Height;
			}

			if (saved.OpenPanelIds is not { Count: > 0 }) {
				return;
			}

			foreach (string id in saved.OpenPanelIds.Where(id => id.IsNotBlank())) {
				DockPanelManager.ShowSingle(id);
			}

			IDockPanel? selected = DockPanelManager.DockPanels.FirstOrDefault(panel =>
				string.Equals(panel.GetDockPanelID(), saved.SelectedPanelId, StringComparison.Ordinal));
			SelectedDockPanelItem = selected ?? DockPanelManager.DockPanels.LastOrDefault()!;
			IsDockPanelCollapsed = saved.IsCollapsed;
		} finally {
			isRestoringDockLayout = false;
		}
	}

	private void ScheduleDockLayoutSave() {
		if (isRestoringDockLayout || ViewParameter == null) {
			return;
		}

		string module = ViewParameter.ModuleType.ToString();
		ModuleDockLayoutState state = new() {
			Module = module,
			OpenPanelIds = [.. DockPanelManager.DockPanels.Select(panel => panel.GetDockPanelID()).Where(id => id.IsNotBlank()).Select(id => id!)],
			SelectedPanelId = SelectedDockPanelItem?.GetDockPanelID(),
			IsCollapsed = IsDockPanelCollapsed,
			Height = DockPanelHeight,
		};

		List<ModuleDockLayoutState> all = appProfileService.Model.ModuleDockLayouts
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();
		all.Add(state);
		appProfileService.Model.ModuleDockLayouts = all;
		appProfileService.ScheduleSave();
	}
}
