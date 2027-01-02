using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views;
using E621File = YiffBrowser.E621.Models.E621.File;

namespace YiffBrowser.E621.Tests;

public class SlidePanelTests {

	private static ResourceDictionary LoadE621Theme() => new() {
		Source = new Uri("pack://application:,,,/YiffBrowser.E621;component/Resources/Theme.xaml", UriKind.Absolute),
	};

	private static ListBoxEx CreateStyledSlideListBox(ResourceDictionary e621Theme) {
		FrameworkElementFactory panelFactory = new(typeof(VirtualizingStackPanel));
		panelFactory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

		FrameworkElementFactory itemFactory = new(typeof(SlidePanelImageControl));
		itemFactory.SetValue(FrameworkElement.WidthProperty, 80.0);
		itemFactory.SetValue(FrameworkElement.HeightProperty, 80.0);

		ListBoxEx listBox = new() {
			Padding = new Thickness(2),
			Style = (Style)e621Theme["ListBox.SlidePanel"],
			ItemsPanel = new ItemsPanelTemplate(panelFactory),
			ItemTemplate = new DataTemplate { VisualTree = itemFactory },
		};
		ScrollViewer.SetCanContentScroll(listBox, true);
		VirtualizingPanel.SetIsVirtualizing(listBox, true);
		VirtualizingPanel.SetVirtualizationMode(listBox, VirtualizationMode.Recycling);
		VirtualizingPanel.SetScrollUnit(listBox, ScrollUnit.Pixel);
		return listBox;
	}

