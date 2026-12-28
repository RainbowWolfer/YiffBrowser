using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.E621.Views;

public partial class MainRailView : UserControl {
	public MainRailView() => InitializeComponent();

	private void RailPopup_Closed(object? sender, EventArgs e) {
		_ = Dispatcher.BeginInvoke(() => {
			if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
				WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(this), reclaimFromOwnedWindow: true);
			}
		}, DispatcherPriority.Input);
	}
}
