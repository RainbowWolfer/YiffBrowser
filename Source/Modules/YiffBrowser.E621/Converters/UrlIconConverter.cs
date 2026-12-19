using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Converters;

public class UrlIconConverter : IValueConverter {
	private static readonly (string Domain, string IconPath)[] DomainIconMap = [
		// X / Twitter (keep x.com distinct from legacy twitter.com / twimg.com)
		("x.com", IconResources.Sites.X_PNG),
		("fixupx.com", IconResources.Sites.X_PNG),
		("fixvx.com", IconResources.Sites.X_PNG),
		("twitter.com", IconResources.Sites.Twitter_PNG),
		("twimg.com", IconResources.Sites.Twitter_PNG),
		("t.co", IconResources.Sites.Twitter_PNG),
		("fxtwitter.com", IconResources.Sites.Twitter_PNG),
		("vxtwitter.com", IconResources.Sites.Twitter_PNG),
		("twitpic.com", IconResources.Sites.Twitter_PNG),

		// Bluesky
		("bsky.app", IconResources.Sites.Bluesky_PNG),
		("bsky.social", IconResources.Sites.Bluesky_PNG),
		("bsky.network", IconResources.Sites.Bluesky_PNG),
		("fxbsky.app", IconResources.Sites.Bluesky_PNG),

		// Furry & art galleries
		("furaffinity.net", IconResources.Sites.Furaffinity_PNG),
		("facdn.net", IconResources.Sites.Furaffinity_PNG),
		("fxraffinity.net", IconResources.Sites.Furaffinity_PNG),
		("xfuraffinity.net", IconResources.Sites.Furaffinity_PNG),
		("inkbunny.net", IconResources.Sites.InkBunny_PNG),
		("metapix.net", IconResources.Sites.InkBunny_PNG),
		("deviantart.com", IconResources.Sites.DeviantArt_PNG),
		("deviantart.net", IconResources.Sites.DeviantArt_PNG),
		("wixmp.com", IconResources.Sites.DeviantArt_PNG),
		("fav.me", IconResources.Sites.DeviantArt_PNG),
		("sta.sh", IconResources.Sites.DeviantArt_PNG),
		("newgrounds.com", IconResources.Sites.NewGrounds_PNG),
		("ngfiles.com", IconResources.Sites.NewGrounds_PNG),
		("ungrounded.net", IconResources.Sites.NewGrounds_PNG),
		("pixiv.net", IconResources.Sites.Pixiv_PNG),
		("pximg.net", IconResources.Sites.Pixiv_PNG),
		("pixiv.me", IconResources.Sites.Pixiv_PNG),
		("weasyl.com", IconResources.Sites.weasyl_PNG),
		("furrynetwork.com", IconResources.Sites.FurryNetwork_PNG),
		("sofurry.com", IconResources.Sites.SoFurry_PNG),
		("sofurryfiles.com", IconResources.Sites.SoFurry_PNG),
		("itaku.ee", IconResources.Sites.Itaku_PNG),
		("derpibooru.org", IconResources.Sites.Derpibooru_PNG),
		("derpicdn.net", IconResources.Sites.Derpibooru_PNG),
		("trixiebooru.org", IconResources.Sites.Derpibooru_PNG),
		("piczel.tv", IconResources.Sites.Piczel_PNG),
		("artstation.com", IconResources.Sites.ArtStation_PNG),
		("itch.io", IconResources.Sites.ItchIo_PNG),
		("itch.zone", IconResources.Sites.ItchIo_PNG),
		("civitai.com", IconResources.Sites.Civitai_PNG),
		("civitai.red", IconResources.Sites.Civitai_PNG),

		// Support & commissions
		("patreon.com", IconResources.Sites.Patreon_PNG),
		("patreonusercontent.com", IconResources.Sites.Patreon_PNG),
		("subscribestar.adult", IconResources.Sites.SubscribeStar_PNG),
		("subscribestar.com", IconResources.Sites.SubscribeStar_PNG),
		("subscribestar.art", IconResources.Sites.SubscribeStar_PNG),
		("fanbox.cc", IconResources.Sites.Fanbox_PNG),
		("boosty.to", IconResources.Sites.Boosty_PNG),
		("ko-fi.com", IconResources.Sites.KoFi_PNG),

		// Messaging, social & archives
		("t.me", IconResources.Sites.Telegram_PNG),
		("telegram.me", IconResources.Sites.Telegram_PNG),
		("telegram.org", IconResources.Sites.Telegram_PNG),
		("telegra.ph", IconResources.Sites.Telegram_PNG),
		("discord.com", IconResources.Sites.Discord_PNG),
		("discordapp.com", IconResources.Sites.Discord_PNG),
		("discordapp.net", IconResources.Sites.Discord_PNG),
		("discord.gg", IconResources.Sites.Discord_PNG),
		("4chan.org", IconResources.Sites.FourChan_PNG),
		("4channel.org", IconResources.Sites.FourChan_PNG),
		("4cdn.org", IconResources.Sites.FourChan_PNG),
		("desuarchive.org", IconResources.Sites.FourChan_PNG),
		("desu-usergeneratedcontent.xyz", IconResources.Sites.FourChan_PNG),
		("b4k.co", IconResources.Sites.FourChan_PNG),
		("b4k.dev", IconResources.Sites.FourChan_PNG),
		("archived.moe", IconResources.Sites.FourChan_PNG),
		("warosu.org", IconResources.Sites.FourChan_PNG),
		("yuki.la", IconResources.Sites.FourChan_PNG),
		("tumblr.com", IconResources.Sites.tumblr_PNG),
		("umblr.com", IconResources.Sites.tumblr_PNG),
		("instagram.com", IconResources.Sites.Instagram_PNG),
		("cdninstagram.com", IconResources.Sites.Instagram_PNG),
		("instagr.am", IconResources.Sites.Instagram_PNG),
		("ddinstagram.com", IconResources.Sites.Instagram_PNG),
		("reddit.com", IconResources.Sites.Reddit_PNG),
		("redd.it", IconResources.Sites.Reddit_PNG),
		("redditmedia.com", IconResources.Sites.Reddit_PNG),
		("youtube.com", IconResources.Sites.YouTube_PNG),
		("youtu.be", IconResources.Sites.YouTube_PNG),
		("ytimg.com", IconResources.Sites.YouTube_PNG),
		("linktr.ee", IconResources.Sites.Linktree_PNG),

		// Mastodon / Fediverse instances
		("mastodon.social", IconResources.Sites.Mastodon_PNG),
		("mastodon.art", IconResources.Sites.Mastodon_PNG),
		("mastodon.online", IconResources.Sites.Mastodon_PNG),
		("mstdn.jp", IconResources.Sites.Mastodon_PNG),
		("pawoo.net", IconResources.Sites.Mastodon_PNG),
		("baraag.net", IconResources.Sites.Mastodon_PNG),
		("meow.social", IconResources.Sites.Mastodon_PNG),
		("pawb.fun", IconResources.Sites.Mastodon_PNG),
		("bark.lgbt", IconResources.Sites.Mastodon_PNG),
		("cubhub.social", IconResources.Sites.Mastodon_PNG),
		("furry.engineer", IconResources.Sites.Mastodon_PNG),
		("chitter.xyz", IconResources.Sites.Mastodon_PNG),
		("macrofurs.social", IconResources.Sites.Mastodon_PNG),
		("yiff.life", IconResources.Sites.Mastodon_PNG),

		// Cloud storage
		("mega.nz", IconResources.Sites.Mega_PNG),
		("mega.co.nz", IconResources.Sites.Mega_PNG),
		("mega.io", IconResources.Sites.Mega_PNG),

		// Supported booru sites
		("e621.net", IconResources.Sites.E621_PNG),
		("e926.net", IconResources.Sites.E621_PNG),
		("e6ai.net", IconResources.Sites.E6AI_PNG),
		("floofgens.net", IconResources.Sites.Floofgens_PNG),
		("blep.art", IconResources.Sites.BlepArt_PNG),
	];

