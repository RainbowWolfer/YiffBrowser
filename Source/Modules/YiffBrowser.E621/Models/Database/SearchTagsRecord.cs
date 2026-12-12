using YiffBrowser.BaseFramework.Database.Models;

namespace YiffBrowser.E621.Models.Database;

public class SearchTagsRecord : RecordBase {
	public required DateTime DateTime { get; set; }
	public required string[] Tags { get; set; }


	public static SearchTagsRecord Create(IEnumerable<string> tags) => new() {
		DateTime = DateTime.Now,
		Tags = [.. tags],
	};
}
