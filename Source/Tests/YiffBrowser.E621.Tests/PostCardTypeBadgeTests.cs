using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public sealed class PostCardTypeBadgeTests {
	[Fact]
	public void FormatCardTypeBadge_AnimatedOnly_HidesStaticImagesAndShowsGifAndVideoDuration() {
		E621Post staticPng = new() {
			ID = 1,
			File = new File { Ext = "png", Width = 4096, Height = 4096 },
		};
		string pngText = E621TypeHintConverter.FormatCardTypeBadge(
			staticPng, E621FileType.PNG, PostCardTypeBadgeMode.AnimatedOnly, out bool pngVisible, out bool pngVideo);
		Assert.False(pngVisible);
		Assert.False(pngVideo);
		Assert.Equal(string.Empty, pngText);

		E621Post gif = new() {
			ID = 2,
			File = new File { Ext = "gif", Width = 800, Height = 600 },
		};
		string gifText = E621TypeHintConverter.FormatCardTypeBadge(
			gif, E621FileType.GIF, PostCardTypeBadgeMode.AnimatedOnly, out bool gifVisible, out bool gifVideo);
		Assert.True(gifVisible);
		Assert.False(gifVideo);
		Assert.Equal("GIF", gifText);

		E621Post webm = new() {
			ID = 3,
			Duration = "14.6",
			File = new File { Ext = "webm", Width = 1920, Height = 1080 },
		};
		string webmText = E621TypeHintConverter.FormatCardTypeBadge(
			webm, E621FileType.WEBM, PostCardTypeBadgeMode.AnimatedOnly, out bool webmVisible, out bool webmVideo);
		Assert.True(webmVisible);
		Assert.True(webmVideo);
		Assert.Equal("15s", webmText);
	}

	[Fact]
	public void FormatCardTypeBadge_AnimatedAndHiRes_BadgesOnly4KPlusStaticImagesAndAnimated() {
		E621Post normalJpg = new() {
			ID = 10,
			File = new File { Ext = "jpg", Width = 1920, Height = 1080 },
		};
		E621TypeHintConverter.FormatCardTypeBadge(
			normalJpg, E621FileType.JPG, PostCardTypeBadgeMode.AnimatedAndHiRes, out bool normalVisible, out _);
		Assert.False(normalVisible);

		E621Post hiResPng = new() {
			ID = 11,
			File = new File { Ext = "png", Width = 2400, Height = 4200 },
		};
		string hiResText = E621TypeHintConverter.FormatCardTypeBadge(
			hiResPng, E621FileType.PNG, PostCardTypeBadgeMode.AnimatedAndHiRes, out bool hiResVisible, out bool hiResVideo);
		Assert.True(hiResVisible);
		Assert.False(hiResVideo);
		Assert.Equal("PNG · 4K", hiResText);

		E621Post ultraPng = new() {
			ID = 12,
			File = new File { Ext = "png", Width = 8000, Height = 5000 },
		};
		string ultraText = E621TypeHintConverter.FormatCardTypeBadge(
			ultraPng, E621FileType.PNG, PostCardTypeBadgeMode.AnimatedAndHiRes, out bool ultraVisible, out _);
		Assert.True(ultraVisible);
		Assert.Equal("PNG · 8K", ultraText);
	}

	[Fact]
	public void FormatCardTypeBadge_AllFormatsAndResolution_ShowsFormatDurationAndDimensions() {
		E621Post png = new() {
			ID = 20,
			File = new File { Ext = "png", Width = 1600, Height = 2400 },
		};
		Assert.Equal(
			"PNG",
			E621TypeHintConverter.FormatCardTypeBadge(png, E621FileType.PNG, PostCardTypeBadgeMode.AllFormats, out bool allFmtVis, out _));
		Assert.True(allFmtVis);

		Assert.Equal(
			"PNG · 1600×2400",
			E621TypeHintConverter.FormatCardTypeBadge(png, E621FileType.PNG, PostCardTypeBadgeMode.AllFormatsAndResolution, out bool allResVis, out _));
		Assert.True(allResVis);

		E621Post mp4 = new() {
			ID = 21,
			Duration = "30.2",
			File = new File { Ext = "mp4", Width = 1920, Height = 1080 },
		};
		Assert.Equal(
			"MP4 · 30s · 1920×1080",
			E621TypeHintConverter.FormatCardTypeBadge(mp4, E621FileType.MP4, PostCardTypeBadgeMode.AllFormatsAndResolution, out _, out bool mp4Video));
		Assert.True(mp4Video);
	}
}
