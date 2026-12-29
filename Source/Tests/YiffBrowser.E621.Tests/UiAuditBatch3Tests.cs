using DevExpress.Mvvm;
using RW.Base.WPF.Interfaces;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.Tests;

public class UiAuditBatch3Tests {

	[Fact]
	public void TabControlCustomDockPanel_KeepsSevenDockTabsOnSingleRowAtNarrowWidth() {
		WpfTestApplicationHost.Run(() => {
			EnsureE621ThemeLoaded();

			TabControl dockTabs = new() {
				Style = (Style)Application.Current!.FindResource("TabControl.Custom.DockPanel"),
				TabStripPlacement = Dock.Bottom,
				Width = 420,
				Height = 40,
			};

			string[] names = [
				"Tags Management",
				"Pools & Sets",
				"Search History",
				"Collections",
				"Closed Tabs",
				"Viewed Posts",
				"Search",
			];
			foreach (string name in names) {
				dockTabs.Items.Add(new TabItem { Header = name });
			}

			Window host = WpfTestApplicationHost.CloakWindow(new Window {
				Width = 440,
				Height = 120,
				Left = -20000,
				Top = -20000,
				Content = dockTabs,
			});
			host.Show();
			try {
				host.UpdateLayout();

				TabItem first = (TabItem)dockTabs.Items[0]!;
				double firstTop = first.TranslatePoint(new Point(0, 0), dockTabs).Y;

				for (int i = 1; i < dockTabs.Items.Count; i++) {
					TabItem item = (TabItem)dockTabs.Items[i]!;
					double top = item.TranslatePoint(new Point(0, 0), dockTabs).Y;
					Assert.Equal(firstTop, top, precision: 1);
				}
			} finally {
				host.Close();
			}
		});
	}

	[Fact]
	public void PoolsPanelViewModel_CatalogSegmentedProperties_StayInSync() {
		PoolsPanelViewModel vm = new();
		Assert.Equal(0, vm.SelectedCatalog);
		Assert.True(vm.IsPoolsCatalog);
		Assert.False(vm.IsSetsCatalog);
		Assert.True(vm.IsPoolsEmpty);
		Assert.False(vm.IsSetsEmpty);

		vm.IsSetsCatalog = true;
		Assert.Equal(1, vm.SelectedCatalog);
		Assert.False(vm.IsPoolsCatalog);
		Assert.True(vm.IsSetsCatalog);
		Assert.False(vm.IsPoolsEmpty);
		Assert.True(vm.IsSetsEmpty);

		vm.IsPoolsCatalog = true;
		Assert.Equal(0, vm.SelectedCatalog);
		Assert.True(vm.IsPoolsCatalog);
		Assert.False(vm.IsSetsCatalog);
	}

	private static void EnsureE621ThemeLoaded() {
		Application app = Application.Current!;
		bool hasE621Theme = app.Resources.MergedDictionaries.Any(d =>
			d.Source != null && d.Source.OriginalString.Contains("YiffBrowser.E621;component/Resources/Theme.xaml", StringComparison.OrdinalIgnoreCase));
		if (!hasE621Theme) {
			app.Resources.MergedDictionaries.Add(new ResourceDictionary {
				Source = new Uri("pack://application:,,,/YiffBrowser.E621;component/Resources/Theme.xaml", UriKind.Absolute),
			});
		}
	}
}
