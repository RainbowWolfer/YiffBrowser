using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class RegressionFixesTests {

	[Theory]
	[InlineData((byte)'7', 320, 240)]
	[InlineData((byte)'9', 1920, 1080)]
	public void GifImage_TryReadHeaderDimensions_parses_header_without_decoding_frames(byte versionByte, int width, int height) {
		byte[] header = [
			(byte)'G', (byte)'I', (byte)'F', (byte)'8', versionByte, (byte)'a',
			(byte)(width & 0xFF), (byte)((width >> 8) & 0xFF),
			(byte)(height & 0xFF), (byte)((height >> 8) & 0xFF),
		];

		Assert.True(GifImage.TryReadHeaderDimensions(header, out int parsedWidth, out int parsedHeight));
		Assert.Equal(width, parsedWidth);
		Assert.Equal(height, parsedHeight);
	}

	[Fact]
	public void GifImage_TryReadHeaderDimensions_rejects_invalid_data() {
		byte[] invalid = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
		Assert.False(GifImage.TryReadHeaderDimensions(invalid, out int w, out int h));
		Assert.Equal(0, w);
		Assert.Equal(0, h);
	}

	[Theory]
	[InlineData("https://static1.e621.net/data/ab/cd/test.GIF", true)]
	[InlineData("https://static1.e621.net/data/ab/cd/test.gif?v=123", true)]
	[InlineData("https://static1.e621.net/data/ab/cd/test.png", false)]
	public void BitmapCacheItem_IsGif_is_case_insensitive_and_ignores_query(string url, bool expected) {
		BitmapCacheItem item = new(url);
		Assert.Equal(expected, item.IsGif);
	}

	[Fact]
	public void E621Post_CommentCount_raises_PropertyChanged() {
		E621Post post = new() { CommentCount = 2 };
		List<string?> raised = [];
		post.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

		post.CommentCount = 3;
		post.CommentCount = 3;

		Assert.Equal([nameof(E621Post.CommentCount)], raised);
	}

	[Fact]
	public void NameTemplateHandler_validates_and_generates_sanitized_filename() {
		Assert.True(NameTemplateHandler.ValidateTemplate("<id>_<authors>", out _));
		Assert.False(NameTemplateHandler.ValidateTemplate("<id>_<unknown>", out _));
		Assert.False(NameTemplateHandler.ValidateTemplate("   ", out _));

		TestTemplateItem item = new("e621.net", "42", "abcdef", ["art:ist/1"], "png");
		string name = NameTemplateHandler.GenerateFilename(item, "<id>_<authors>");
		Assert.EndsWith(".png", name);
		Assert.Contains("42", name);
		Assert.DoesNotContain("/", name);
		Assert.DoesNotContain(":", name);
	}

	[Fact]
	public void WindowBoundsHelper_clamps_offscreen_window_into_work_area() {
		Rect result = WindowBoundsHelper.ClampToVirtualScreen(-99999, -99999, 800, 600);
		Assert.True(result.Width > 0);
		Assert.True(result.Height > 0);
		Assert.True(result.Left >= SystemParameters.VirtualScreenLeft);
		Assert.True(result.Top >= SystemParameters.VirtualScreenTop);
	}

	[Fact]
	public void QuickSearchPresets_defaults_and_merge_avoid_duplicates_and_replace_exclusive_meta() {
		List<QuickSearchPresetState> defaults = QuickSearchPresetsService.CreateDefaults();
		Assert.NotEmpty(defaults);
		Assert.Contains(defaults, p => p.Tags == "order:rank");
		Assert.Contains(defaults, p => p.Tags == "type:webm");

		Assert.Equal("wolf type:webm ", QuickSearchPresetsService.MergeIntoSearchText("wolf", "type:webm"));
		Assert.Equal("wolf type:webm ", QuickSearchPresetsService.MergeIntoSearchText("wolf type:webm", "type:webm"));
		Assert.Equal("wolf order:score ", QuickSearchPresetsService.MergeIntoSearchText("wolf order:rank", "order:score"));
		Assert.Equal("wolf rating:s ", QuickSearchPresetsService.MergeIntoSearchText("wolf rating:e", "rating:s"));
	}

	[Fact]
	public void E621API_E926_uses_e621_api_host_and_enforces_safe_rating_tag() {
		Assert.Equal("e926.net", E621API.GetHost(ModuleType.E926));
		Assert.Equal("e621.net", E621API.GetApiHost(ModuleType.E926));
		Assert.Equal("e621.net", E621API.GetApiHost(ModuleType.E621));
		Assert.Equal("e6ai.net", E621API.GetApiHost(ModuleType.E6AI));
		Assert.Equal("floofgens.net", E621API.GetHost(ModuleType.Floofgens));
		Assert.Equal("floofgens.net", E621API.GetApiHost(ModuleType.Floofgens));
		Assert.Equal("blep.art", E621API.GetHost(ModuleType.BlepArt));
		Assert.Equal("blep.art", E621API.GetApiHost(ModuleType.BlepArt));

		Assert.Equal("Floofgens", ModuleType.Floofgens.GetDisplayName());
		Assert.Equal("Blep.art", ModuleType.BlepArt.GetDisplayName());

		Assert.Equal("rating:s", E621API.BuildSearchTags(ModuleType.E926, []));
		Assert.Equal("wallpaper rating:s", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper"]));
		Assert.Equal("wallpaper rating:safe", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper", "rating:safe"]));
		Assert.Equal("wallpaper rating:s", E621API.BuildSearchTags(ModuleType.E926, ["wallpaper", "rating:s"]));
		Assert.Equal("wallpaper", E621API.BuildSearchTags(ModuleType.E621, ["wallpaper"]));
		Assert.Equal("fox", E621API.BuildSearchTags(ModuleType.Floofgens, ["fox"]));
		Assert.Equal("fox", E621API.BuildSearchTags(ModuleType.BlepArt, ["fox"]));
	}

	[Fact]
	public void WindowBase_ToggleFullScreen_PreservesResizeMode_AndDoesNotUnloadContent() {
		Exception? failure = null;
		Thread sta = new(() => {
			WindowBase? window = null;
			try {
				Border child = new();
				int unloadCount = 0;
				child.Unloaded += (_, _) => unloadCount++;

				window = new WindowBase {
					Width = 640,
					Height = 480,
					ResizeMode = ResizeMode.CanResizeWithGrip,
					ShowActivated = false,
					ShowInTaskbar = false,
					Opacity = 0,
					Content = child,
				};

				List<bool> events = [];
				window.FullScreenChanged += (_, state) => events.Add(state);

				window.Show();
				Assert.NotEqual(0, window.WindowHandle);
				Assert.False(window.IsFullScreen);

				window.ToggleFullScreen();
				Assert.True(window.IsFullScreen);
				Assert.Equal(ResizeMode.CanResizeWithGrip, window.ResizeMode);
				Assert.Equal(0, unloadCount);

				window.ToggleFullScreen();
				Assert.False(window.IsFullScreen);
				Assert.Equal(ResizeMode.CanResizeWithGrip, window.ResizeMode);
				Assert.Equal(0, unloadCount);
				Assert.Equal([true, false], events);
			} catch (Exception ex) {
				failure = ex;
			} finally {
				window?.Close();
			}
		});
		sta.SetApartmentState(ApartmentState.STA);
		sta.Start();
		sta.Join();

		if (failure != null) {
			throw new AggregateException(failure);
		}
	}

	private sealed record TestTemplateItem(string Site, string Id, string Md5, IEnumerable<string> Authors, string Extension) : INameTemplateItem;
}
