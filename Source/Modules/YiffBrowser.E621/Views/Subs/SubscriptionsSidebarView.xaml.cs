using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.E621.Views.Subs;

internal partial class SubscriptionsSidebarView : UserControl {
	public SubscriptionsSidebarView() {
		InitializeComponent();
	}

	private void SidebarRow_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle) {
			return;
		}
		if (sender is FrameworkElement { DataContext: SubscriptionSidebarEntry { IsItem: true, ItemState: { } itemState } }
			&& DataContext is PostsViewModel vm) {
			vm.OpenSubscriptionInOnlineTab(itemState, activate: false);
			e.Handled = true;
		}
	}
}
