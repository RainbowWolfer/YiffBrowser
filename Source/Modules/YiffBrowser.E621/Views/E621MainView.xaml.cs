using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

public partial class E621MainView : UserControl {
	private readonly E621ShortcutDispatcher shortcutDispatcher;
	private Window? hostWindow;

	public E621MainView(ViewParameter viewParameter) {
		InitializeComponent();

		shortcutDispatcher = new E621ShortcutDispatcher(this);

		E621MainViewModel viewModel = IoC.Resolve<E621MainViewModel>()!;
		viewModel.Initialize(viewParameter);
		DataContext = viewModel;
		HandyControl.Controls.ConfettiCannon.SetToken(ConfettiContainer, viewModel.ConfettiToken);
		viewModel.PropertyChanged += ViewModel_PropertyChanged;
		viewModel.EditTabTagsRequested += ViewModel_EditTabTagsRequested;
		viewModel.CloseEditTabTagsRequested += ViewModel_CloseEditTabTagsRequested;
		EnsureTabOverview(viewModel);

		Loaded += E621MainView_Loaded;
		Unloaded += E621MainView_Unloaded;
	}

	private void E621MainView_Loaded(object sender, RoutedEventArgs e) {
		DetachHostWindow();
		if (Window.GetWindow(this) is { } window) {
			hostWindow = window;
			hostWindow.Deactivated += HostWindow_DismissEditTabPopup;
			hostWindow.LocationChanged += HostWindow_DismissEditTabPopup;
			if (hostWindow is WindowBase windowBase) {
				windowBase.FullScreenChanged += HostWindow_FullScreenChanged;
				if (DataContext is E621MainViewModel vm) {
					vm.IsFullScreen = windowBase.IsFullScreen;
				}
			}
			shortcutDispatcher.Attach(window);
		}
	}

	private void E621MainView_Unloaded(object sender, RoutedEventArgs e) {
		DetachHostWindow();
		EditTabTagsPopup.IsOpen = false;
		shortcutDispatcher.Detach();
	}

	private void DetachHostWindow() {
		if (hostWindow != null) {
			hostWindow.Deactivated -= HostWindow_DismissEditTabPopup;
			hostWindow.LocationChanged -= HostWindow_DismissEditTabPopup;
			if (hostWindow is WindowBase windowBase) {
				windowBase.FullScreenChanged -= HostWindow_FullScreenChanged;
			}
			hostWindow = null;
		}
	}

	private void HostWindow_FullScreenChanged(object? sender, bool isFullScreen) {
		if (DataContext is E621MainViewModel vm) {
			vm.IsFullScreen = isFullScreen;
		}
	}

	private void HostWindow_DismissEditTabPopup(object? sender, EventArgs e) {
		if (EditTabTagsPopup.IsOpen) {
			EditTabTagsPopup.IsOpen = false;
		}
	}

	private void ViewModel_EditTabTagsRequested(PostTabItem tab) {
		if (DataContext is not E621MainViewModel viewModel) {
			return;
		}

		EditTabTagsPopup.IsOpen = false;

		(UIElement anchor, PlacementMode placement, double hOffset, double vOffset) = ResolveEditTabAnchor(viewModel, tab);
		EditTabTagsPopup.PlacementTarget = anchor;
		EditTabTagsPopup.Placement = placement;
		EditTabTagsPopup.HorizontalOffset = hOffset;
		EditTabTagsPopup.VerticalOffset = vOffset;

		Dispatcher.BeginInvoke(() => {
			if (!viewModel.Tabs.Contains(tab)) {
				return;
			}

			EditTabTagsPopup.StaysOpen = true;
			EditTabTagsPopup.IsOpen = true;

			void Fill() {
				if (EditTabTagsPopup.IsOpen && EditTabTagsSearchView.DataContext is SearchViewModel searchVm) {
					searchVm.BeginEditTab(tab);
				}
			}

			Fill();
			Dispatcher.BeginInvoke(Fill, DispatcherPriority.Loaded);
			Dispatcher.BeginInvoke(() => {
				if (EditTabTagsPopup.IsOpen) {
					EditTabTagsPopup.StaysOpen = false;
				}
			}, DispatcherPriority.Input);
		}, DispatcherPriority.Input);
	}

