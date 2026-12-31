using System.Windows.Controls;
using System.Windows.Input;

namespace YiffBrowser.E621.Views.Subs;

internal partial class DownloadsLibraryToolbarView : UserControl {
	public DownloadsLibraryToolbarView() => InitializeComponent();

	private void LibrarySearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not PostsViewModel vm) {
			return;
		}

		if (e.Key == Key.Enter) {
			vm.SubmitLibrarySearchImmediate();
			e.Handled = true;
		} else if (e.Key == Key.Escape) {
			if (!string.IsNullOrEmpty(vm.LibrarySearchQuery)) {
				vm.LibrarySearchQuery = string.Empty;
			}
			Keyboard.ClearFocus();
			e.Handled = true;
		}
	}
}
