namespace YiffBrowser.E621.Helpers;

public readonly record struct EmptyStateTip(string Kaomoji, string Syntax, string Description);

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

	private static readonly (string Syntax, string Description)[] tips = [
		("~tag1 ~tag2", "Match either tag (OR search)"),
		("-tag", "Exclude posts containing this tag"),
		("order:random", "Shuffle posts in a random order"),
		("order:score", "Sort by highest community score first"),
		("order:favcount", "Sort by most favorited posts first"),
		("favcount:>100", "Only show posts with over 100 favorites"),
		("score:>=50", "Only show posts with a score of 50 or higher"),
		("rating:s", "Filter to Safe-rated posts only"),
		("-rating:e", "Hide Explicit posts from results"),
		("type:gif", "Find animated GIFs (also works with webm, png, jpg)"),
		("date:week", "Show posts uploaded in the past 7 days"),
		("inpool:true", "Only show posts that belong to a pool"),
		("parent:none", "Hide child variations and show parent posts only"),
		("haschildren:true", "Find posts that have alternate versions"),
		("width:>=1920", "Find high-resolution images at least 1920px wide"),
		("ratio:>1.5", "Find wide landscape / wallpaper aspect ratios"),
		("fav:username", "Browse any user's public favorites"),
		("user:username", "Browse posts uploaded by a specific user"),
		("votedup:anything", "Find posts you've upvoted (when signed in)"),
		("tag*", "Use * as a wildcard to match tags with a prefix"),
	];

	public static EmptyStateTip GetRandom(EmptyStateTip? exclude = null) {
		for (int i = 0; i < 4; i++) {
			(string syntax, string desc) = tips[Random.Shared.Next(tips.Length)];
			string kaomoji = kaomojis[Random.Shared.Next(kaomojis.Length)];
			EmptyStateTip candidate = new(kaomoji, syntax, desc);
			if (exclude is null || candidate.Syntax != exclude.Value.Syntax) {
				return candidate;
			}
		}

		(string s, string d) = tips[Random.Shared.Next(tips.Length)];
		return new EmptyStateTip(kaomojis[Random.Shared.Next(kaomojis.Length)], s, d);
	}
}
