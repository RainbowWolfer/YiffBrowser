using Xunit;
using YiffBrowser.E621.Converters;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Tests;

public class UrlIconConverterTests {
	[Theory]
	[InlineData("https://x.com/artist/status/123", nameof(IconResources.Sites.X_PNG))]
	[InlineData("https://fixupx.com/artist/status/123", nameof(IconResources.Sites.X_PNG))]
	[InlineData("-https://x.com/deleted_artist/status/456", nameof(IconResources.Sites.X_PNG))]
	[InlineData("https://twitter.com/artist/status/123", nameof(IconResources.Sites.Twitter_PNG))]
	[InlineData("https://pbs.twimg.com/media/abc.jpg", nameof(IconResources.Sites.Twitter_PNG))]
	[InlineData("https://video.twimg.com/ext_tw_video/1.mp4", nameof(IconResources.Sites.Twitter_PNG))]
	[InlineData("https://fxtwitter.com/artist/status/123", nameof(IconResources.Sites.Twitter_PNG))]
	[InlineData("https://bsky.app/profile/artist.bsky.social/post/1", nameof(IconResources.Sites.Bluesky_PNG))]
	[InlineData("https://cdn.bsky.app/img/feed_fullsize/1", nameof(IconResources.Sites.Bluesky_PNG))]
	[InlineData("https://porcini.us-east.host.bsky.network/xrpc/blob", nameof(IconResources.Sites.Bluesky_PNG))]
	[InlineData("https://www.furaffinity.net/view/12345/", nameof(IconResources.Sites.Furaffinity_PNG))]
	[InlineData("https://d2.facdn.net/art/foo/bar.png", nameof(IconResources.Sites.Furaffinity_PNG))]
	[InlineData("https://inkbunny.net/s/12345", nameof(IconResources.Sites.InkBunny_PNG))]
	[InlineData("https://qc.ib.metapix.net/files/full/1.jpg", nameof(IconResources.Sites.InkBunny_PNG))]
	[InlineData("https://www.deviantart.com/a/art/b-123", nameof(IconResources.Sites.DeviantArt_PNG))]
	[InlineData("https://images-wixmp-ed30a86b8c4ca887773594c2.wixmp.com/f/1.png", nameof(IconResources.Sites.DeviantArt_PNG))]
	[InlineData("https://www.newgrounds.com/art/view/a/b", nameof(IconResources.Sites.NewGrounds_PNG))]
	[InlineData("https://art.ngfiles.com/images/1/2.png", nameof(IconResources.Sites.NewGrounds_PNG))]
	[InlineData("https://uploads.ungrounded.net/1/2.png", nameof(IconResources.Sites.NewGrounds_PNG))]
	[InlineData("https://www.pixiv.net/en/artworks/12345", nameof(IconResources.Sites.Pixiv_PNG))]
	[InlineData("https://i.pximg.net/img-original/img/1.png", nameof(IconResources.Sites.Pixiv_PNG))]
	[InlineData("https://artist.fanbox.cc/posts/12345", nameof(IconResources.Sites.Fanbox_PNG))]
	[InlineData("https://www.patreon.com/posts/12345", nameof(IconResources.Sites.Patreon_PNG))]
	[InlineData("https://c10.patreonusercontent.com/4/patreon-media/1.png", nameof(IconResources.Sites.Patreon_PNG))]
	[InlineData("https://subscribestar.art/posts/123", nameof(IconResources.Sites.SubscribeStar_PNG))]
	[InlineData("https://subscribestar.adult/posts/123", nameof(IconResources.Sites.SubscribeStar_PNG))]
	[InlineData("https://boosty.to/artist/posts/123", nameof(IconResources.Sites.Boosty_PNG))]
	[InlineData("https://ko-fi.com/artist", nameof(IconResources.Sites.KoFi_PNG))]
	[InlineData("https://t.me/channel/42", nameof(IconResources.Sites.Telegram_PNG))]
	[InlineData("https://discord.com/channels/1/2/3", nameof(IconResources.Sites.Discord_PNG))]
	[InlineData("https://cdn.discordapp.com/attachments/1/2/3.png", nameof(IconResources.Sites.Discord_PNG))]
	[InlineData("https://itaku.ee/images/123", nameof(IconResources.Sites.Itaku_PNG))]
	[InlineData("https://civitai.red/images/123", nameof(IconResources.Sites.Civitai_PNG))]
	[InlineData("https://blobs-b2.civitai.com/file/1.png", nameof(IconResources.Sites.Civitai_PNG))]
	[InlineData("https://desuarchive.org/trash/thread/1", nameof(IconResources.Sites.FourChan_PNG))]
	[InlineData("https://desu-usergeneratedcontent.xyz/trash/image/1.png", nameof(IconResources.Sites.FourChan_PNG))]
	[InlineData("https://boards.4chan.org/trash/thread/1", nameof(IconResources.Sites.FourChan_PNG))]
	[InlineData("https://artist.tumblr.com/post/123", nameof(IconResources.Sites.tumblr_PNG))]
	[InlineData("https://www.weasyl.com/~artist/submissions/123", nameof(IconResources.Sites.weasyl_PNG))]
	[InlineData("https://furrynetwork.com/artwork/123/", nameof(IconResources.Sites.FurryNetwork_PNG))]
	[InlineData("https://www.sofurry.com/view/123", nameof(IconResources.Sites.SoFurry_PNG))]
	[InlineData("https://derpibooru.org/images/123", nameof(IconResources.Sites.Derpibooru_PNG))]
	[InlineData("https://piczel.tv/gallery/image/123", nameof(IconResources.Sites.Piczel_PNG))]
	[InlineData("https://www.instagram.com/p/abc/", nameof(IconResources.Sites.Instagram_PNG))]
	[InlineData("https://www.reddit.com/r/furry/comments/1/", nameof(IconResources.Sites.Reddit_PNG))]
	[InlineData("https://i.redd.it/abc.png", nameof(IconResources.Sites.Reddit_PNG))]
	[InlineData("https://youtu.be/dQw4w9WgXcQ", nameof(IconResources.Sites.YouTube_PNG))]
	[InlineData("https://linktr.ee/artist", nameof(IconResources.Sites.Linktree_PNG))]
	[InlineData("https://teamdeaddeer.itch.io/game", nameof(IconResources.Sites.ItchIo_PNG))]
	[InlineData("https://www.artstation.com/artwork/abc", nameof(IconResources.Sites.ArtStation_PNG))]
	[InlineData("https://meow.social/@artist/123", nameof(IconResources.Sites.Mastodon_PNG))]
	[InlineData("https://mega.nz/file/abc", nameof(IconResources.Sites.Mega_PNG))]
	[InlineData("https://e621.net/posts/123", nameof(IconResources.Sites.E621_PNG))]
	[InlineData("https://e926.net/posts/123", nameof(IconResources.Sites.E621_PNG))]
	[InlineData("https://e6ai.net/posts/123", nameof(IconResources.Sites.E6AI_PNG))]
	[InlineData("https://floofgens.net/posts/123", nameof(IconResources.Sites.Floofgens_PNG))]
	[InlineData("https://blep.art/posts/161714", nameof(IconResources.Sites.BlepArt_PNG))]
	public void ResolveIconPath_MapsKnownSitesAndCdns(string url, string expectedPropertyName) {
		string? expected = typeof(IconResources.Sites).GetProperty(expectedPropertyName)?.GetValue(null) as string;
		Assert.NotNull(expected);
		Assert.Equal(expected, UrlIconConverter.ResolveIconPath(url));
	}

	[Theory]
	[InlineData("https://notx.com/foo")]
	[InlineData("https://example.com/?ref=tumblr")]
	[InlineData("https://my-personal-art-blog.example/post/1")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public void ResolveIconPath_ReturnsNullForUnknownOrSpoofedDomains(string? url) {
		Assert.Null(UrlIconConverter.ResolveIconPath(url));
	}

	[Fact]
	public void NormalizeSourceUrl_StripsInactiveMinusPrefix() {
		Assert.Equal("https://x.com/artist/status/1", UrlIconConverter.NormalizeSourceUrl("  -https://x.com/artist/status/1  "));
		Assert.Equal("https://blep.art/posts/161714", UrlIconConverter.NormalizeSourceUrl("https://blep.art/posts/161714"));
		Assert.Null(UrlIconConverter.NormalizeSourceUrl("-"));
	}
}
