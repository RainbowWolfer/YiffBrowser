using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xunit;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public sealed class PasteAndReverseSearchTests {
	[Theory]
	[InlineData("https://e621.net/posts/4809521", ModuleType.E926, PasteQuickOpenKind.Post, ModuleType.E621, 4809521)]
	[InlineData("https://e926.net/post/show/314159?q=wolf", ModuleType.E621, PasteQuickOpenKind.Post, ModuleType.E926, 314159)]
	[InlineData("https://floofgens.net/posts/7788.json", ModuleType.E621, PasteQuickOpenKind.Post, ModuleType.Floofgens, 7788)]
	[InlineData("https://blep.art/pools/1234", ModuleType.E621, PasteQuickOpenKind.Pool, ModuleType.BlepArt, 1234)]
	[InlineData("https://e621.net/post_sets/9001", ModuleType.E926, PasteQuickOpenKind.Set, ModuleType.E621, 9001)]
	[InlineData("Check this out: [cute](https://blep.art/posts/54321)!", ModuleType.E926, PasteQuickOpenKind.Post, ModuleType.BlepArt, 54321)]
	[InlineData("#4809521", ModuleType.E926, PasteQuickOpenKind.Post, ModuleType.E926, 4809521)]
	[InlineData("4809521", ModuleType.BlepArt, PasteQuickOpenKind.Post, ModuleType.BlepArt, 4809521)]
	[InlineData("post #1024", ModuleType.Floofgens, PasteQuickOpenKind.Post, ModuleType.Floofgens, 1024)]
	[InlineData("id:2048", ModuleType.E621, PasteQuickOpenKind.Post, ModuleType.E621, 2048)]
	[InlineData("pool #77", ModuleType.E926, PasteQuickOpenKind.Pool, ModuleType.E926, 77)]
	[InlineData("pool:88", ModuleType.E621, PasteQuickOpenKind.Pool, ModuleType.E621, 88)]
	[InlineData("set #99", ModuleType.BlepArt, PasteQuickOpenKind.Set, ModuleType.BlepArt, 99)]
	[InlineData("post_set:101", ModuleType.E621, PasteQuickOpenKind.Set, ModuleType.E621, 101)]
	[InlineData("/posts/65535", ModuleType.E926, PasteQuickOpenKind.Post, ModuleType.E926, 65535)]
	public void Parse_RecognizesSiteUrls_ChatSnippets_AndShorthands(
		string input,
		ModuleType currentModule,
		PasteQuickOpenKind expectedKind,
		ModuleType expectedModule,
		int expectedId
	) {
		PasteQuickOpenTarget target = PasteQuickOpenHelper.Parse(input, currentModule);
		Assert.True(target.IsRecognized);
		Assert.Equal(expectedKind, target.Kind);
		Assert.Equal(expectedModule, target.ModuleType);
		Assert.Equal(expectedId, target.TargetId);
	}

	[Fact]
	public void Parse_RecognizesTagSearch_WikiWithParentheses_AndCdnMd5Links() {
		PasteQuickOpenTarget searchUrl = PasteQuickOpenHelper.Parse(
			"https://e926.net/posts?tags=arctic_fox+solo",
			ModuleType.E621);
		Assert.Equal(PasteQuickOpenKind.TagSearch, searchUrl.Kind);
		Assert.Equal(ModuleType.E926, searchUrl.ModuleType);
		Assert.Equal(["arctic_fox", "solo"], searchUrl.Tags);

		PasteQuickOpenTarget rootQuery = PasteQuickOpenHelper.Parse(
			"https://blep.art/?tags=wolf+order%3Ascore",
			ModuleType.E621);
		Assert.Equal(PasteQuickOpenKind.TagSearch, rootQuery.Kind);
		Assert.Equal(ModuleType.BlepArt, rootQuery.ModuleType);
		Assert.Equal(["wolf", "order:score"], rootQuery.Tags);

		// Trailing sentence period must strip without eating balanced ')' in wiki slug
		PasteQuickOpenTarget wikiInProse = PasteQuickOpenHelper.Parse(
			"See https://e621.net/wiki_pages/renamon_(digimon).",
			ModuleType.E926);
		Assert.Equal(PasteQuickOpenKind.TagSearch, wikiInProse.Kind);
		Assert.Equal(ModuleType.E621, wikiInProse.ModuleType);
		Assert.Equal(["renamon_(digimon)"], wikiInProse.Tags);

		PasteQuickOpenTarget cdnSample = PasteQuickOpenHelper.Parse(
			"https://static1.e621.net/data/sample/12/34/0123456789ABCDEF0123456789ABCDEF.jpg",
			ModuleType.E926);
		Assert.Equal(PasteQuickOpenKind.TagSearch, cdnSample.Kind);
		Assert.Equal(ModuleType.E621, cdnSample.ModuleType);
		Assert.Equal(["md5:0123456789abcdef0123456789abcdef"], cdnSample.Tags);

		PasteQuickOpenTarget cdnVideoVariant = PasteQuickOpenHelper.Parse(
			"https://cdn.blep.art/data/fedcba9876543210fedcba9876543210_720p.mp4",
			ModuleType.E621);
		Assert.Equal(PasteQuickOpenKind.TagSearch, cdnVideoVariant.Kind);
		Assert.Equal(ModuleType.BlepArt, cdnVideoVariant.ModuleType);
		Assert.Equal(["md5:fedcba9876543210fedcba9876543210"], cdnVideoVariant.Tags);

		PasteQuickOpenTarget bareMd5 = PasteQuickOpenHelper.Parse(
			"0123456789ABCDEF0123456789ABCDEF",
			ModuleType.Floofgens);
		Assert.Equal(PasteQuickOpenKind.TagSearch, bareMd5.Kind);
		Assert.Equal(ModuleType.Floofgens, bareMd5.ModuleType);
		Assert.Equal(["md5:0123456789abcdef0123456789abcdef"], bareMd5.Tags);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   \t\r\n  ")]
	[InlineData("#0")]
	[InlineData("0")]
	[InlineData("#-42")]
	[InlineData("#99999999999999")]
	[InlineData("Meeting at 10:30 tomorrow")]
	[InlineData("https://github.com/RainbowWolfer/YiffBrowser/issues/12")]
	[InlineData("line1\n4809521")]
	public void Parse_RejectsEmpty_Invalid_AndUnrelatedText(string? input) {
		PasteQuickOpenTarget target = PasteQuickOpenHelper.Parse(input, ModuleType.E621);
		Assert.False(target.IsRecognized);
		Assert.Equal(PasteQuickOpenKind.Unrecognized, target.Kind);
	}

	[Fact]
	public void Parse_InterceptsRetiredE6AiLinks_WithoutRevivingRetiredModule() {
		PasteQuickOpenTarget retired = PasteQuickOpenHelper.Parse("https://e6ai.net/posts/12345", ModuleType.E926);
		Assert.False(retired.IsRecognized);
		Assert.Equal(PasteQuickOpenKind.RetiredSite, retired.Kind);
		Assert.Equal(ModuleType.E6AI, retired.ModuleType);
	}

	[Fact]
	public void CtrlV_RemainsSuppressedInEditableTextBox_AndAllowedOutsideTextInputs() {
		WpfTestApplicationHost.Run(() => {
			TextBox editableBox = new();
			TextBox readOnlyBox = new() { IsReadOnly = true };
			Button nonTextButton = new() { Focusable = true };
			StackPanel panel = new();
			panel.Children.Add(editableBox);
			panel.Children.Add(readOnlyBox);
			panel.Children.Add(nonTextButton);

			Window host = WpfTestApplicationHost.CloakWindow(new Window {
				Width = 200,
				Height = 120,
				WindowStyle = WindowStyle.None,
				Content = panel,
			});

			try {
				host.Show();
				host.UpdateLayout();

				Assert.True(ShortcutInputGuard.ShouldSuppressForTextInput(editableBox, Key.V, ModifierKeys.Control));
				Assert.False(ShortcutInputGuard.ShouldSuppressForTextInput(readOnlyBox, Key.V, ModifierKeys.Control));
				Assert.False(ShortcutInputGuard.ShouldSuppressForTextInput(nonTextButton, Key.V, ModifierKeys.Control));
			} finally {
				host.Close();
			}
		});
	}

	[Fact]
	public void ReverseImageSearch_SelectsOptimalImageUrl_AndFormatsAllFourEngines() {
		E621Post normalPng = new() {
			ID = 100,
			File = new YiffBrowser.E621.Models.E621.File {
				Ext = "png",
				Size = 2 * 1024 * 1024,
				URL = "https://static1.e621.net/data/ab/cd/normal.png",
			},
			Sample = new Sample { URL = "https://static1.e621.net/data/sample/ab/cd/normal.jpg" },
			Preview = new Preview { URL = "https://static1.e621.net/data/preview/ab/cd/normal.jpg" },
		};

		Assert.Equal("https://static1.e621.net/data/ab/cd/normal.png", ReverseImageSearchHelper.SelectSearchableImageUrl(normalPng));
		string encodedNormal = Uri.EscapeDataString("https://static1.e621.net/data/ab/cd/normal.png");
		Assert.Equal($"https://saucenao.com/search.php?db=999&url={encodedNormal}", ReverseImageSearchHelper.BuildSearchUrl(ReverseImageSearchEngine.SauceNao, normalPng));
		Assert.Equal($"https://e621.net/iqdb_queries?url={encodedNormal}", ReverseImageSearchHelper.BuildSearchUrl(ReverseImageSearchEngine.E621Iqdb, normalPng));
		Assert.Equal($"https://lens.google.com/uploadbyurl?url={encodedNormal}", ReverseImageSearchHelper.BuildSearchUrl(ReverseImageSearchEngine.GoogleLens, normalPng));
		Assert.Equal($"https://yandex.com/images/search?rpt=imageview&url={encodedNormal}", ReverseImageSearchHelper.BuildSearchUrl(ReverseImageSearchEngine.Yandex, normalPng));

		// Heavy (>8 MB) lossless PNG prefers Sample JPG so reverse-search services do not reject or time out
		E621Post heavyPng = new() {
			ID = 101,
			File = new YiffBrowser.E621.Models.E621.File {
				Ext = "png",
				Size = 22 * 1024 * 1024,
				URL = "https://static1.e621.net/data/ab/cd/huge.png",
			},
			Sample = new Sample { URL = "https://static1.e621.net/data/sample/ab/cd/huge.jpg" },
			Preview = new Preview { URL = "https://static1.e621.net/data/preview/ab/cd/huge.jpg" },
		};
		Assert.Equal("https://static1.e621.net/data/sample/ab/cd/huge.jpg", ReverseImageSearchHelper.SelectSearchableImageUrl(heavyPng));

		// WebM video prefers static poster Sample/Preview and never emits a .webm URL
		E621Post webmWithSample = new() {
			ID = 102,
			File = new YiffBrowser.E621.Models.E621.File {
				Ext = "webm",
				Size = 15 * 1024 * 1024,
				URL = "https://static1.e621.net/data/ab/cd/clip.webm",
			},
			Sample = new Sample { URL = "https://static1.e621.net/data/sample/ab/cd/clip.jpg" },
			Preview = new Preview { URL = "https://static1.e621.net/data/preview/ab/cd/clip.jpg" },
		};
		Assert.Equal("https://static1.e621.net/data/sample/ab/cd/clip.jpg", ReverseImageSearchHelper.SelectSearchableImageUrl(webmWithSample));

		E621Post webmWithoutPoster = new() {
			ID = 103,
			File = new YiffBrowser.E621.Models.E621.File {
				Ext = "webm",
				URL = "https://static1.e621.net/data/ab/cd/clip.webm",
			},
		};
		Assert.False(ReverseImageSearchHelper.HasSearchableImageUrl(webmWithoutPoster));
		Assert.Null(ReverseImageSearchHelper.BuildSearchUrl(ReverseImageSearchEngine.SauceNao, webmWithoutPoster));
	}
}
