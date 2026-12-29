using System.Diagnostics;
using System.IO;
using System.Net.Http;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;

namespace YiffBrowser.E621.Tests;

public sealed class DownloadCacheReuseTests : IDisposable {
	private readonly string tempDir;

	public DownloadCacheReuseTests() {
		tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowserTests_DlCache_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
	}

	public void Dispose() {
		try {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		} catch {
		}
	}

	private sealed class ThrowingHttpMessageHandler : HttpMessageHandler {
		public int RequestCount { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			RequestCount++;
			throw new InvalidOperationException($"Unexpected HTTP request ({request.Method} {request.RequestUri}) while local cache should satisfy download.");
		}
	}

	[Fact]
	public void TryCopyCachedFileAtomically_WritesIndependentFile_AndPreservesSource() {
		string sourcePath = Path.Combine(tempDir, "cache", "file-deadbeef.png");
		string destPath = Path.Combine(tempDir, "downloads", "4812050 - artist.png");
		Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);

		byte[] original = [137, 80, 78, 71, 13, 10, 26, 10, 99, 88, 77];
		File.WriteAllBytes(sourcePath, original);

		bool copied = DownloadItem.TryCopyCachedFileAtomically(sourcePath, destPath, out long copiedBytes);
		Assert.True(copied);
		Assert.Equal(original.Length, copiedBytes);
		Assert.Equal(original, File.ReadAllBytes(destPath));

		// Mutating the user's downloaded file must NEVER mutate the cache file (no shared hard-link in Downloads).
		File.WriteAllBytes(destPath, [1, 2, 3]);
		Assert.Equal(original, File.ReadAllBytes(sourcePath));
	}

	[Fact]
	public async Task DownloadItem_CompletesFromMediaDiskCache_AndRespectsAutoRename_WithZeroHttpRequests() {
		string cacheRoot = Path.Combine(tempDir, "media_cache");
		MediaDiskCache.TestRootOverride.Value = cacheRoot;
		try {
			string fileUrl = "https://static1.e621.net/data/8f/3a/8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6.png";
			byte[] cachedPayload = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4, 5, 6, 7, 8];
			MediaCacheKey cacheKey = new("e621", 4812050, "file", "8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6", "png");
			MediaDiskCache.TryStore(cacheKey, cachedPayload);

			ThrowingHttpMessageHandler handler = new();
			using HttpClient client = new(handler);
			DownloadConcurrencyLimiter limiter = new(2);

			// First download: cache hit writes clean file directly to Downloads with 0 HTTP requests.
			string firstDest = Path.Combine(tempDir, "downloads_cache", "4812050 - artist.png");
			DownloadItem firstItem = new(
				fileUrl,
				firstDest,
				() => client,
				limiter,
				collisionBehavior: FileCollisionBehaviorType.SkipIfSameSize,
				cacheKey: cacheKey,
				expectedFileSize: cachedPayload.Length);

			YiffBrowser.BaseFramework.Models.DownloadItemSnapshot? stateTransitionSnapshot = null;
			firstItem.PropertyChanged += (s, e) => {
				if (e.PropertyName == nameof(DownloadItem.State) && firstItem.State == DownloadItemState.Completed) {
					stateTransitionSnapshot = firstItem.ToSnapshot();
				}
			};

			await firstItem.StartDownloadAsync();

			Assert.Equal(0, handler.RequestCount);
			Assert.Equal(DownloadItemState.Completed, firstItem.State);
			Assert.Equal(cachedPayload, File.ReadAllBytes(firstDest));
			Assert.True(firstItem.OpenFileCommand.CanExecute(null));
			Assert.NotNull(stateTransitionSnapshot);
			Assert.False(string.IsNullOrWhiteSpace(stateTransitionSnapshot!.CompletionSummary));
			Assert.False(string.IsNullOrWhiteSpace(stateTransitionSnapshot.CompletionReason));
			Assert.False(string.IsNullOrWhiteSpace(stateTransitionSnapshot.FileSizeText));
			Assert.NotNull(stateTransitionSnapshot.FinishedAt);

			// Second download to same path with AutoRename: creates "4812050 - artist (1).png" from cache with 0 HTTP requests.
			DownloadItem autoRenameItem = new(
				fileUrl,
				firstDest,
				() => client,
				limiter,
				collisionBehavior: FileCollisionBehaviorType.AutoRename,
				cacheKey: cacheKey,
				expectedFileSize: cachedPayload.Length);

			await autoRenameItem.StartDownloadAsync();

			Assert.Equal(0, handler.RequestCount);
			Assert.Equal(DownloadItemState.Completed, autoRenameItem.State);
			Assert.NotEqual(firstDest, autoRenameItem.DestinationPath);
			Assert.EndsWith("4812050 - artist (1).png", autoRenameItem.DestinationPath, StringComparison.OrdinalIgnoreCase);
			Assert.Equal(cachedPayload, File.ReadAllBytes(autoRenameItem.DestinationPath));
		} finally {
			MediaDiskCache.TestRootOverride.Value = null;
		}
	}

	[Fact]
	public async Task DownloadItem_SkipIfSameSize_UsesExpectedFileSize_WithZeroHttpRequests() {
		string gifUrl = $"https://static1.e621.net/data/test_{Guid.NewGuid():N}.gif";
		byte[] gifBytes = [
			(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a',
			0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x3B,
		];

		ThrowingHttpMessageHandler handler = new();
		using HttpClient client = new(handler);
		DownloadConcurrencyLimiter limiter = new(2);

		string existingDest = Path.Combine(tempDir, "downloads", "already_here.gif");
		Directory.CreateDirectory(Path.GetDirectoryName(existingDest)!);
		File.WriteAllBytes(existingDest, gifBytes);

		DownloadItem skipItem = new(
			gifUrl,
			existingDest,
			() => client,
			limiter,
			collisionBehavior: FileCollisionBehaviorType.SkipIfSameSize,
			expectedFileSize: gifBytes.Length);

		await skipItem.StartDownloadAsync();

		Assert.Equal(0, handler.RequestCount);
		Assert.Equal(DownloadItemState.Completed, skipItem.State);
		Assert.True(skipItem.OpenFileCommand.CanExecute(null));
	}

	[Fact]
	public void ExplorerFileHelper_BuildsSelectArguments_AndChecksFileExistence() {
		string sampleFile = Path.Combine(tempDir, "sub folder", "12345 - artist name.png");
		Assert.False(ExplorerFileHelper.CanAccessFile(sampleFile));
		Assert.False(ExplorerFileHelper.CanAccessFile(""));
		Assert.False(ExplorerFileHelper.CanAccessFile(null));

		Directory.CreateDirectory(Path.GetDirectoryName(sampleFile)!);
		File.WriteAllBytes(sampleFile, [42]);
		Assert.True(ExplorerFileHelper.CanAccessFile(sampleFile));

		string fullPath = Path.GetFullPath(sampleFile);
		ProcessStartInfo selectInfo = ExplorerFileHelper.BuildExplorerSelectStartInfo(fullPath);
		Assert.Equal("explorer.exe", selectInfo.FileName);
		Assert.Equal($"/select,\"{fullPath}\"", selectInfo.Arguments);
		Assert.False(selectInfo.UseShellExecute);

		ProcessStartInfo openInfo = ExplorerFileHelper.BuildOpenFileStartInfo(fullPath);
		Assert.Equal(fullPath, openInfo.FileName);
		Assert.True(openInfo.UseShellExecute);
	}
}
