using RW.Common.WPF.Controls;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Tests;

public class UiAuditBatch1Tests {

	[Fact]
	public void LightTheme_AccentControls_PropagateWhiteForegroundToNestedTextAndIcons() {
		WpfTestApplicationHost.Run(() => {
			Application app = Application.Current!;
			SwitchTestTheme(app, isDark: false);
			try {
				TextBlock primaryText = new() { Text = "Confirm" };
				IconView primaryIcon = new() { Icon = IconNameEnum.Search_Regular };
				HorizontalIconText primaryIconText = new() {
					IconName = IconNameEnum.TabAdd_Regular,
					Text = "New Tab",
				};

				StackPanel primaryContent = new() { Orientation = Orientation.Horizontal };
				primaryContent.Children.Add(primaryText);
				primaryContent.Children.Add(primaryIcon);
				primaryContent.Children.Add(primaryIconText);

				Button primaryButton = new() {
					Style = (Style)app.FindResource("ButtonPrimary"),
					Content = primaryContent,
				};

				TextBlock defaultText = new() { Text = "Cancel" };
				IconView defaultIcon = new() { Icon = IconNameEnum.Dismiss_Regular };
				StackPanel defaultContent = new() { Orientation = Orientation.Horizontal };
				defaultContent.Children.Add(defaultText);
				defaultContent.Children.Add(defaultIcon);

				Button defaultButton = new() {
					Style = (Style)app.FindResource("ButtonDefault"),
					Content = defaultContent,
				};

				StackPanel root = new();
				root.Children.Add(primaryButton);
				root.Children.Add(defaultButton);

				Window host = WpfTestApplicationHost.CloakWindow(new WindowBase {
					Width = 400,
					Height = 200,
					Left = -20000,
					Top = -20000,
					Content = root,
				});
				host.Show();
				try {
					host.UpdateLayout();

					SolidColorBrush textBrush = Assert.IsAssignableFrom<SolidColorBrush>(primaryText.Foreground);
					SolidColorBrush iconBrush = Assert.IsAssignableFrom<SolidColorBrush>(primaryIcon.Foreground);
					SolidColorBrush hitBrush = Assert.IsAssignableFrom<SolidColorBrush>(primaryIconText.Foreground);
					SolidColorBrush hitIconBrush = Assert.IsAssignableFrom<SolidColorBrush>(primaryIconText.IconForeground);

					Assert.Equal(Colors.White, textBrush.Color);
					Assert.Equal(Colors.White, iconBrush.Color);
					Assert.Equal(Colors.White, hitBrush.Color);
					Assert.Equal(Colors.White, hitIconBrush.Color);

					SolidColorBrush normalTextBrush = Assert.IsAssignableFrom<SolidColorBrush>(defaultText.Foreground);
					SolidColorBrush normalIconBrush = Assert.IsAssignableFrom<SolidColorBrush>(defaultIcon.Foreground);
					Assert.NotEqual(Colors.White, normalTextBrush.Color);
					Assert.Equal(normalTextBrush.Color, normalIconBrush.Color);
				} finally {
					host.Close();
				}
			} finally {
				SwitchTestTheme(app, isDark: true);
			}
		});
	}

	[Fact]
	public void ClippingBorderSync_ExpandsClipToOuterRenderSizeMinusBorder() {
		WpfTestApplicationHost.Run(() => {
			Border inner = new() { Width = 60, Height = 24 };
			ClippingBorder clippingBorder = new() {
				BorderThickness = new Thickness(1),
				CornerRadius = new CornerRadius(4),
				Width = 180,
				Height = 32,
				Child = inner,
			};

			clippingBorder.Measure(new Size(180, 32));
			clippingBorder.Arrange(new Rect(0, 0, 180, 32));

			RectangleGeometry seedClip = new(new Rect(0, 0, 60, 24), 3.5, 3.5);
			inner.Clip = seedClip;

			ClippingBorderSync.SyncChildClip(clippingBorder);

			RectangleGeometry updated = Assert.IsType<RectangleGeometry>(inner.Clip);
			Assert.Equal(178, updated.Rect.Width, precision: 1);
			Assert.Equal(30, updated.Rect.Height, precision: 1);
		});
	}

