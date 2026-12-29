using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public sealed class MasonryVirtualizationTests {
	[Theory]
	[InlineData(Orientation.Horizontal, 200.0, 12.0, 1000.0)]
	[InlineData(Orientation.Horizontal, 180.0, 10.0, 1320.0)]
	[InlineData(Orientation.Vertical, 180.0, 120.0, 740.0)]
	public void SkylinePlacement_MatchesReferenceRectangleSplitter_BitForBitAcrossVariableSpans(
		Orientation orientation,
		double itemWidth,
		double itemHeight,
		double availablePrimaryExtent
	) {
		Random rng = new(424242);
		const int itemCount = 360;
		bool isHorizontal = orientation == Orientation.Horizontal;
		double laneUnit = isHorizontal ? itemWidth : itemHeight;
		double crossStep = isHorizontal ? itemHeight : itemWidth;

		List<Size> elementSizes = new(itemCount);
		List<int> primarySpans = new(itemCount);
		double maxPrimary = 0;

		for (int i = 0; i < itemCount; i++) {
			int colSpan = isHorizontal ? (i % 17 == 0 ? 2 : 1) : rng.Next(1, 14);
			int rowSpan = isHorizontal ? rng.Next(6, 32) : (i % 13 == 0 ? 2 : 1);
			Size sz = new(colSpan * itemWidth, rowSpan * itemHeight);
			elementSizes.Add(sz);
			primarySpans.Add(isHorizontal ? colSpan : rowSpan);
			maxPrimary = Math.Max(maxPrimary, isHorizontal ? sz.Width : sz.Height);
		}

		double estateExtent = Math.Max(availablePrimaryExtent, maxPrimary);
		int laneCount = VariableSizedWrapGrid.ComputeExactLaneCount(estateExtent, laneUnit, primarySpans);

		List<Rect> skylineRects = new(itemCount);
		double[] skyline = new double[laneCount];
		Size skylineDesired = isHorizontal
			? new Size(availablePrimaryExtent, 0)
			: new Size(0, availablePrimaryExtent);
		VariableSizedWrapGrid.PlaceElementsSkyline(
			elementSizes,
			primarySpans,
			laneCount,
			laneUnit,
			crossStep,
			isHorizontal,
			skyline,
			skylineRects,
			ref skylineDesired);

		List<Rect> referencePlots = [
			new Rect(
				new Point(0, 0),
				isHorizontal
					? new Size(estateExtent, double.MaxValue)
					: new Size(double.MaxValue, estateExtent)),
		];
		List<Rect> referenceRects = new(itemCount);
		Size referenceDesired = isHorizontal
			? new Size(availablePrimaryExtent, 0)
			: new Size(0, availablePrimaryExtent);

		for (int i = 0; i < itemCount; i++) {
			Size sz = elementSizes[i];
			Point loc = VariableSizedWrapGrid.PlaceElementReference(sz, ref referencePlots, itemWidth, itemHeight, orientation, strictItemOrder: true);
			Rect r = new(loc, sz);
			referenceRects.Add(r);
			referenceDesired.Width = Math.Max(referenceDesired.Width, r.Right);
			referenceDesired.Height = Math.Max(referenceDesired.Height, r.Bottom);
		}

		Assert.Equal(referenceRects.Count, skylineRects.Count);
		for (int i = 0; i < itemCount; i++) {
			Assert.Equal(referenceRects[i], skylineRects[i]);
		}
		Assert.Equal(referenceDesired, skylineDesired);
	}

	[Fact]
	public void VariableSizedWrapGrid_MeasuresAndArranges1600MasonryItems_InMilliseconds_WithAccurateItemRects() {
		WpfTestApplicationHost.Run(() => {
			VariableSizedWrapGrid grid = new() {
				Orientation = Orientation.Horizontal,
				ItemWidth = 200,
				ItemHeight = 10,
				StrictItemOrder = true,
				LatchItemSize = true,
			};

			Random rng = new(20261229);
			for (int i = 0; i < 1600; i++) {
				Border child = new();
				VariableSizedWrapGrid.SetColumnSpan(child, 1);
				VariableSizedWrapGrid.SetRowSpan(child, rng.Next(12, 34));
				grid.Children.Add(child);
			}

			Stopwatch sw = Stopwatch.StartNew();
			grid.Measure(new Size(1240, double.PositiveInfinity));
			grid.Arrange(new Rect(new Point(0, 0), grid.DesiredSize));
			sw.Stop();

			Assert.Equal(1600, grid.ItemRects.Count);
			Assert.True(grid.DesiredSize.Height > 4000);
			Assert.True(sw.ElapsedMilliseconds < 1500, $"1600-item masonry layout took {sw.ElapsedMilliseconds} ms");
		});
	}

	[Fact]
	public void PostImageLoader_DefersCacheSubscriptionUntilInitialized_AndDetachesOnOffscreenSuspend() {
		E621Post post = new() {
			ID = 889900,
			Preview = new Preview { URL = "https://static1.e926.net/data/preview/aa/bb/aabbccddeeff00112233445566778899.jpg" },
			Sample = new Sample { URL = "https://static1.e926.net/data/sample/aa/bb/aabbccddeeff00112233445566778899.jpg" },
		};

		using PostImageLoader loader = new(post, subscribeImmediately: false);
		Assert.False(loader.IsSubscribed);

		loader.EnsureSubscribed();
		Assert.True(loader.IsSubscribed);

		loader.SuspendOffscreen();
		Assert.False(loader.IsSubscribed);
	}

	private sealed class DummyGridItem(int colSpan, int rowSpan) : IVariableSizedGridItem {
		private int colSpanValue = colSpan;
		private int rowSpanValue = rowSpan;

		public event PropertyChangedEventHandler? PropertyChanged;

		public int ColSpan {
			get => colSpanValue;
			set {
				if (colSpanValue != value) {
					colSpanValue = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ColSpan)));
				}
			}
		}

		public int RowSpan {
			get => rowSpanValue;
			set {
				if (rowSpanValue != value) {
					rowSpanValue = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowSpan)));
				}
			}
		}
	}

	[Fact]
	public void PostCardListBox_UsesMasonryItemRectsForSpatialCursor_AndUnsubscribesClearedItems() {
		WpfTestApplicationHost.Run(() => {
			const string listTemplateXaml = """
				<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
				                 xmlns:hc="https://handyorg.github.io/handycontrol"
				                 xmlns:bf="clr-namespace:YiffBrowser.BaseFramework.Controls;assembly=YiffBrowser.BaseFramework"
				                 TargetType="{x:Type bf:VariableSizedWrapGridView}">
					<hc:ScrollViewer Name="PART_ScrollViewer"
					                 CanContentScroll="False"
					                 HorizontalScrollBarVisibility="Disabled"
					                 VerticalScrollBarVisibility="Auto">
						<StackPanel>
							<ItemsPresenter/>
						</StackPanel>
					</hc:ScrollViewer>
				</ControlTemplate>
				""";

			const string itemsPanelXaml = """
				<ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				                    xmlns:bf="clr-namespace:YiffBrowser.BaseFramework.Controls;assembly=YiffBrowser.BaseFramework">
					<bf:VariableSizedWrapGrid
						HorizontalChildrenAlignment="Stretch"
						ItemWidth="120"
						ItemHeight="10"
						Orientation="Horizontal"
						VerticalChildrenAlignment="Stretch"/>
				</ItemsPanelTemplate>
				""";

			const string itemTemplateXaml = """
				<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
				                 xmlns:c1="clr-namespace:YiffBrowser.E621.Controls;assembly=YiffBrowser.E621"
				                 TargetType="{x:Type c1:PostCardListBoxItem}">
					<Border>
						<ContentPresenter/>
					</Border>
				</ControlTemplate>
				""";

			Style containerStyle = new(typeof(PostCardListBoxItem));
			containerStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(itemTemplateXaml)));
			containerStyle.Setters.Add(new Setter(UIElement.FocusableProperty, true));

			PostCardListBox listBox = new() {
				Width = 380,
				Height = 260,
				EnableKeyDown = false,
				Template = (ControlTemplate)XamlReader.Parse(listTemplateXaml),
				ItemsPanel = (ItemsPanelTemplate)XamlReader.Parse(itemsPanelXaml),
				ItemContainerStyle = containerStyle,
			};

			List<DummyGridItem> items = [];
			for (int i = 0; i < 60; i++) {
				DummyGridItem item = new(1, 14 + (i % 5) * 2);
				items.Add(item);
				listBox.Items.Add(item);
			}

			Window host = WpfTestApplicationHost.CloakWindow(new Window {
				Width = 400,
				Height = 300,
				WindowStyle = WindowStyle.None,
				Content = listBox,
			});

			try {
				host.Show();
				host.UpdateLayout();

				listBox.SetKeyboardCursorIndex(0, bringIntoView: false, focusContainer: false);
				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Right));
				Assert.Equal(1, listBox.KeyboardCursorIndex);
				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Down));
				Assert.True(listBox.KeyboardCursorIndex >= 3);

				// Updating RowSpan updates attached span in O(1) via itemContainers map
				items[0].RowSpan = 28;
				host.UpdateLayout();
				PostCardListBoxItem container0 = Assert.IsType<PostCardListBoxItem>(listBox.ItemContainerGenerator.ContainerFromIndex(0));
				Assert.Equal(280.0, container0.ActualHeight, precision: 1);

				// Removing an item cleanly unsubscribes PropertyChanged without throwing or leaking
				DummyGridItem removed = items[59];
				listBox.Items.Remove(removed);
				removed.RowSpan = 40;
			} finally {
				host.Close();
			}
		});
	}
}
