using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.E621.Views.Subs;

internal partial class SubscriptionsToolbarView : UserControl {
	public SubscriptionsToolbarView() {
		InitializeComponent();
	}

	private void SubscriptionsFilterBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not PostsViewModel vm) {
			return;
		}
		if (e.Key == Key.Enter) {
			vm.SubmitSubscriptionsFilterImmediate();
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			if (!string.IsNullOrEmpty(SubscriptionsFilterBox.Text)) {
				vm.SubscriptionsFilterQuery = string.Empty;
				vm.SubmitSubscriptionsFilterImmediate();
			} else {
				Keyboard.ClearFocus();
			}
			e.Handled = true;
		}
	}

	private void EditorQueryTextBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Enter && DataContext is PostsViewModel vm && vm.SaveSubscriptionEditorCommand.CanExecute(null)) {
			vm.SaveSubscriptionEditorCommand.Execute(null);
			e.Handled = true;
		}
	}

	private void GroupNameTextBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Enter && DataContext is PostsViewModel vm && vm.ConfirmGroupNameCommand.CanExecute(null)) {
			vm.ConfirmGroupNameCommand.Execute(null);
			e.Handled = true;
		}
	}
}
