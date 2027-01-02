using System.Globalization;
using System.IO;
using System.Xml.Linq;
using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Converters;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.Tests;

public sealed class DogfoodRegressionTests {
	[Fact]
	public void AppManagerEx_FormatDuration_FormatsSubSecondAndSecondsCleanly() {
		Assert.Equal("0 ms", AppManagerEx.FormatDuration(TimeSpan.Zero));
		Assert.Equal("425 ms", AppManagerEx.FormatDuration(TimeSpan.FromMilliseconds(425)));
		Assert.Equal("2.90 s", AppManagerEx.FormatDuration(TimeSpan.FromMilliseconds(2895)));
	}

	[Fact]
	public void CacheLoadingModel_FormatStageText_RoundsConsistently_AndCanOmitDuplicatePercent() {
		// 3.11 MB / 5.59 MB = 55.635% -> rounds to 56% (matching ProgressBar F0) even when integer Progress truncated to 55.
		CacheLoadingModel downloading = new(
			HasStarted: true,
			HasError: false,
			HasCompleted: false,
			Progress: 55,
			Stage: CacheLoadingStage.Downloading,
			BytesReceived: 3_261_071,
			TotalBytes: 5_861_539);

		string withPercent = downloading.FormatStageText(includePercent: true);
		string withoutPercent = downloading.FormatStageText(includePercent: false);

		Assert.Contains("(56%)", withPercent);
		Assert.DoesNotContain("%", withoutPercent);
		Assert.Contains(" / ", withoutPercent);
	}

	[Fact]
	public void PoolsPanel_CollectSamplePostIds_DeduplicatesAndCapsPerPool() {
		List<int> sample = PoolsPanelViewModel.CollectSamplePostIds([
			[101, 102, 103],
			[102, 201, 202],
			null,
			[],
			[0, -5, 301],
		]);

		Assert.Equal([101, 102, 201, 301], sample);
	}

	[Fact]
	public void PoolsPanel_FilterPoolsBySafePostIds_DropsNsfwAndEmptyPools() {
		E621Pool safePool = new() { ID = 1, Name = "Safe_Comic", PostIDs = [10, 11] };
		E621Pool nsfwPool = new() { ID = 2, Name = "NSFW_Pool", PostIDs = [20, 21] };
		E621Pool mixedPool = new() { ID = 3, Name = "Mixed_Pool", PostIDs = [30, 31] };
		E621Pool emptyPool = new() { ID = 4, Name = "Empty_Pool", PostIDs = [] };

		HashSet<int> safeIds = [10, 31];

		E621Pool[] filtered = PoolsPanelViewModel.FilterPoolsBySafePostIds([safePool, nsfwPool, mixedPool, emptyPool], safeIds);

		Assert.Equal([1, 3], filtered.Select(p => p.ID).ToArray());
	}

	[Fact]
	public void PoolsPanel_FilterSetsBySafePostIds_DropsNsfwAndEmptySets() {
		E621PostSet safeSet = new() { ID = 10, Name = "Safe Set", PostIds = [100] };
		E621PostSet nsfwSet = new() { ID = 11, Name = "Explicit Set", PostIds = [200] };
		E621PostSet emptySet = new() { ID = 12, Name = "Empty Set", PostIds = [] };

		HashSet<int> safeIds = [100];

		E621PostSet[] filtered = PoolsPanelViewModel.FilterSetsBySafePostIds([safeSet, nsfwSet, emptySet], safeIds);

		Assert.Equal([10], filtered.Select(s => s.ID).ToArray());
	}

	[Fact]
	public void PersistentTabContentHost_DismissOpenToolTips_DoesNotThrowWhenNoSourcesOpen() {
		Exception? ex = Record.Exception(PersistentTabContentHost.DismissOpenToolTips);
		Assert.Null(ex);
	}

