using System.IO;
using System.Net.Http;
using System.Text;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public sealed class NameTemplateAndSidecarTests : IDisposable {
	private readonly string tempDir;

	public NameTemplateAndSidecarTests() {
		tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowserTests_Sidecar_" + Guid.NewGuid().ToString("N"));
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
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("Unexpected HTTP request.");
	}

	[Fact]
	public void NameTemplateHandler_SupportsExpandedEntityAndCreatedDateMacros() {
		string template = "<created_date> - <SITE>_<ID>_<RATING>_<SCORE>_<POOL> [<WIDTH>x<HEIGHT>] - <authors>";
		Assert.True(NameTemplateHandler.ValidateTemplate(template, out string err), err);

		foreach (string preset in NameTemplateHandler.AvailablePresets) {
			Assert.True(NameTemplateHandler.ValidateTemplate(preset, out string presetErr), $"Preset '{preset}' failed: {presetErr}");
		}

		E621Post post = new() {
			ID = 4812050,
			CreatedAt = new DateTime(2025, 8, 14, 19, 45, 0, DateTimeKind.Utc),
			Rating = E621Rating.Questionable,
			Score = new Score { Total = -12 },
			Pools = [31245, 99999],
			File = new Models.E621.File {
				Ext = "png",
				Md5 = "8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6",
				Width = 3840,
				Height = 2160,
				URL = "https://static1.e621.net/data/8f/3a/8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6.png",
			},
			Tags = new Tags {
				Artist = ["fluffy_paw", "conditional_dnp"],
			},
		};

		E621PostDownloadable item = new(post, "e621.net");
		string generated = NameTemplateHandler.GenerateFilename(item, template);
		Assert.Equal("2025-08-14 - e621.net_4812050_questionable_-12_pool_31245 [3840x2160] - fluffy_paw.png", generated);
	}

	[Fact]
	public void BuildTagSidecarText_FormatsCategorizedNamespacesAndDeduplicates() {
		E621Post post = new() {
			ID = 161714,
			Rating = E621Rating.Safe,
			Tags = new Tags {
				Artist = ["notthatclassic", "notthatclassic"],
				Copyright = ["capcom"],
				Character = ["amaterasu_(okami)"],
				Species = ["wolf", "canid"],
				General = ["cherry_blossom", "full_moon"],
				Meta = ["hi_res"],
			},
		};

		string text = E621PostDownloadable.BuildTagSidecarText(post);
		string[] lines = text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

		Assert.Equal(
			[
				"artist:notthatclassic",
				"copyright:capcom",
				"character:amaterasu_(okami)",
				"species:wolf",
				"species:canid",
				"cherry_blossom",
				"full_moon",
				"meta:hi_res",
				"rating:safe",
			],
			lines);
	}

	[Fact]
	public async Task DownloadItem_WritesUtf8NoBomSidecar_OnCacheHit_AutoRename_AndSkipBackfill() {
		string cacheRoot = Path.Combine(tempDir, "cache");
		MediaDiskCache.TestRootOverride.Value = cacheRoot;
		try {
			byte[] payload = [137, 80, 78, 71, 13, 10, 26, 10];
			MediaCacheKey cacheKey = new("e621", 161714, "file", "0d6621b0e18b61e5966a4b0fc4f7f710", "png");
			MediaDiskCache.TryStore(cacheKey, payload);

			using HttpClient client = new(new ThrowingHttpMessageHandler());
			DownloadConcurrencyLimiter limiter = new(2);
			string sidecarText = "artist:notthatclassic\ncharacter:amaterasu_(okami)\nrating:safe";

			// 1) Fresh download writes matching .txt sidecar without UTF-8 BOM.
			string destPath = Path.Combine(tempDir, "downloads", "161714.png");
			DownloadItem item1 = new(
				"https://static1.e621.net/data/0d/66/0d6621b0e18b61e5966a4b0fc4f7f710.png",
				destPath,
				() => client,
				limiter,
				collisionBehavior: FileCollisionBehaviorType.SkipIfSameSize,
				cacheKey: cacheKey,
				expectedFileSize: payload.Length,
				sidecarTextContent: sidecarText);

			await item1.StartDownloadAsync();

			string sidecar1 = Path.Combine(tempDir, "downloads", "161714.txt");
			Assert.True(System.IO.File.Exists(sidecar1));
			byte[] rawBytes = System.IO.File.ReadAllBytes(sidecar1);
			Assert.False(rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF);
			Assert.Equal(sidecarText, Encoding.UTF8.GetString(rawBytes));

			// 2) AutoRename writes "161714 (1).txt" alongside "161714 (1).png".
			DownloadItem item2 = new(
				"https://static1.e621.net/data/0d/66/0d6621b0e18b61e5966a4b0fc4f7f710.png",
				destPath,
				() => client,
				limiter,
				collisionBehavior: FileCollisionBehaviorType.AutoRename,
				cacheKey: cacheKey,
				expectedFileSize: payload.Length,
				sidecarTextContent: sidecarText);

			await item2.StartDownloadAsync();
			Assert.EndsWith("161714 (1).png", item2.DestinationPath, StringComparison.OrdinalIgnoreCase);
			Assert.True(System.IO.File.Exists(Path.Combine(tempDir, "downloads", "161714 (1).txt")));

			// 3) SkipIfSameSize backfills missing .txt sidecar without clobbering existing user-edited .txt.
			System.IO.File.Delete(sidecar1);
			DownloadItem item3 = new(
				"https://static1.e621.net/data/0d/66/0d6621b0e18b61e5966a4b0fc4f7f710.png",
				destPath,
				() => client,
				limiter,
				collisionBehavior: FileCollisionBehaviorType.SkipIfSameSize,
				cacheKey: cacheKey,
				expectedFileSize: payload.Length,
				sidecarTextContent: sidecarText);

			await item3.StartDownloadAsync();
			Assert.Equal(DownloadItemState.Completed, item3.State);
			Assert.True(System.IO.File.Exists(sidecar1));
		} finally {
			MediaDiskCache.TestRootOverride.Value = null;
		}
	}
}
