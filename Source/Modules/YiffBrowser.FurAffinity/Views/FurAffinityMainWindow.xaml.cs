using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.FurAffinity.Views;

public partial class FurAffinityMainWindow : WindowBase, IMainModuleWindow {
	private readonly FurAffinityMainView mainView;

	public string ModuleId => SiteModuleIds.FurAffinity;

	public FurAffinityMainWindow(ISiteModuleNavigation? moduleNavigation = null) {
		InitializeComponent();

		Title = $"{AppConfig.DisplayAppName} - {SiteModuleIds.GetDisplayName(ModuleId)}";
		mainView = new FurAffinityMainView(moduleNavigation);
		Root.Child = mainView;

		BitmapImage appIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(IconResources.App.AppIcon_PNG, decodePixelWidth: 0)!;
		BitmapImage? siteIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(IconResources.Sites.Furaffinity_PNG, decodePixelWidth: 0);
		BitmapImage? siteOverlayIcon = SiteWindowTaskbarCoordinator.LoadFrozenBitmap(IconResources.Sites.Furaffinity_PNG, decodePixelWidth: 32);

		Closing += OnWindowClosing;
		Closed += OnWindowClosed;

		SiteWindowTaskbarCoordinator.Register(this, ModuleId, appIcon, siteIcon, siteOverlayIcon);
	}

	public void FlushSessionSnapshot() => mainView.ViewModel.FlushSessionSnapshot();

	private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e) => FlushSessionSnapshot();

	private void OnWindowClosed(object? sender, EventArgs e) {
		Closing -= OnWindowClosing;
		Closed -= OnWindowClosed;
		mainView.Dispose();
	}
}