	public static string? NormalizeSourceUrl(string? rawUrl) {
		if (string.IsNullOrWhiteSpace(rawUrl)) {
			return null;
		}
		string cleaned = rawUrl.Trim();
		if (cleaned.StartsWith('-')) {
			cleaned = cleaned[1..].Trim();
		}
		return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
	}

	public static string? ResolveIconPath(string? rawUrl) {
		string? normalized = NormalizeSourceUrl(rawUrl);
		if (normalized == null) {
			return null;
		}

		string candidate = normalized;
		if (!candidate.Contains("://", StringComparison.Ordinal)) {
			candidate = "https://" + candidate;
		}

		if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri) || string.IsNullOrEmpty(uri.Host)) {
			return null;
		}

		string host = uri.Host.ToLowerInvariant();
		if (host.StartsWith("www.", StringComparison.Ordinal)) {
			host = host[4..];
		}

		foreach ((string domain, string iconPath) in DomainIconMap) {
			if (MatchesDomain(host, domain)) {
				return iconPath;
			}
		}

		return null;
	}

	private static bool MatchesDomain(string host, string domain) =>
		string.Equals(host, domain, StringComparison.Ordinal)
		|| (host.Length > domain.Length && host.EndsWith("." + domain, StringComparison.Ordinal));

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
		value is string url ? ResolveIconPath(url) ?? DependencyProperty.UnsetValue : DependencyProperty.UnsetValue;

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
