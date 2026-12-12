using Newtonsoft.Json;
using RW.Common.Helpers;

namespace YiffBrowser.E621.Models.E621;

public class E621PostSet {

	[JsonProperty("id")]
	public int ID { get; set; }

	[JsonProperty("name")]
	public string? Name { get; set; }

	[JsonProperty("shortname")]
	public string? ShortName { get; set; }

	[JsonProperty("description")]
	public string? Description { get; set; }

	[JsonProperty("is_public")]
	public bool IsPublic { get; set; }

	[JsonProperty("creator_id")]
	public int CreatorId { get; set; }

	[JsonProperty("creator_name")]
	public string? CreatorName { get; set; }

	[JsonProperty("post_ids")]
	public List<int>? PostIds { get; set; }

	[JsonProperty("post_count")]
	public int PostCount { get; set; }

	[JsonProperty("created_at")]
	public DateTime CreatedAt { get; set; }

	[JsonProperty("updated_at")]
	public DateTime UpdatedAt { get; set; }

	[JsonIgnore]
	public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"#{ID}" : Name.Replace('_', ' ');

	[JsonIgnore]
	public string SetTag => ShortName.IsNotBlank() ? $"set:{ShortName}" : $"set:{ID}";
}
