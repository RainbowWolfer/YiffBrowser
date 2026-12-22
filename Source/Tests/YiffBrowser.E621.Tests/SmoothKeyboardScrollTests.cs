using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;

namespace YiffBrowser.E621.Tests;

public class SmoothKeyboardScrollTests {

	[Fact]
	public void PostCardListBox_MoveKeyboardCursor_GlidesSmoothlyWithoutInstantFocusTeleport_AndDetachesWhenDone() {
		WpfTestApplicationHost.Run(() => {
			LeftHandNavigationHelper.AllowHeadlessSmoothScrollForTesting = true;
			HwndSource? hwndSource = null;
			try {
				PostCardListBox listBox = CreateTemplatedPostCardListBox(itemCount: 12);
				hwndSource = CreateHiddenHwndHost(listBox, width: 420, height: 320);

				listBox.Measure(new Size(420, 320));
				listBox.Arrange(new Rect(0, 0, 420, 320));
				listBox.UpdateLayout();

				ScrollViewer sv = Assert.IsAssignableFrom<ScrollViewer>(listBox.ScrollViewer);
				Assert.True(sv.ScrollableHeight > 400);
				Assert.Equal(0.0, sv.VerticalOffset, precision: 2);

				// Row 0 (items 0, 1): y = 0..180
				// Row 1 (items 2, 3): y = 180..360 (bottom 360 exceeds viewport 320 - padding 48 = 272 -> target = 360 - 320 + 48 = 88)
				listBox.SetKeyboardCursorIndex(0, bringIntoView: false, focusContainer: true, smoothScroll: true);
				Assert.Equal(0.0, sv.VerticalOffset, precision: 2);

				bool moved = listBox.MoveKeyboardCursor(NavDirection.Down);
				Assert.True(moved);
				Assert.Equal(2, listBox.KeyboardCursorIndex);

				// Must NOT have teleported immediately on MoveKeyboardCursor / container.Focus()!
				listBox.UpdateLayout();
				Assert.Equal(0.0, sv.VerticalOffset, precision: 2);
				Assert.True(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out double targetY));
				Assert.True(targetY > 50.0);
				Assert.True(LeftHandNavigationHelper.IsSmoothRenderingHookAttached);

				// Advance several 16ms frames: offset must monotonically increase through intermediate positions
				LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);
				double frame1 = sv.VerticalOffset;
				Assert.True(frame1 > 5.0 && frame1 < targetY - 5.0, $"Expected smooth intermediate frame1, got {frame1} (target {targetY})");

				LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);
				double frame2 = sv.VerticalOffset;
				Assert.True(frame2 > frame1 && frame2 < targetY, $"Expected frame2 ({frame2}) > frame1 ({frame1})");

				// Run remaining frames (~400ms total) until settled
				for (int i = 0; i < 30; i++) {
					LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);
				}