	[Fact]
	public void ShortcutScopeGroupViewModel_TracksExpandedCountsAndConflicts() {
		ShortcutScope? callbackScope = null;
		bool? callbackExpanded = null;
		ShortcutScopeGroupViewModel group = new(
			ShortcutScope.Navigation,
			initialExpanded: true,
			onExpandedChanged: (scope, expanded) => {
				callbackScope = scope;
				callbackExpanded = expanded;
			});

		Assert.True(group.IsExpanded);
		Assert.Null(callbackScope);
		Assert.Equal(0, group.Count);
		Assert.False(group.HasConflicts);

		ShortcutActionDefinition navUp = ShortcutRegistry.All.First(d => d.Id == ShortcutActions.NavUp);
		ShortcutEditorItemViewModel item = new(
			navUp,
			navUp.CreateDefaultPair(),
			static (_, _, _) => { },
			static _ => { },
			static _ => { });
		group.Items.Add(item);
		group.RefreshCounts();

		Assert.Equal(1, group.Count);
		Assert.False(group.HasConflicts);

		item.ApplyConflictState(primaryConflict: true, secondaryConflict: false, summary: "W conflicts");
		group.RefreshCounts();

		Assert.Equal(1, group.ConflictCount);
		Assert.True(group.HasConflicts);
		Assert.NotEmpty(group.ConflictBadgeText);

		group.IsExpanded = false;
		Assert.Equal(ShortcutScope.Navigation, callbackScope);
		Assert.False(callbackExpanded);
	}

	[Fact]
	public void FaSettingsDialog_Xaml_HasConstrainedWidthAndWrappedLongPaths() {
		string repoRoot = FindRepoRoot();
		string xamlPath = Path.Combine(repoRoot, "Source", "Modules", "YiffBrowser.FurAffinity", "Views", "Dialogs", "FaSettingsDialog.xaml");
		XDocument doc = XDocument.Load(xamlPath);
		XElement root = doc.Root!;

		double width = double.Parse(root.Attribute("Width")!.Value, System.Globalization.CultureInfo.InvariantCulture);
		double maxWidth = double.Parse(root.Attribute("MaxWidth")!.Value, System.Globalization.CultureInfo.InvariantCulture);
		Assert.InRange(width, 460, 560);
		Assert.InRange(maxWidth, width, 560);

		XElement? indexTextBlock = doc.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "TextBlock" && e.Attribute("Text")?.Value.Contains("IndexLocationText", StringComparison.Ordinal) == true);
		Assert.NotNull(indexTextBlock);
		Assert.Equal("Wrap", indexTextBlock!.Attribute("TextWrapping")?.Value);

