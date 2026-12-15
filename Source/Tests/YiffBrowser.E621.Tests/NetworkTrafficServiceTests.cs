using System.IO;
using Xunit;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Tests;

public class NetworkTrafficServiceTests {
	[Fact]
	public void RecordsDownloadUploadCacheAndBreakdowns() {
		DateTimeOffset now = new(2026, 12, 15, 18, 0, 0, TimeSpan.FromHours(8));
		using NetworkTrafficService svc = new(storagePath: null, clock: () => now, enableBackgroundTimers: false);

		Uri e621Preview = new("https://static1.e621.net/data/preview/ab/cd/test.jpg");
		Uri blepVideo = new("https://cdn.blep.art/videos/sample.mp4");
		Uri e926Api = new("https://e926.net/posts.json");

		svc.RecordRequest(TrafficCategory.Previews, e621Preview);
		svc.RecordDownloadBytes(TrafficCategory.Previews, e621Preview, 25_000);

		svc.RecordRequest(TrafficCategory.Videos, blepVideo);
		svc.RecordDownloadBytes(TrafficCategory.Videos, blepVideo, 500_000);

		svc.RecordRequest(TrafficCategory.Api, e926Api);
		svc.RecordUploadBytes(e926Api, 1_200);
		svc.RecordDownloadBytes(TrafficCategory.Api, e926Api, 15_000);

		svc.RecordCacheHit(120_000);
		svc.RecordCacheHit(80_000);

		TrafficSnapshot snap = svc.GetSnapshot(TrafficTimeRange.Session);
		Assert.Equal(540_000, snap.DownloadedBytes);
		Assert.Equal(1_200, snap.UploadedBytes);
		Assert.Equal(3, snap.RequestCount);
		Assert.Equal(200_000, snap.CacheSavedBytes);
		Assert.Equal(2, snap.CacheHitCount);
		Assert.Equal(0.4, snap.CacheHitRatio, precision: 3);

		Assert.Equal(500_000, snap.CategoryBreakdown.Single(c => c.Category == TrafficCategory.Videos).Bytes);
		Assert.Equal(25_000, snap.CategoryBreakdown.Single(c => c.Category == TrafficCategory.Previews).Bytes);
		Assert.Equal(15_000, snap.CategoryBreakdown.Single(c => c.Category == TrafficCategory.Api).Bytes);

		Assert.Equal(NetworkTrafficService.SiteBlepArt, snap.SiteBreakdown[0].Name);
		Assert.Equal(500_000, snap.SiteBreakdown[0].Bytes);
		Assert.Equal(NetworkTrafficService.SiteE621, snap.SiteBreakdown[1].Name);
		Assert.Equal(25_000, snap.SiteBreakdown[1].Bytes);
		Assert.Equal(NetworkTrafficService.SiteE926, snap.SiteBreakdown[2].Name);
		Assert.Equal(15_000, snap.SiteBreakdown[2].Bytes);
	}

	[Fact]
	public void LiveSpeedAndHistoryRingTrackPeakAndDecayToZero() {
		DateTimeOffset now = new(2026, 12, 15, 18, 0, 10, 0, TimeSpan.FromHours(8));
		using NetworkTrafficService svc = new(storagePath: null, clock: () => now, enableBackgroundTimers: false);

		svc.RecordDownloadBytes(TrafficCategory.Images, "E621", 1024 * 1024); // 1 MB at t=10.0s
		Assert.Equal(1024 * 1024, svc.CurrentBytesPerSecond);
		Assert.Contains("↓ 1 MB/s", svc.CompactSummary);

		// Advance 1.5s (to t=11.5s) -> sliding window blends (1 - 0.5) * prevSlot = 512 KB/s
		now = now.AddMilliseconds(1500);
		Assert.Equal(512 * 1024, svc.CurrentBytesPerSecond);

		// Advance 1.0s more (to t=12.5s, 2s after t=10) -> completely idle
		now = now.AddSeconds(1);
		Assert.Equal(0, svc.CurrentBytesPerSecond);
		Assert.False(svc.IsActiveTransfer);
		Assert.Equal("1 MB", svc.CompactSummary);

		TrafficSnapshot snap = svc.GetSnapshot(TrafficTimeRange.Session);
		Assert.Equal(NetworkTrafficService.SpeedHistorySeconds, snap.SpeedHistoryBytesPerSecond.Count);
		Assert.Equal(1024 * 1024, snap.PeakBytesPerSecond);
		// Sample from 2s ago should still sit at index 57 (59 - 2)
		Assert.Equal(1024 * 1024, snap.SpeedHistoryBytesPerSecond[NetworkTrafficService.SpeedHistorySeconds - 3]);
		Assert.Equal(0, snap.SpeedHistoryBytesPerSecond[^1]);
	}

