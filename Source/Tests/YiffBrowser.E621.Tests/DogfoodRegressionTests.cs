using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Models;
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
}