				Assert.Equal(targetY, sv.VerticalOffset, precision: 1);
				Assert.False(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out _));
				Assert.False(LeftHandNavigationHelper.IsSmoothRenderingHookAttached);
			} finally {
				if (hwndSource?.RootVisual is PostCardListBox lb && lb.ScrollViewer != null) {
					LeftHandNavigationHelper.CancelSmoothVerticalScroll(lb.ScrollViewer);
				}
				hwndSource?.Dispose();
				LeftHandNavigationHelper.AllowHeadlessSmoothScrollForTesting = false;
			}
		});
	}

	[Fact]
	public void PostCardListBox_RapidMultiStepDownAndHorizontalMove_PreservesTargetAndCancelsOnExternalScroll() {
		WpfTestApplicationHost.Run(() => {
			LeftHandNavigationHelper.AllowHeadlessSmoothScrollForTesting = true;
			HwndSource? hwndSource = null;
			try {
				PostCardListBox listBox = CreateTemplatedPostCardListBox(itemCount: 16);
				hwndSource = CreateHiddenHwndHost(listBox, width: 420, height: 320);

				listBox.Measure(new Size(420, 320));
				listBox.Arrange(new Rect(0, 0, 420, 320));
				listBox.UpdateLayout();

				ScrollViewer sv = Assert.IsAssignableFrom<ScrollViewer>(listBox.ScrollViewer);
				listBox.SetKeyboardCursorIndex(0, bringIntoView: false, focusContainer: true, smoothScroll: true);

				// Press Down twice rapidly while mid-flight
				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Down)); // Row 1 (index 2)
				Assert.True(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out double targetRow1));
				LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);

				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Down)); // Row 2 (index 4)
				Assert.True(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out double targetRow2));
				Assert.True(targetRow2 > targetRow1 + 100.0);

				// Pressing Right onto index 5 (same Row 2) mid-glide must NOT shorten or cancel targetRow2
				LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);
				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Right));
				Assert.Equal(5, listBox.KeyboardCursorIndex);
				Assert.True(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out double targetAfterRight));
				Assert.Equal(targetRow2, targetAfterRight, precision: 2);

				// Simulate external scrollbar/touch jump -> smooth scroll must cancel immediately without fighting
				sv.ScrollToVerticalOffset(500.0);
				sv.UpdateLayout();
				LeftHandNavigationHelper.StepSmoothScrollForTesting(0.016);
				Assert.Equal(500.0, sv.VerticalOffset, precision: 1);
				Assert.False(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out _));
				Assert.False(LeftHandNavigationHelper.IsSmoothRenderingHookAttached);

				// Explicit ScrollToTop on page change cancels active smooth scroll immediately
				Assert.True(listBox.MoveKeyboardCursor(NavDirection.Down));
				Assert.True(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out _));
				LeftHandNavigationHelper.ScrollToTop(sv);
				sv.UpdateLayout();
				Assert.Equal(0.0, sv.VerticalOffset, precision: 2);
				Assert.False(LeftHandNavigationHelper.TryGetSmoothVerticalTarget(sv, out _));
				Assert.False(LeftHandNavigationHelper.IsSmoothRenderingHookAttached);
			} finally {
				if (hwndSource?.RootVisual is PostCardListBox lb && lb.ScrollViewer != null) {
					LeftHandNavigationHelper.CancelSmoothVerticalScroll(lb.ScrollViewer);
				}
				hwndSource?.Dispose();
				LeftHandNavigationHelper.AllowHeadlessSmoothScrollForTesting = false;
			}
		});
	}

	private static PostCardListBox CreateTemplatedPostCardListBox(int itemCount) {
		const string listTemplateXaml = """
			<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
			                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
			                 xmlns:hc="https://handyorg.github.io/handycontrol"
			                 xmlns:bf="clr-namespace:YiffBrowser.BaseFramework.Controls;assembly=YiffBrowser.BaseFramework"
			                 TargetType="{x:Type bf:VariableSizedWrapGridView}">
				<hc:ScrollViewer Name="PART_ScrollViewer"
				                 CanContentScroll="False"
				                 HorizontalScrollBarVisibility="Disabled"
				                 IsInertiaEnabled="True"
				                 VerticalScrollBarVisibility="Auto">
					<ItemsPresenter/>
				</hc:ScrollViewer>
			</ControlTemplate>
			""";

		const string itemsPanelXaml = """
			<ItemsPanelTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
				<WrapPanel ItemWidth="190" ItemHeight="180" Orientation="Horizontal"/>
			</ItemsPanelTemplate>
			""";

		const string itemTemplateXaml = """
			<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
			                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
			                 xmlns:c1="clr-namespace:YiffBrowser.E621.Controls;assembly=YiffBrowser.E621"
			                 TargetType="{x:Type c1:PostCardListBoxItem}">
				<Border Width="186" Height="176" Margin="2">
					<ContentPresenter/>
				</Border>
			</ControlTemplate>
			""";

		Style containerStyle = new(typeof(PostCardListBoxItem));
		containerStyle.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(itemTemplateXaml)));
		containerStyle.Setters.Add(new Setter(UIElement.FocusableProperty, true));

		PostCardListBox listBox = new() {
			Width = 420,
			Height = 320,
			EnableKeyDown = false,
			Template = (ControlTemplate)XamlReader.Parse(listTemplateXaml),
			ItemsPanel = (ItemsPanelTemplate)XamlReader.Parse(itemsPanelXaml),
			ItemContainerStyle = containerStyle,
		};

		for (int i = 0; i < itemCount; i++) {
			listBox.Items.Add(new Border { Width = 180, Height = 170 });
		}

		listBox.ApplyTemplate();
		return listBox;
	}

	private static HwndSource CreateHiddenHwndHost(Visual rootVisual, int width, int height) {
		HwndSourceParameters parameters = new("YiffBrowser_SmoothScrollTestHost") {
			PositionX = -32000,
			PositionY = -32000,
			Width = width,
			Height = height,
			WindowStyle = 0, // Hidden window: zero taskbar entry and zero desktop focus steal
			ExtendedWindowStyle = 0x08000080, // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
		};
		return new HwndSource(parameters) {
			RootVisual = rootVisual,
		};
	}
}