	[Fact]
	public void PostTabItem_CoverPreviewFlags_AndOverviewFilter_WorkAsExpected() {
		WpfTestApplicationHost.Run(() => {
			E621MainViewModel vm = CreateHeadlessMainViewModel();
			ViewParameter vp = new() { ModuleType = ModuleType.E621 };
			PostTabItem tab = PostTabItem.CreateHeadlessForTesting(vm, vp, ["wolf", "rating:s"], initialPage: 2);
			TabGroupItem group = new(name: "Favorites", colorHex: "#3B82F6");
			tab.Group = group;

			Assert.False(tab.HasAnyCoverPreview);
			Assert.False(tab.HasMultipleCoverPreviews);
			Assert.True(tab.ShowPageBadge);

			tab.Posts.Add(new E621Post {
				ID = 101,
				Preview = new Preview { URL = "https://static1.e621.net/data/preview/aa/bb/aabb1.jpg" },
			});
			Assert.True(tab.HasAnyCoverPreview);
			Assert.False(tab.HasMultipleCoverPreviews);

			tab.Posts.Add(new E621Post {
				ID = 102,
				Preview = new Preview { URL = "https://static1.e621.net/data/preview/aa/bb/aabb2.jpg" },
			});
			Assert.True(tab.HasAnyCoverPreview);
			Assert.True(tab.HasMultipleCoverPreviews);

			Assert.True(E621MainViewModel.MatchesOverviewFilter(tab, "wolf fav p2"));
			Assert.True(E621MainViewModel.MatchesOverviewFilter(tab, "rating:s"));
			Assert.False(E621MainViewModel.MatchesOverviewFilter(tab, "wolf dragon"));

			tab.Dispose();
		});
	}

	[Fact]
	public void TabControlCustomMain_PlacesRightActionPanelInDedicatedColumnAndWiresNewTabButton() {
		WpfTestApplicationHost.Run(() => {
			EnsureE621ThemeLoaded();
			int newTabClicks = 0;
			RelayTestCommand cmd = new(() => newTabClicks++);

			TabControlEx tabControl = new() {
				Style = (Style)Application.Current!.FindResource("TabControl.Custom.Main"),
				NewTabCommand = cmd,
				TabStripPlacement = Dock.Top,
				Width = 500,
				Height = 160,
			};
			tabControl.Items.Add(new TabItemEx { Header = "Tab 1" });

			Window host = WpfTestApplicationHost.CloakWindow(new Window {
				Width = 520,
				Height = 200,
				Left = -20000,
				Top = -20000,
				Content = tabControl,
			});
			host.Show();
			try {
				host.UpdateLayout();

				Border? rightActionPanel = tabControl.Template.FindName("rightActionPanel", tabControl) as Border;
				Button? newTabButton = tabControl.Template.FindName("NewTabButton1", tabControl) as Button;
				Assert.NotNull(rightActionPanel);
				Assert.NotNull(newTabButton);
				Assert.Equal(1, Grid.GetColumn(rightActionPanel!));
				Assert.Same(cmd, newTabButton!.Command);

				newTabButton.Command.Execute(null);
				Assert.Equal(1, newTabClicks);
			} finally {
				host.Close();
			}
		});
	}

	private static E621MainViewModel CreateHeadlessMainViewModel() =>
		(E621MainViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(E621MainViewModel));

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

	private static void SwitchTestTheme(Application app, bool isDark) {
		Collection<ResourceDictionary> dicts = app.Resources.MergedDictionaries;
		string hcColorName = isDark ? "Dark.xaml" : "Light.xaml";
		Uri hcUri = new($"pack://application:,,,/HandyControl;component/Themes/Basic/Colors/{hcColorName}", UriKind.Absolute);
		Uri ybUri = new($"pack://application:,,,/YiffBrowser.Resources;component/{hcColorName}", UriKind.Absolute);

		for (int i = 0; i < dicts.Count; i++) {
			string? src = dicts[i].Source?.OriginalString;
			if (src == null) {
				continue;
			}
			if (src.Contains("HandyControl;component/Themes/Basic/Colors/", StringComparison.OrdinalIgnoreCase)) {
				dicts[i] = new ResourceDictionary { Source = hcUri };
			} else if (src.Contains("YiffBrowser.Resources;component/", StringComparison.OrdinalIgnoreCase)
				&& (src.Contains("Dark.xaml", StringComparison.OrdinalIgnoreCase) || src.Contains("Light.xaml", StringComparison.OrdinalIgnoreCase))) {
				dicts[i] = new ResourceDictionary { Source = ybUri };
			}
		}
	}

	private sealed class RelayTestCommand(Action execute) : ICommand {
		public event EventHandler? CanExecuteChanged { add { } remove { } }
		public bool CanExecute(object? parameter) => true;
		public void Execute(object? parameter) => execute();
	}
}
