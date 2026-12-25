using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public readonly record struct EmptyStateTip(string Kaomoji, string Syntax, string Description, string? TipKey = null) {
	public string DisplayDescription => !string.IsNullOrEmpty(TipKey)
		? LocalizationService.Instance.GetString(TipKey)
		: Description;
}

public static class SearchTipsHelper {
	private static readonly string[] kaomojis = [
		"(・_・;)",
		"(=・ω・=)",
		"(´・ω・`)",
		"¯\\_(ツ)_/¯",
		"(=^・ω・^=)",
		"(*・ω・)",
		"(°△°|||)",
		"(;´・ω・`)",
		"(o_O)",
		"(^_^;)",
	];

	private static readonly (string Syntax, string TipKey, string FallbackDescription)[] tips = [
		("~tag1 ~tag2", LocKeys.E621_SearchTips_Tip01, "Match either tag (OR search)"),
		("-tag", LocKeys.E621_SearchTips_Tip02, "Exclude posts containing this tag"),
		("order:random", LocKeys.E621_SearchTips_Tip03, "Shuffle posts in a random order"),
		("order:score", LocKeys.E621_SearchTips_Tip04, "Sort by highest community score first"),
		("order:favcount", LocKeys.E621_SearchTips_Tip05, "Sort by most favorited posts first"),
		("favcount:>100", LocKeys.E621_SearchTips_Tip06, "Only show posts with over 100 favorites"),
		("score:>=50", LocKeys.E621_SearchTips_Tip07, "Only show posts with a score of 50 or higher"),
		("rating:s", LocKeys.E621_SearchTips_Tip08, "Filter to Safe-rated posts only"),
		("-rating:e", LocKeys.E621_SearchTips_Tip09, "Hide Explicit posts from results"),
		("type:gif", LocKeys.E621_SearchTips_Tip10, "Find animated GIFs (also works with webm, png, jpg)"),
		("date:week", LocKeys.E621_SearchTips_Tip11, "Show posts uploaded in the past 7 days"),
		("inpool:true", LocKeys.E621_SearchTips_Tip12, "Only show posts that belong to a pool"),
		("parent:none", LocKeys.E621_SearchTips_Tip13, "Hide child variations and show parent posts only"),
		("haschildren:true", LocKeys.E621_SearchTips_Tip14, "Find posts that have alternate versions"),
		("width:>=1920", LocKeys.E621_SearchTips_Tip15, "Find high-resolution images at least 1920px wide"),
		("ratio:>1.5", LocKeys.E621_SearchTips_Tip16, "Find wide landscape / wallpaper aspect ratios"),
		("fav:username", LocKeys.E621_SearchTips_Tip17, "Browse any user's public favorites"),
		("user:username", LocKeys.E621_SearchTips_Tip18, "Browse posts uploaded by a specific user"),
		("votedup:anything", LocKeys.E621_SearchTips_Tip19, "Find posts you've upvoted (when signed in)"),
		("tag*", LocKeys.E621_SearchTips_Tip20, "Use * as a wildcard to match tags with a prefix"),
	];

	public static EmptyStateTip GetRandom(EmptyStateTip? exclude = null) {
		for (int i = 0; i < 4; i++) {
			(string syntax, string tipKey, string fallback) = tips[Random.Shared.Next(tips.Length)];
			string kaomoji = kaomojis[Random.Shared.Next(kaomojis.Length)];
			string desc = LocalizationService.Instance.GetString(tipKey);
			EmptyStateTip candidate = new(kaomoji, syntax, desc.Length > 0 ? desc : fallback, tipKey);
			if (exclude is null || candidate.Syntax != exclude.Value.Syntax) {
				return candidate;
			}
		}

		(string s, string k, string d) = tips[Random.Shared.Next(tips.Length)];
		string localized = LocalizationService.Instance.GetString(k);
		return new EmptyStateTip(kaomojis[Random.Shared.Next(kaomojis.Length)], s, localized.Length > 0 ? localized : d, k);
	}
}
