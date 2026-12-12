using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace YiffBrowser.E621.Views;

public partial class TabOverviewView : UserControl {
	public TabOverviewView() {
		InitializeComponent();
	}

	private void OverviewActionsButton_Click(object sender, RoutedEventArgs e) {
		if (sender is not FrameworkElement element || element.ContextMenu is not { } menu) {
			return;
		}

		if (element is ToggleButton toggle) {
			toggle.IsChecked = false;
		}

		menu.PlacementTarget = element;
		menu.Placement = PlacementMode.Bottom;
		menu.IsOpen = true;
	}
}
