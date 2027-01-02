using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Views;

public partial class E621MainWindow : WindowBase, IMainModuleWindow {
	private static readonly List<E621MainWindow> OpenWindows = [];

	public ModuleType ModuleType { get; }
	public string ModuleId => ModuleType.ToString();

	internal static ViewModels.E621MainViewModel? TryGetOpenMainViewModel(ModuleType moduleType) {
		E621MainWindow? window = OpenWindows.FirstOrDefault(w => w.ModuleType == moduleType);
		return window?.Root.Child is E621MainView { DataContext: ViewModels.E621MainViewModel vm } ? vm : null;
	}

	public E621MainWindow(ViewParameter viewParameter) {
		InitializeComponent();

		ModuleType = viewParameter.ModuleType;
		Title = $"{AppConfig.DisplayAppName} - {viewParameter.ModuleType.GetDisplayName()}";

		Root.Child = new E621MainView(viewParameter);

		BitmapImage appIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(IconResources.App.AppIcon_PNG, decodePixelWidth: 0)!;
		string siteIconUrl = GetSiteIconUrl(viewParameter.ModuleType);
		BitmapImage? siteIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(siteIconUrl, decodePixelWidth: 0);
		BitmapImage? siteOverlayIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(siteIconUrl, decodePixelWidth: 32);

		OpenWindows.Add(this);
		Closing += OnWindowClosing;
		Closed += OnWindowClosed;

		SiteWindowTaskbarCoordinator.Register(this, ModuleId, appIcon, siteIcon, siteOverlayIcon);
	}

	public void FlushSessionSnapshot() {
		if (Root.Child is E621MainView { DataContext: ViewModels.E621MainViewModel vm }) {
			vm.FlushSessionSnapshot();
		}
	}

	private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e) => FlushSessionSnapshot();

	private void OnWindowClosed(object? sender, EventArgs e) {
		Closing -= OnWindowClosing;
		Closed -= OnWindowClosed;
		OpenWindows.Remove(this);
	}

	private static string GetSiteIconUrl(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => IconResources.Sites.E621Icon_PNG,
		ModuleType.E6AI => IconResources.Sites.E6AI_PNG,
		ModuleType.E926 => IconResources.Sites.E621Icon_PNG,
		ModuleType.Floofgens => IconResources.Sites.Floofgens_PNG,
		ModuleType.BlepArt => IconResources.Sites.BlepArt_PNG,
		_ => string.Empty,
	};
}

public class E621MainWindowViewModel() : ViewModelBase {

}
