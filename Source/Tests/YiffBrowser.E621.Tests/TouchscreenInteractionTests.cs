using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public class TouchscreenInteractionTests {

	[Fact]
	public void ImageViewer_ApplyManipulationDelta_PinchZoomsAndPansAndClamps() {
		RunOnSta(() => {
			ImageViewer viewer = new();
			Assert.True(viewer.IsManipulationEnabled);

			PropertyInfo origW = typeof(ImageViewer).GetProperty("ImageOriginalWidth", BindingFlags.Instance | BindingFlags.NonPublic)!;
			PropertyInfo origH = typeof(ImageViewer).GetProperty("ImageOriginalHeight", BindingFlags.Instance | BindingFlags.NonPublic)!;
			FieldInfo isLoadedField = typeof(ImageViewer).GetField("_isLoaded", BindingFlags.Instance | BindingFlags.NonPublic)!;
			origW.SetValue(viewer, 1000d);
			origH.SetValue(viewer, 1000d);
			isLoadedField.SetValue(viewer, true);

			viewer.Measure(new Size(500, 500));
			viewer.Arrange(new Rect(0, 0, 500, 500));
			viewer.Initialize();

			double fitScale = viewer.ImageScale;
			Assert.Equal(0.5, fitScale, 3);

			// Pinch out (zoom in) around viewport center.
			viewer.ApplyManipulationDelta(new Point(250, 250), new Vector(2.0, 2.0), new Vector(0, 0));
			Assert.Equal(1.0, viewer.ImageScale, 3);
			Assert.Equal(-250, viewer.ImageMargin.Left, 2);
			Assert.Equal(-250, viewer.ImageMargin.Top, 2);

			// Pan right/down by (+100, +80).
			viewer.ApplyManipulationDelta(new Point(250, 250), new Vector(1.0, 1.0), new Vector(100, 80));
			Assert.Equal(-150, viewer.ImageMargin.Left, 2);
			Assert.Equal(-170, viewer.ImageMargin.Top, 2);

			// Pinch in past fit scale must clamp cleanly at fit scale (0.5).
			viewer.ApplyManipulationDelta(new Point(250, 250), new Vector(0.1, 0.1), new Vector(0, 0));
			Assert.Equal(fitScale, viewer.ImageScale, 3);
		});
	}

	[Fact]
	public void RelationsGraphView_ApplyViewportManipulation_PinchZoomsAroundAnchorAndPans() {
		RunOnSta(() => {
			RelationsGraphView view = (RelationsGraphView)RuntimeHelpers.GetUninitializedObject(typeof(RelationsGraphView));
			ScaleTransform worldScale = new(1.0, 1.0);
			TranslateTransform worldTranslate = new(0.0, 0.0);

			typeof(RelationsGraphView).GetField("WorldScale", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(view, worldScale);
			typeof(RelationsGraphView).GetField("WorldTranslate", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(view, worldTranslate);

			// Anchor at (200, 100), scale x2 => translate shifts to (-200, -100) so anchor world point stays fixed.
			view.ApplyViewportManipulation(new Point(200, 100), new Vector(2.0, 2.0), new Vector(0, 0));
			Assert.Equal(2.0, worldScale.ScaleX, 3);
			Assert.Equal(2.0, worldScale.ScaleY, 3);
			Assert.Equal(-200.0, worldTranslate.X, 3);
			Assert.Equal(-100.0, worldTranslate.Y, 3);

			// Translate by (+45, -30).
			view.ApplyViewportManipulation(new Point(200, 100), new Vector(1.0, 1.0), new Vector(45, -30));
			Assert.Equal(-155.0, worldTranslate.X, 3);
			Assert.Equal(-130.0, worldTranslate.Y, 3);

			// Pinch out beyond MaxScale (4.0) clamps to 4.0.
			view.ApplyViewportManipulation(new Point(200, 100), new Vector(10.0, 10.0), new Vector(0, 0));
			Assert.Equal(4.0, worldScale.ScaleX, 3);
		});
	}

	[Fact]
	public void ListBoxItemClickExtension_HandlesContentElementWithoutThrowing() {
		RunOnSta(() => {
			ListBoxItem item = new();
			TextBlock textBlock = new();
			Run run = new("plain");
			textBlock.Inlines.Add(run);
			item.Content = textBlock;

			Assert.False(ListBoxItemClickExtension.TestIsUnderInteractive(run));

			Button button = new() {
				Template = new ControlTemplate(typeof(Button)) {
					VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)),
				},
			};
			TextBlock buttonText = new();
			Run buttonRun = new("btn");
			buttonText.Inlines.Add(buttonRun);
			button.Content = buttonText;
			item.Content = button;
			item.Measure(new Size(200, 40));
			item.Arrange(new Rect(0, 0, 200, 40));
			item.UpdateLayout();

			Assert.True(ListBoxItemClickExtension.TestIsUnderInteractive(buttonRun));
			Assert.True(ListBoxItemClickExtension.ClickDragThreshold >= 10.0);
		});
	}

	[Fact]
	public void AllDragSourceElements_DeclareTouchFriendlyDragThresholds() {
		string repoRoot = FindRepoRoot();
		string sourceDir = Path.Combine(repoRoot, "Source");
		string[] xamlFiles = Directory.GetFiles(sourceDir, "*.xaml", SearchOption.AllDirectories);

		Regex elementRegex = new(@"<[A-Za-z0-9_.:]+[^>]*?dd:DragDrop\.IsDragSource=""True""[^>]*?>", RegexOptions.Singleline);
		Regex minHRegex = new(@"dd:DragDrop\.MinimumHorizontalDragDistance=""([0-9.]+)""");
		Regex minVRegex = new(@"dd:DragDrop\.MinimumVerticalDragDistance=""([0-9.]+)""");

		int count = 0;
		List<string> violations = [];

		foreach (string file in xamlFiles) {
			if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
				|| file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}

			string content = File.ReadAllText(file);
			foreach (Match match in elementRegex.Matches(content)) {
				count++;
				string tag = match.Value;
				string rel = Path.GetRelativePath(repoRoot, file);
				Match mh = minHRegex.Match(tag);
				Match mv = minVRegex.Match(tag);

				if (!mh.Success || !double.TryParse(mh.Groups[1].Value, out double h) || h < 10) {
					violations.Add($"{rel}: missing or <10 MinimumHorizontalDragDistance");
				}
				if (!mv.Success || !double.TryParse(mv.Groups[1].Value, out double v) || v < 10) {
					violations.Add($"{rel}: missing or <10 MinimumVerticalDragDistance");
				}
			}
		}

		Assert.True(count >= 8, $"Expected at least 8 dd:DragDrop.IsDragSource elements, found {count}.");
		Assert.Empty(violations);
	}

	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null) {
			if (File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
				return dir.FullName;
			}
			dir = dir.Parent;
		}
		throw new DirectoryNotFoundException("Could not locate YiffBrowser.slnx.");
	}

	private static void RunOnSta(Action action) {
		Exception? failure = null;
		Thread sta = new(() => {
			try {
				action();
			} catch (Exception ex) {
				failure = ex;
			}
		});
		sta.SetApartmentState(ApartmentState.STA);
		sta.Start();
		sta.Join();
		if (failure != null) {
			throw new AggregateException(failure);
		}
	}
}
