using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using IOFile = System.IO.File;

namespace YiffBrowser.E621.Tests;

public class PerformanceAsyncProgressTests {
	[Fact]
	public async Task BackgroundJsonFileWriter_CoalescesAndWritesAtomicallyWithoutTempLeak() {
		string tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowser_PerfTest_" + Guid.NewGuid().ToString("N"));
		string filePath = Path.Combine(tempDir, "profile.json");
		try {
			for (int i = 1; i <= 25; i++) {
				BackgroundJsonFileWriter.EnqueueWrite(filePath, $"{{\"revision\":{i}}}");
			}

			await BackgroundJsonFileWriter.WaitForIdleAsync(filePath, CancellationToken.None);

			Assert.True(IOFile.Exists(filePath));
			Assert.Equal("{\"revision\":25}", IOFile.ReadAllText(filePath));
			Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public async Task BackgroundJsonFileWriter_WriteSynchronouslyOverridesStaleQueuedSnapshot() {
		string tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowser_PerfTest_" + Guid.NewGuid().ToString("N"));
		string filePath = Path.Combine(tempDir, "flush.json");
		try {
			for (int i = 1; i <= 10; i++) {
				BackgroundJsonFileWriter.EnqueueWrite(filePath, $"{{\"queued\":{i}}}");
			}

			BackgroundJsonFileWriter.WriteSynchronously(filePath, "{\"final\":true}");
			await BackgroundJsonFileWriter.WaitForIdleAsync(filePath, CancellationToken.None);

			Assert.Equal("{\"final\":true}", IOFile.ReadAllText(filePath));
			Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void MediaDiskCache_MigrateAndClear_ReportDeterminateProgress() {
		string rootA = Path.Combine(Path.GetTempPath(), "YiffBrowser_CacheA_" + Guid.NewGuid().ToString("N"));
		string rootB = Path.Combine(Path.GetTempPath(), "YiffBrowser_CacheB_" + Guid.NewGuid().ToString("N"));
		try {
			Directory.CreateDirectory(Path.Combine(rootA, "e621", "100"));
			for (int i = 0; i < 6; i++) {
				IOFile.WriteAllBytes(Path.Combine(rootA, "e621", "100", $"preview-{i}.bin"), [1, 2, 3, 4]);
			}

			List<MediaCacheOperationProgress> migrateReports = [];
			MediaDiskCache.Migrate(rootA, rootB, new ImmediateProgress<MediaCacheOperationProgress>(migrateReports.Add));

			Assert.NotEmpty(migrateReports);
			Assert.Equal(new MediaCacheOperationProgress(0, 6), migrateReports[0]);
			Assert.Equal(new MediaCacheOperationProgress(6, 6), migrateReports[^1]);
			Assert.Equal(6, Directory.GetFiles(rootB, "*", SearchOption.AllDirectories).Length);

			List<MediaCacheOperationProgress> clearReports = [];
			MediaCacheClearResult clearResult = MediaDiskCache.Clear(rootB, new ImmediateProgress<MediaCacheOperationProgress>(clearReports.Add));

			Assert.Equal(6, clearResult.Deleted);
			Assert.Equal(0, clearResult.Skipped);
			Assert.NotEmpty(clearReports);
			Assert.Equal(new MediaCacheOperationProgress(0, 6), clearReports[0]);
			Assert.Equal(new MediaCacheOperationProgress(6, 6), clearReports[^1]);
		} finally {
			if (Directory.Exists(rootA)) {
				Directory.Delete(rootA, recursive: true);
			}
			if (Directory.Exists(rootB)) {
				Directory.Delete(rootB, recursive: true);
			}
		}
	}

	[Fact]
	public async Task BookmarkUpdateTracker_CheckUpdatesAsync_ReportsGroupProgress() {
		BookmarkNode poolNode = BookmarkNode.CreatePoolBookmark(42, "Demo Pool", 1, lastSeenPostCount: 1, lastSeenMaxPostId: 100);
		BookmarkNode searchNode = BookmarkNode.CreateBookmark(["fox"], 1, lastSeenMaxPostId: 200);
		ConcurrentQueue<BookmarkUpdateCheckProgress> reports = new();

		BookmarkUpdateCheckSummary summary = await BookmarkUpdateTracker.CheckUpdatesAsync(
			[poolNode, searchNode],
			fetchPoolAsync: (poolId, _) => ValueTask.FromResult<E621Pool?>(new E621Pool {
				ID = poolId,
				Name = "Demo_Pool",
				PostCount = 2,
				PostIDs = [100, 105],
			}),
			fetchSearchPageAsync: (_, _, _) => ValueTask.FromResult<E621Post[]>([
				new E621Post { ID = 210 },
				new E621Post { ID = 200 },
			]),
			maxConcurrency: 2,
			token: CancellationToken.None,
			progress: new ImmediateProgress<BookmarkUpdateCheckProgress>(reports.Enqueue));

		BookmarkUpdateCheckProgress[] snapshot = [.. reports];
		Assert.Equal(2, summary.CheckedCount);
		Assert.Equal(2, summary.UpdatedBookmarksCount);
		Assert.NotEmpty(snapshot);
		Assert.Equal(new BookmarkUpdateCheckProgress(0, 2), snapshot[0]);
		Assert.Contains(snapshot, static p => p.CompletedGroups == 2 && p.TotalGroups == 2);
	}

	[Fact]
	public void ColorPaletteHelper_ExtractsFromOversizedBitmapAndDiskFile_WithoutHttp() {
		const int width = 256;
		const int height = 128;
		int stride = width * 4;
		byte[] bgra = new byte[stride * height];
		for (int y = 0; y < height; y++) {
			for (int x = 0; x < width; x++) {
				int offset = (y * stride) + (x * 4);
				bool leftHalf = x < width / 2;
				bgra[offset] = leftHalf ? (byte)20 : (byte)220;     // B
				bgra[offset + 1] = leftHalf ? (byte)180 : (byte)60; // G
				bgra[offset + 2] = leftHalf ? (byte)240 : (byte)30; // R
				bgra[offset + 3] = 255;                             // A
			}
		}

		BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, stride);
		bitmap.Freeze();

		List<PaletteSwatch> fromBitmap = ColorPaletteHelper.ExtractFromBitmap(bitmap, maxColors: 5);
		Assert.True(fromBitmap.Count >= 2);

		string tempPng = Path.Combine(Path.GetTempPath(), $"YiffBrowser_Palette_{Guid.NewGuid():N}.png");
		try {
			PngBitmapEncoder encoder = new();
			encoder.Frames.Add(BitmapFrame.Create(bitmap));
			using (FileStream fs = IOFile.Create(tempPng)) {
				encoder.Save(fs);
			}

			List<PaletteSwatch> fromFile = ColorPaletteHelper.ExtractFromFile(tempPng, maxColors: 5);
			Assert.True(fromFile.Count >= 2);
		} finally {
			if (IOFile.Exists(tempPng)) {
				IOFile.Delete(tempPng);
			}
		}

		Assert.Null(BitmapCacheService.TryGetDecodedBitmap("https://example.invalid/uncached-" + Guid.NewGuid().ToString("N") + ".png"));
	}

	[Fact]
	public async Task VideoCacheItem_ReusesDownloadedLocalFile_AndDiscardDiskNeverDeletesIt() {
		string tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowser_VideoReuse_" + Guid.NewGuid().ToString("N"));
		string downloadedFile = Path.Combine(tempDir, "post_12345.webm");
		byte[] fakeVideo = [0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x02, 0x03, 0x04];
		try {
			Directory.CreateDirectory(tempDir);
			IOFile.WriteAllBytes(downloadedFile, fakeVideo);

			string url = $"https://static1.e621.net/data/test/{Guid.NewGuid():N}.webm";
			VideoCacheItem item = VideoCacheService.Get(url, fakeVideo.Length);
			item.AttachLocalFileResolver(() => downloadedFile);

			TaskCompletionSource<YiffBrowser.BaseFramework.Models.CacheLoadingModel> completedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
			item.Updated += (_, args) => {
				if (args.HasCompleted || args.HasError) {
					completedTcs.TrySetResult(args);
				}
			};

			item.Initialize(MediaDownloadPriority.Critical);
			YiffBrowser.BaseFramework.Models.CacheLoadingModel result = await completedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.True(result.HasCompleted);
			Assert.False(result.HasError);
			Assert.Equal(Path.GetFullPath(downloadedFile), item.LocalPath);
			Assert.True(item.IsExternalLocalFile);

			// Reload / open error recovery must NEVER delete the user's downloaded file.
			item.DiscardDisk();
			Assert.True(IOFile.Exists(downloadedFile));
			Assert.Null(item.LocalPath);
			Assert.False(item.IsExternalLocalFile);
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public async Task BitmapCacheItem_ReusesDownloadedLocalImage_WithoutHttpAndPreservesFile() {
		string tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowser_ImgReuse_" + Guid.NewGuid().ToString("N"));
		string downloadedPng = Path.Combine(tempDir, "post_999.png");
		try {
			Directory.CreateDirectory(tempDir);
			byte[] bgra = new byte[4 * 4 * 4];
			for (int i = 0; i < bgra.Length; i += 4) {
				bgra[i] = 100;
				bgra[i + 1] = 150;
				bgra[i + 2] = 200;
				bgra[i + 3] = 255;
			}
			BitmapSource bmp = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, bgra, 16);
			bmp.Freeze();
			PngBitmapEncoder encoder = new();
			encoder.Frames.Add(BitmapFrame.Create(bmp));
			using (FileStream fs = IOFile.Create(downloadedPng)) {
				encoder.Save(fs);
			}

			long expectedSize = new FileInfo(downloadedPng).Length;
			string url = $"https://static1.e621.net/data/test/{Guid.NewGuid():N}.png";
			BitmapCacheItem item = BitmapCacheService.Get(url);
			item.AttachLocalFileResolver(() => downloadedPng, expectedSize);

			TaskCompletionSource<YiffBrowser.BaseFramework.Models.CacheLoadingModel> completedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
			item.Updated += (_, args) => {
				if (args.HasCompleted || args.HasError) {
					completedTcs.TrySetResult(args);
				}
			};

			item.Initialize(MediaDownloadPriority.Critical);
			YiffBrowser.BaseFramework.Models.CacheLoadingModel result = await completedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.True(result.HasCompleted);
			Assert.False(result.HasError);
			Assert.NotNull(item.Image);
			Assert.Equal(4, item.Image!.PixelWidth);

			item.Clear(bypassExternalLocalFile: true);
			Assert.True(IOFile.Exists(downloadedPng));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void CreateDownloadedFileResolver_ResolvesPrimaryAndSisterE621E926Sites() {
		FakeDownloadIndex index = new();
		index.Register("e621.net", "424242", @"C:\Downloads\424242.webm");

		Func<string?>? e621Resolver = E621MediaCacheKeys.CreateDownloadedFileResolver(YiffBrowser.E621.Enums.ModuleType.E621, 424242, index);
		Func<string?>? e926Resolver = E621MediaCacheKeys.CreateDownloadedFileResolver(YiffBrowser.E621.Enums.ModuleType.E926, 424242, index);
		Func<string?>? blepResolver = E621MediaCacheKeys.CreateDownloadedFileResolver(YiffBrowser.E621.Enums.ModuleType.BlepArt, 424242, index);

		Assert.NotNull(e621Resolver);
		Assert.NotNull(e926Resolver);
		Assert.NotNull(blepResolver);
		Assert.Equal(@"C:\Downloads\424242.webm", e621Resolver!());
		Assert.Equal(@"C:\Downloads\424242.webm", e926Resolver!());
		Assert.Null(blepResolver!());
	}

	[Fact]
	public void PostsView_PaginationPopup_HasWideInputAndEscapeHandler() {
		string xamlPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Modules", "YiffBrowser.E621", "Views", "PostsView.xaml");
		string fullPath = Path.GetFullPath(xamlPath);
		string xaml = IOFile.ReadAllText(fullPath);

		Assert.Contains("MinWidth=\"84\"", xaml);
		Assert.Contains("PreviewKeyDown=\"PaginationInput_PreviewKeyDown\"", xaml);
	}

	private sealed class FakeDownloadIndex : IDownloadIndexService {
		private readonly Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);

		public event EventHandler? IndexChanged { add { } remove { } }
		public string? CurrentRootFolder => @"C:\Downloads";

		public void Register(string site, string itemId, string path) => map[$"{site}|{itemId}"] = path;

		public void EnsureRoot(string? downloadRootFolder) { }
		public bool IsDownloaded(string site, string itemId) => map.ContainsKey($"{site}|{itemId}");
		public bool IsDownloaded(string site, string itemId, out string? absolutePath) => map.TryGetValue($"{site}|{itemId}", out absolutePath);
		public void Upsert(string downloadRootFolder, string site, string itemId, string? md5, string absoluteFilePath) => Register(site, itemId, absoluteFilePath);
		public void Dispose() { }
	}

	private sealed class ImmediateProgress<T>(Action<T> onReport) : IProgress<T> {
		public void Report(T value) => onReport(value);
	}
}