	[Fact]
	public void MultiDayPersistenceAndTimeRangeAggregationWorkAcrossRestarts() {
		string tempDir = Path.Combine(Path.GetTempPath(), $"yb_traffic_test_{Guid.NewGuid():N}");
		string filePath = Path.Combine(tempDir, "TrafficStats.json");
		try {
			DateTimeOffset day1 = new(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(8));
			DateTimeOffset day10 = new(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(8));
			DateTimeOffset day15 = new(2026, 12, 15, 10, 0, 0, TimeSpan.FromHours(8));
			DateTimeOffset clockNow = day1;

			using (NetworkTrafficService first = new(filePath, clock: () => clockNow, enableBackgroundTimers: false)) {
				first.RecordDownloadBytes(TrafficCategory.Videos, "E621", 10_000);

				clockNow = day10;
				first.RecordDownloadBytes(TrafficCategory.Images, "Blep.art", 20_000);

				clockNow = day15;
				first.RecordDownloadBytes(TrafficCategory.Downloads, "E926", 30_000);
				first.FlushSave();
			}

			// Reload in a brand new service instance on day15 (Session starts at 0)
			using NetworkTrafficService reloaded = new(filePath, clock: () => day15, enableBackgroundTimers: false);
			Assert.Equal(0, reloaded.GetSnapshot(TrafficTimeRange.Session).DownloadedBytes);
			Assert.Equal(30_000, reloaded.GetSnapshot(TrafficTimeRange.Today).DownloadedBytes);
			// Last 7 days from Dec 15 includes Dec 9..Dec 15 => Dec 10 (20k) + Dec 15 (30k) = 50k
			Assert.Equal(50_000, reloaded.GetSnapshot(TrafficTimeRange.Last7Days).DownloadedBytes);
			// All-Time includes Dec 1 (10k) + Dec 10 (20k) + Dec 15 (30k) = 60k
			Assert.Equal(60_000, reloaded.GetSnapshot(TrafficTimeRange.AllTime).DownloadedBytes);

			// Add session traffic, then ResetSession keeps history intact
			reloaded.RecordDownloadBytes(TrafficCategory.Api, "E621", 5_000);
			Assert.Equal(5_000, reloaded.GetSnapshot(TrafficTimeRange.Session).DownloadedBytes);
			Assert.Equal(35_000, reloaded.GetSnapshot(TrafficTimeRange.Today).DownloadedBytes);

			reloaded.ResetSession();
			Assert.Equal(0, reloaded.GetSnapshot(TrafficTimeRange.Session).DownloadedBytes);
			Assert.Equal(35_000, reloaded.GetSnapshot(TrafficTimeRange.Today).DownloadedBytes);

			// ClearHistory wipes persisted totals
			reloaded.ClearHistory();
			Assert.Equal(0, reloaded.GetSnapshot(TrafficTimeRange.Today).DownloadedBytes);
			Assert.Equal(0, reloaded.GetSnapshot(TrafficTimeRange.AllTime).DownloadedBytes);
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void ClassifiersAndFormattersProduceExpectedResults() {
		Assert.Equal(NetworkTrafficService.SiteE621, NetworkTrafficService.ResolveSite(new Uri("https://static1.e621.net/data/123.png")));
		Assert.Equal(NetworkTrafficService.SiteE926, NetworkTrafficService.ResolveSite(new Uri("https://e926.net/posts.json")));
		Assert.Equal(NetworkTrafficService.SiteE6AI, NetworkTrafficService.ResolveSite(new Uri("https://static1.e6ai.net/data/123.jpg")));
		Assert.Equal(NetworkTrafficService.SiteBlepArt, NetworkTrafficService.ResolveSite(new Uri("https://cdn.blep.art/media/123.webp")));
		Assert.Equal(NetworkTrafficService.SiteFloofgens, NetworkTrafficService.ResolveSite(new Uri("https://floofgens.net/posts.json")));
		Assert.Equal(NetworkTrafficService.SiteOther, NetworkTrafficService.ResolveSite(new Uri("https://example.com/a.jpg")));

		Assert.Equal(TrafficCategory.Previews, NetworkTrafficService.ResolveMediaCategory("preview", new Uri("https://cdn.blep.art/abc.jpg")));
		Assert.Equal(TrafficCategory.Videos, NetworkTrafficService.ResolveMediaCategory("file", new Uri("https://static1.e621.net/data/x.webm")));
		Assert.Equal(TrafficCategory.Images, NetworkTrafficService.ResolveMediaCategory("sample", new Uri("https://static1.e621.net/data/sample/x.jpg")));

		Assert.Equal("0 B", NetworkTrafficService.FormatBytes(0));
		Assert.Equal("512 B", NetworkTrafficService.FormatBytes(512));
		Assert.Equal("1.5 KB", NetworkTrafficService.FormatBytes(1536));
		Assert.Equal("2.5 MB", NetworkTrafficService.FormatBytes(2_621_440));
		Assert.Equal("1.5 GB", NetworkTrafficService.FormatBytes(1_610_612_736));
		Assert.Equal("2.5 MB/s", NetworkTrafficService.FormatSpeed(2_621_440));
	}
}
