using System.Windows;
using System.Windows.Controls;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class PostTabControlView : UserControl {
	public PostTabControlView() => InitializeComponent();

	internal FrameworkElement? GetTabHeaderElement(PostTabItem tab) =>
		MainTabControl.ItemContainerGenerator.ContainerFromItem(tab) as FrameworkElement;
}