	private void ViewModel_CloseEditTabTagsRequested() {
		EditTabTagsPopup.StaysOpen = false;
		EditTabTagsPopup.IsOpen = false;
	}

	private void EditTabTagsPopup_Opened(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel viewModel) {
			viewModel.IsEditTabTagsPopupOpen = true;
		}
	}

	private void EditTabTagsPopup_Closed(object? sender, EventArgs e) {
		EditTabTagsPopup.StaysOpen = false;
		if (EditTabTagsSearchView.DataContext is SearchViewModel searchVm) {
			searchVm.ClearEditTab();
		}
		if (DataContext is E621MainViewModel viewModel) {
			viewModel.IsEditTabTagsPopupOpen = false;
		}
		_ = Dispatcher.BeginInvoke(() => {
			WindowBase.RestoreWindowKeyboardFocus(hostWindow ?? Window.GetWindow(this));
		}, DispatcherPriority.Input);
	}

	private (UIElement Target, PlacementMode Placement, double HorizontalOffset, double VerticalOffset) ResolveEditTabAnchor(
		E621MainViewModel viewModel,
		PostTabItem tab) {
		if (!viewModel.IsTabOverviewVisible) {
			FrameworkElement? header = PostTabControlView.GetTabHeaderElement(tab);
			if (header is { IsVisible: true }) {
				return viewModel.ViewConfigService.TabDock switch {
					Dock.Bottom => (header, PlacementMode.Top, 0, -4),
					Dock.Left => (header, PlacementMode.Right, 4, 0),
					Dock.Right => (header, PlacementMode.Left, -4, 0),
					_ => (header, PlacementMode.Bottom, 0, 4),
				};
			}
		} else if (TabOverviewHost.Content is DependencyObject overviewRoot) {
			FrameworkElement? card = FindVisibleCardForTab(overviewRoot, tab);
			if (card != null) {
				return (card, PlacementMode.Bottom, 0, 4);
			}
		}

		if (PostTabControlView is { IsVisible: true }) {
			return viewModel.ViewConfigService.TabDock switch {
				Dock.Bottom => (PostTabControlView, PlacementMode.Bottom, 16, -40),
				Dock.Left => (PostTabControlView, PlacementMode.Relative, 180, 12),
				Dock.Right => (PostTabControlView, PlacementMode.Right, -420, 12),
				_ => (PostTabControlView, PlacementMode.Relative, 16, 36),
			};
		}

		return (MainRoot, PlacementMode.Relative, 24, 36);
	}

	private static FrameworkElement? FindVisibleCardForTab(DependencyObject root, PostTabItem tab) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is Button { IsVisible: true } btn && ReferenceEquals(btn.DataContext, tab)) {
				return btn;
			}

			FrameworkElement? nested = FindVisibleCardForTab(child, tab);
			if (nested != null) {
				return nested;
			}
		}

		return null;
	}

	private void ShortcutCheatSheetOverlay_CloseRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.IsShortcutCheatSheetVisible = false;
		}
	}

	private void ShortcutCheatSheetOverlay_OpenSettingsRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.OpenShortcutsSettings();
		}
	}

	private void PanicOverlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (DataContext is E621MainViewModel vm && vm.IsPanicBlurActive) {
			vm.IsPanicBlurActive = false;
			e.Handled = true;
		}
	}

	private const int TabSwitcherWheelStepThreshold = 120;
	private TabSwitcherEntry? leftPressedSwitcherEntry;
	private TabSwitcherEntry? middlePressedSwitcherEntry;
	private int tabSwitcherWheelDeltaAccumulator;

	private void TabSwitcherBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (DataContext is E621MainViewModel vm && vm.IsTabSwitcherVisible) {
			vm.CancelTabSwitcher();
			e.Handled = true;
		}
	}

	private void TabSwitcherCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		e.Handled = true;
	}

	private void TabSwitcherOverlay_PreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		if (DataContext is not E621MainViewModel { IsTabSwitcherVisible: true } vm || e.Delta == 0) {
			return;
		}

		if ((tabSwitcherWheelDeltaAccumulator > 0 && e.Delta < 0)
			|| (tabSwitcherWheelDeltaAccumulator < 0 && e.Delta > 0)) {
			tabSwitcherWheelDeltaAccumulator = 0;
		}

		tabSwitcherWheelDeltaAccumulator += e.Delta;
		while (Math.Abs(tabSwitcherWheelDeltaAccumulator) >= TabSwitcherWheelStepThreshold) {
			int step = tabSwitcherWheelDeltaAccumulator < 0 ? +1 : -1;
			tabSwitcherWheelDeltaAccumulator += step * TabSwitcherWheelStepThreshold;
			vm.StepTabSwitcher(step);
		}

		e.Handled = true;
	}

	private static bool IsClickInsideRowActionButton(object? originalSource) =>
		(originalSource as DependencyObject)?.FindVisualParent<Button>() != null;

	private void TabSwitcherItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (IsClickInsideRowActionButton(e.OriginalSource)) {
			leftPressedSwitcherEntry = null;
			return;
		}
		leftPressedSwitcherEntry = (sender as ListBoxItem)?.DataContext as TabSwitcherEntry;
	}

	private void TabSwitcherItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		TabSwitcherEntry? pressed = leftPressedSwitcherEntry;
		leftPressedSwitcherEntry = null;
		if (IsClickInsideRowActionButton(e.OriginalSource)) {
			return;
		}
		if (sender is ListBoxItem { DataContext: TabSwitcherEntry entry }
			&& ReferenceEquals(pressed, entry)
			&& DataContext is E621MainViewModel vm
			&& vm.IsTabSwitcherVisible) {
			vm.CommitTabSwitcher(entry);
			e.Handled = true;
		}
	}

	private void TabSwitcherItem_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && sender is ListBoxItem { DataContext: TabSwitcherEntry entry }) {
			middlePressedSwitcherEntry = entry;
			e.Handled = true;
		}
	}

	private void TabSwitcherItem_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle) {
			return;
		}
		TabSwitcherEntry? pressed = middlePressedSwitcherEntry;
		middlePressedSwitcherEntry = null;
		if (sender is ListBoxItem { DataContext: TabSwitcherEntry entry }
			&& ReferenceEquals(pressed, entry)
			&& DataContext is E621MainViewModel { IsTabSwitcherVisible: true } vm) {
			vm.CloseTabSwitcherEntry(entry);
			e.Handled = true;
		}
	}

	private void TabSwitcherItemCloseButton_Click(object sender, RoutedEventArgs e) {
		if (sender is Button { DataContext: TabSwitcherEntry entry }
			&& DataContext is E621MainViewModel { IsTabSwitcherVisible: true } vm) {
			vm.CloseTabSwitcherEntry(entry);
			e.Handled = true;
		}
	}

	private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (DataContext is not E621MainViewModel viewModel) {
			return;
		}

		if (e.PropertyName == nameof(E621MainViewModel.IsTabOverviewVisible)) {
			EnsureTabOverview(viewModel);
		} else if (e.PropertyName == nameof(E621MainViewModel.SelectedTabSwitcherItem)
			&& viewModel.SelectedTabSwitcherItem is { } selectedEntry) {
			TabSwitcherListBox.ScrollIntoView(selectedEntry);
		}

		if (e.PropertyName == nameof(E621MainViewModel.IsTabSwitcherVisible)) {
			tabSwitcherWheelDeltaAccumulator = 0;
			leftPressedSwitcherEntry = null;
			middlePressedSwitcherEntry = null;
		}

		if (e.PropertyName is nameof(E621MainViewModel.TabSelectedIndex)
			or nameof(E621MainViewModel.IsTabOverviewVisible)
			or nameof(E621MainViewModel.IsDockPanelCollapsed)
			or nameof(E621MainViewModel.IsShortcutCheatSheetVisible)
			or nameof(E621MainViewModel.IsTabSwitcherVisible)) {
			_ = Dispatcher.BeginInvoke(() => {
				if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
					WindowBase.RestoreWindowKeyboardFocus(hostWindow ?? Window.GetWindow(this));
				}
			}, DispatcherPriority.Input);
		}
	}

	private void EnsureTabOverview(E621MainViewModel viewModel) {
		if (!viewModel.IsTabOverviewVisible || TabOverviewHost.Content != null) {
			return;
		}

		TabOverviewHost.Content = new TabOverviewView();
	}
}
