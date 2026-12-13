using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Views;

public partial class E621MainWindow : WindowBase, IMainWindow {

	public ModuleType ModuleType { get; }

	public E621MainWindow(ViewParameter viewParameter) {
		InitializeComponent();

		ModuleType = viewParameter.ModuleType;
		Title = $"{AppConfig.DisplayAppName} - {viewParameter.ModuleType.GetDisplayName()}";

		Root.Child = new E621MainView(viewParameter);

		string url = viewParameter.ModuleType switch {
			ModuleType.E621 => IconResources.Sites.E621Icon_PNG,
			ModuleType.E6AI => IconResources.Sites.E6AI_PNG,
			ModuleType.E926 => IconResources.Sites.E621Icon_PNG,
			ModuleType.Floofgens => IconResources.Sites.Floofgens_PNG,
			ModuleType.BlepArt => IconResources.Sites.BlepArt_PNG,
			_ => "",
		};
		if (url.IsNotBlank()) {
			Icon = new BitmapImage(new Uri(url));
		}

	}

}

public class E621MainWindowViewModel() : ViewModelBase {

}
