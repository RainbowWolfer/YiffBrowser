using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.E621.Views.Subs;

internal partial class SubscriptionsCardsView : UserControl {
	public SubscriptionsCardsView() {
		InitializeComponent();
	}

	private void CardButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton != MouseButton.Middle) {
			return;
		}
		if (sender is FrameworkElement { DataContext: SubscriptionCardItem card } && DataContext is PostsViewModel vm) {
			vm.OpenSubscriptionInOnlineTab(card.State, activate: false);
			e.Handled = true;
		}
	}
}
