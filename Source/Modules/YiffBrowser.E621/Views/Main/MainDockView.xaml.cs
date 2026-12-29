using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class MainDockView : UserControl {
	private TabItem? downTabItem;
	private Point downPoint;
	private bool wasAlreadySelected;
	private bool wasCollapsed;

	public MainDockView() => InitializeComponent();

	private static bool IsInsideButton(DependencyObject? source, DependencyObject stopAt) {
		DependencyObject? current = source;
		while (current != null && !ReferenceEquals(current, stopAt)) {
			if (current is Button) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	private void DockTabItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		downTabItem = null;
		if (sender is not TabItem tabItem || DataContext is not E621MainViewModel vm) {
			return;
		}
		if (IsInsideButton(e.OriginalSource as DependencyObject, tabItem)) {
			return;
		}

		downTabItem = tabItem;
		downPoint = e.GetPosition(this);
		wasAlreadySelected = tabItem.IsSelected;
		wasCollapsed = vm.EffectiveIsDockPanelCollapsed;
	}

	private void DockTabItem_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		TabItem? tracked = downTabItem;
		downTabItem = null;
		if (tracked == null || !ReferenceEquals(sender, tracked) || DataContext is not E621MainViewModel vm) {
			return;
		}
		if (IsInsideButton(e.OriginalSource as DependencyObject, tracked)) {
			return;
		}

		Point upPoint = e.GetPosition(this);
		if (Math.Abs(upPoint.X - downPoint.X) >= 6 || Math.Abs(upPoint.Y - downPoint.Y) >= 6) {
			return;
		}

		if (wasCollapsed) {
			if (vm.ExpandDockPanelCommand.CanExecute(null)) {
				vm.ExpandDockPanelCommand.Execute(null);
			}
		} else if (wasAlreadySelected && tracked.IsSelected) {
			if (vm.CollapseDockPanelCommand.CanExecute(null)) {
				vm.CollapseDockPanelCommand.Execute(null);
			}
		}
	}
}