	[Fact]
	public void SlidePanel_UsesPixelScrollUnit_And_ControlledWheelStep() {
		Assert.Equal(180.0, PostDetailView.ComputeWheelDeltaPixels(-120), precision: 3);
		Assert.Equal(-180.0, PostDetailView.ComputeWheelDeltaPixels(120), precision: 3);
		Assert.Equal(90.0, PostDetailView.ComputeWheelDeltaPixels(-60), precision: 3);
		Assert.Equal(0.0, PostDetailView.ComputeWheelDeltaPixels(0), precision: 3);

		WpfTestApplicationHost.Run(() => {
			ResourceDictionary theme = LoadE621Theme();
			ListBoxEx listBox = CreateStyledSlideListBox(theme);
			listBox.Resources.MergedDictionaries.Add(theme);
			listBox.Measure(new Size(900, 96));
			listBox.Arrange(new Rect(0, 0, 900, 96));
			listBox.UpdateLayout();

			Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(listBox));
			ScrollViewer? sv = listBox.TemplateScrollViewer;
			Assert.NotNull(sv);
			Assert.True(YiffBrowser.BaseFramework.Controls.ScrollViewerAssist.GetWheelScrollsHorizontally(sv!));
		});
	}

	[Fact]
	public void ComputeCenteredHorizontalOffset_PlacesItemAtViewportMidpoint_AndClampsEdges() {
		double centered = PostDetailView.ComputeCenteredHorizontalOffset(
			currentHorizontalOffset: 400.0,
			itemViewportLeft: 620.0,
			itemWidth: 84.0,
			viewportWidth: 800.0,
			scrollableWidth: 3000.0);
		Assert.Equal(662.0, centered, precision: 3);

		double leading = PostDetailView.ComputeCenteredHorizontalOffset(
			currentHorizontalOffset: 20.0,
			itemViewportLeft: 10.0,
			itemWidth: 84.0,
			viewportWidth: 800.0,
			scrollableWidth: 3000.0);
		Assert.Equal(0.0, leading, precision: 3);

		double trailing = PostDetailView.ComputeCenteredHorizontalOffset(
			currentHorizontalOffset: 2950.0,
			itemViewportLeft: 700.0,
			itemWidth: 84.0,
			viewportWidth: 800.0,
			scrollableWidth: 3000.0);
		Assert.Equal(3000.0, trailing, precision: 3);
	}

	[Fact]
	public void SlidePanel_CenterListBoxSelection_CentersFarVirtualizedItem_AndDeferredCollapsedToVisible() {
		WpfTestApplicationHost.Run(() => {
			ResourceDictionary theme = LoadE621Theme();
			ObservableCollection<E621Post> posts = [];
			for (int i = 1; i <= 60; i++) {
				posts.Add(CreateTestPost(1000 + i, "png"));
			}

			Window hostWindow = WpfTestApplicationHost.CloakWindow(new Window {
				Width = 960,
				Height = 140,
				WindowStyle = WindowStyle.None,
				WindowStartupLocation = WindowStartupLocation.Manual,
				ShowActivated = false,
				ShowInTaskbar = false,
				Left = -10000,
				Top = -10000,
			});
			hostWindow.Resources.MergedDictionaries.Add(theme);

			try {
				ListBoxEx listBox = CreateStyledSlideListBox(theme);
				listBox.ItemsSource = posts;
				listBox.SelectedItem = posts[30];
				listBox.Visibility = Visibility.Collapsed;
				hostWindow.Content = listBox;
				hostWindow.Show();
				hostWindow.UpdateLayout();

				// While collapsed, centering defers cleanly and keeps pendingImmediateCenter = true
				bool pendingImmediate = false;
				bool centeredWhileCollapsed = PostDetailView.CenterListBoxSelection(listBox, 30, animate: true, ref pendingImmediate);
				Assert.False(centeredWhileCollapsed);
				Assert.True(pendingImmediate);

				// Once expanded / visible, centering snaps post #30 right to the horizontal center of the strip
				listBox.Visibility = Visibility.Visible;
				hostWindow.UpdateLayout();

				bool centered = PostDetailView.CenterListBoxSelection(listBox, 30, animate: false, ref pendingImmediate);
				listBox.UpdateLayout();

				Assert.True(centered);
				Assert.False(pendingImmediate);
				ScrollViewer? sv = listBox.TemplateScrollViewer;
				Assert.NotNull(sv);

				FrameworkElement? container = listBox.ItemContainerGenerator.ContainerFromIndex(30) as FrameworkElement;
				Assert.NotNull(container);

				Rect bounds = container!.TransformToAncestor(sv!).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
				double itemMidpoint = bounds.Left + (bounds.Width * 0.5);
				double viewportMidpoint = sv.ViewportWidth * 0.5;
				Assert.InRange(Math.Abs(itemMidpoint - viewportMidpoint), 0.0, 2.0);

				// First item clamps to 0
				listBox.SelectedItem = posts[0];
				Assert.True(PostDetailView.CenterListBoxSelection(listBox, 0, animate: false, ref pendingImmediate));
				listBox.UpdateLayout();
				Assert.Equal(0.0, sv.HorizontalOffset, precision: 2);

				// Last item clamps to ScrollableWidth
				int lastIdx = posts.Count - 1;
				listBox.SelectedItem = posts[lastIdx];
				Assert.True(PostDetailView.CenterListBoxSelection(listBox, lastIdx, animate: false, ref pendingImmediate));
				listBox.UpdateLayout();
				Assert.Equal(sv.ScrollableWidth, sv.HorizontalOffset, precision: 2);
			} finally {
				hostWindow.Close();
			}
		});
	}

	[Fact]
	public void SlidePanelImageControl_EvaluatesMediaSoundAndStatusBadges() {
		WpfTestApplicationHost.Run(() => {
			SlidePanelImageControl control = new();

			// Static PNG hides media pill to keep static thumbnails clean
			E621Post pngPost = CreateTestPost(101, "png", width: 1920, height: 1080);
			control.Post = pngPost;
			Assert.False(control.HasMediaBadge);
			Assert.False(control.IsVideoMedia);
			Assert.Equal(string.Empty, control.MediaBadgeText);
			Assert.False(control.HasSoundWarningBadge);

			// GIF shows GIF pill without video icon
			E621Post gifPost = CreateTestPost(102, "gif");
			control.Post = gifPost;
			Assert.True(control.HasMediaBadge);
			Assert.False(control.IsVideoMedia);
			Assert.Equal("GIF", control.MediaBadgeText);

			// WEBM with duration + sound_warning tag shows video icon, rounded seconds, and sound indicator
			E621Post webmPost = CreateTestPost(103, "webm", duration: "14.4", generalTags: ["animated", "sound_warning"]);
			webmPost.IsFavorited = true;
			control.Post = webmPost;
			control.IsPostSelected = true;
			control.IsDownloaded = true;

			Assert.True(control.HasMediaBadge);
			Assert.True(control.IsVideoMedia);
			Assert.Equal("14s", control.MediaBadgeText);
			Assert.True(control.HasSoundWarningBadge);

			control.UpdateToolTipContent();
			StackPanel toolTipPanel = Assert.IsType<StackPanel>(control.ToolTip);
			Assert.Equal(3, toolTipPanel.Children.Count);
			TextBlock statusLine = Assert.IsType<TextBlock>(toolTipPanel.Children[2]);
			Assert.Equal(Visibility.Visible, statusLine.Visibility);
			Assert.Contains("✓", statusLine.Text);
			Assert.Contains("↓", statusLine.Text);
			Assert.Contains("♥", statusLine.Text);
		});
	}

	[Fact]
	public void SyncListBoxSelectionById_MatchesDistinctPostReferenceAndLatePopulatedItems() {
		WpfTestApplicationHost.Run(() => {
			ListBox listBox = new();
			ObservableCollection<E621Post> items = [];
			listBox.ItemsSource = items;

			bool syncing = false;
			// Before items arrive (e.g. cold session restore), returns false cleanly
			Assert.False(PostDetailView.SyncListBoxSelectionById(listBox, 1025, ref syncing));
			Assert.Equal(-1, listBox.SelectedIndex);

			// Populate items with distinct E621Post instances
			for (int i = 0; i < 40; i++) {
				items.Add(CreateTestPost(1000 + i, "png"));
			}

			Assert.True(PostDetailView.SyncListBoxSelectionById(listBox, 1025, ref syncing));
			Assert.False(syncing);
			Assert.Equal(25, listBox.SelectedIndex);
			E621Post selected = Assert.IsType<E621Post>(listBox.SelectedItem);
			Assert.Equal(1025, selected.ID);
		});
	}

	[Fact]
	public void PostIsSelectedMultiConverter_ReturnsFalseForInvalidInputs() {
		PostIsSelectedMultiConverter converter = new();
		Assert.Equal(false, converter.Convert([], typeof(bool), null!, CultureInfo.InvariantCulture));
		Assert.Equal(false, converter.Convert([new object(), 0, new object()], typeof(bool), null!, CultureInfo.InvariantCulture));
	}

	private static E621Post CreateTestPost(
		int id,
		string ext,
		int width = 1200,
		int height = 900,
		string? duration = null,
		List<string>? generalTags = null) => new() {
			ID = id,
			Duration = duration,
			File = new E621File {
				Ext = ext,
				Width = width,
				Height = height,
				Size = 204800,
				URL = $"https://static1.e621.net/data/00/00/{id}.{ext}",
			},
			Sample = new Sample {
				Has = true,
				Width = width,
				Height = height,
				URL = $"https://static1.e621.net/data/sample/00/00/{id}.jpg",
			},
			Preview = new Preview {
				Width = 150,
				Height = 150,
				URL = $"https://static1.e621.net/data/preview/00/00/{id}.jpg",
			},
			Tags = new Tags {
				General = generalTags ?? [],
			},
		};
}