		XElement? previewTextBlock = doc.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "TextBlock" && e.Attribute("Text")?.Value.Contains("DisplayPathPreview", StringComparison.Ordinal) == true);
		Assert.NotNull(previewTextBlock);
		Assert.Equal("Wrap", previewTextBlock!.Attribute("TextWrapping")?.Value);
	}

	[Fact]
	public void MainDockView_Xaml_OmitsPerTabAndHeaderCloseButtons_AndUsesCompactStripHeight() {
		string repoRoot = FindRepoRoot();
		string xamlPath = Path.Combine(repoRoot, "Source", "Modules", "YiffBrowser.E621", "Views", "Main", "MainDockView.xaml");
		XDocument doc = XDocument.Load(xamlPath);

		XElement? itemTemplate = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "TabControl.ItemTemplate");
		Assert.NotNull(itemTemplate);
		Assert.DoesNotContain(itemTemplate!.Descendants(), static e => e.Name.LocalName == "Button");

		XElement? contentTemplate = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "TabControl.ContentTemplate");
		Assert.NotNull(contentTemplate);
		Assert.DoesNotContain(
			contentTemplate!.Descendants().Where(e => e.Name.LocalName == "Button"),
			btn => btn.Attribute("Command")?.Value.Contains("CloseDockPanelCommand", StringComparison.Ordinal) == true);

		XElement? itemStyle = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "TabControl.ItemContainerStyle");
		Assert.NotNull(itemStyle);
		XElement? minHeightSetter = itemStyle!.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "Setter" && e.Attribute("Property")?.Value == "MinHeight");
		Assert.NotNull(minHeightSetter);
		Assert.Equal("24", minHeightSetter!.Attribute("Value")?.Value);
	}

	[Fact]
	public void ScrollBarMinThumbViewportConverter_EnforcesMinimumThumbWithoutDistortingNormalLists() {
		ScrollBarMinThumbViewportConverter converter = new() { MinThumbLength = 32.0 };

		// Huge range (100,000) with tiny natural viewport (50) on a 400px track:
		// Effective viewport should yield thumb = 32px -> range * 32 / (400 - 32)
		object hugeResult = converter.Convert([50.0, 0.0, 100000.0, 400.0], typeof(double), null!, CultureInfo.InvariantCulture);
		double effectiveViewport = Assert.IsType<double>(hugeResult);
		double resultingThumb = 400.0 * effectiveViewport / (100000.0 + effectiveViewport);
		Assert.InRange(resultingThumb, 31.9, 32.1);

		// Normal list where natural thumb is already 200px (> 32px): keeps original viewport unchanged.
		object normalResult = converter.Convert([400.0, 0.0, 400.0, 400.0], typeof(double), null!, CultureInfo.InvariantCulture);
		Assert.Equal(400.0, Assert.IsType<double>(normalResult));

		// Guard against invalid/zero track.
		object zeroTrack = converter.Convert([50.0, 0.0, 1000.0, 0.0], typeof(double), null!, CultureInfo.InvariantCulture);
		Assert.Equal(50.0, Assert.IsType<double>(zeroTrack));
	}

	[Fact]
	public void CustomScrollViewer_AndThemes_ProvideReservedSpaceOptionAScrollBar() {
		string repoRoot = FindRepoRoot();
		string customSvPath = Path.Combine(repoRoot, "Source", "YiffBrowser.BaseFramework", "Resources", "CustomScrollViewer.xaml");
		XDocument svDoc = XDocument.Load(customSvPath);
		XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

		// Both ScrollViewer templates must reserve dedicated scrollbar columns/rows (no ColumnSpan="2" / RowSpan="2" overlay).
		foreach (string templateKey in new[] { "ScrollViewerNativeBaseControlTemplate", "ScrollViewerBaseControlTemplate" }) {
			XElement? template = svDoc.Descendants()
				.FirstOrDefault(e => e.Name.LocalName == "ControlTemplate" && e.Attribute(xNs + "Key")?.Value == templateKey);
			Assert.NotNull(template);

			XElement? presenter = template!.Descendants().FirstOrDefault(e => e.Name.LocalName == "ScrollContentPresenter");
			Assert.NotNull(presenter);
			Assert.Null(presenter!.Attribute("Grid.ColumnSpan"));
			Assert.Null(presenter.Attribute("Grid.RowSpan"));
		}

		// Both Dark.xaml and Light.xaml must define all 10 semantic ScrollBar brushes.
		string[] requiredKeys = [
			"ScrollBar.Track.Hover.Background",
			"ScrollBar.Track.Hover.Border",
			"ScrollBar.Thumb.Idle.Background",
			"ScrollBar.Thumb.BarHover.Background",
			"ScrollBar.Thumb.Hover.Background",
			"ScrollBar.Thumb.Dragging.Background",
			"ScrollBar.Arrow.Idle.Foreground",
			"ScrollBar.Arrow.Active.Foreground",
			"ScrollBar.Arrow.Hover.Background",
			"ScrollBar.Arrow.Pressed.Background",
		];

		foreach (string themeFile in new[] { "Dark.xaml", "Light.xaml" }) {
			string themePath = Path.Combine(repoRoot, "Source", "YiffBrowser.Resources", themeFile);
			XDocument themeDoc = XDocument.Load(themePath);
			HashSet<string> definedKeys = themeDoc.Descendants()
				.Select(e => e.Attribute(xNs + "Key")?.Value)
				.Where(k => k != null)
				.Select(k => k!)
				.ToHashSet(StringComparer.Ordinal);
			foreach (string key in requiredKeys) {
				Assert.Contains(key, definedKeys);
			}
		}
	}

	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null) {
			if (System.IO.File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
				return dir.FullName;
			}
			dir = dir.Parent;
		}
		throw new InvalidOperationException("Could not locate YiffBrowser.slnx.");
	}
}
