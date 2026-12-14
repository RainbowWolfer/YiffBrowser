using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public static class E621MetaCompletions {
	private readonly record struct Entry(string Name, string Hint);

	private static readonly Entry[] Entries = [
		new("order:new", "Newest"),
		new("order:score", "Score"),
		new("order:favcount", "Favorites"),
		new("order:rank", "Rank"),
		new("order:random", "Random"),
		new("type:jpg", "JPEG"),
		new("type:png", "PNG"),
		new("type:gif", "GIF"),
		new("type:webp", "WebP"),
		new("type:webm", "WebM"),
		new("type:mp4", "MP4"),
		new("type:anim", "Flash"),
		new("type:swf", "Flash (SWF)"),
		new("rating:safe", "Safe"),
		new("rating:questionable", "Questionable"),
		new("rating:explicit", "Explicit"),
		new("rating:s", "Safe"),
		new("rating:q", "Questionable"),
		new("rating:e", "Explicit"),
	];

	private static readonly Entry[] RuleEntries = [
		new("rating:safe", "Safe"),
		new("rating:questionable", "Questionable"),
		new("rating:explicit", "Explicit"),
		new("rating:s", "Safe"),
		new("rating:q", "Questionable"),
		new("rating:e", "Explicit"),
		new("type:jpg", "JPEG"),
		new("type:png", "PNG"),
		new("type:gif", "GIF"),
		new("type:webp", "WebP"),
		new("type:webm", "WebM"),
		new("type:mp4", "MP4"),
		new("type:anim", "Flash"),
		new("type:swf", "Flash (SWF)"),
		new("score:>=", "Minimum score"),
		new("score:<=", "Maximum score"),
		new("favcount:>=", "Minimum favorites"),
		new("user:", "Uploader name"),
		new("status:pending", "Pending posts"),
		new("status:flagged", "Flagged posts"),
		new("status:active", "Active posts"),
		new("pool:any", "In any pool"),
		new("pool:none", "Not in a pool"),
		new("parent:any", "Has parent post"),
		new("parent:none", "No parent post"),
		new("duration:>=", "Video duration (sec)"),
		new("filesize:>=", "File size (e.g. 5mb)"),
		new("width:>=", "Minimum width"),
		new("height:>=", "Minimum height"),
		new("tagcount:>=", "Minimum tag count"),
	];

	public static E621AutoComplete[] Match(string? word) => MatchEntries(Entries, word);

	public static E621AutoComplete[] MatchForRules(string? word) => MatchEntries(RuleEntries, word);

	private static E621AutoComplete[] MatchEntries(Entry[] source, string? word) {
		if (string.IsNullOrWhiteSpace(word)) {
			return [];
		}

		string text = word.Trim();
		bool negated = text.StartsWith('-');
		string query = (negated ? text[1..] : text).ToLowerInvariant();
		if (query.Length < 2 && !query.Contains(':')) {
			return [];
		}

		List<E621AutoComplete> matches = [];
		foreach (Entry entry in source) {
			int colon = entry.Name.IndexOf(':');
			string value = colon >= 0 ? entry.Name[(colon + 1)..] : entry.Name;
			bool prefixMatch = entry.Name.StartsWith(query, StringComparison.Ordinal);
			bool valueMatch = value.Length > 0 && value.StartsWith(query, StringComparison.Ordinal);
			if (!prefixMatch && !valueMatch) {
				continue;
			}

			matches.Add(new E621AutoComplete {
				Name = negated ? "-" + entry.Name : entry.Name,
				AntecedentName = entry.Hint,
				Category = (int)E621TagCategory.Meta,
				PostCount = -1,
			});
		}
		return [.. matches];
	}
}
