using Newtonsoft.Json;

namespace YiffBrowser.E621.Models.E621;

public class E621Note {
	[JsonProperty("id")]
	public int Id { get; set; }

	[JsonProperty("created_at")]
	public DateTime CreatedAt { get; set; }

	[JsonProperty("updated_at")]
	public DateTime UpdatedAt { get; set; }

	[JsonProperty("creator_id")]
	public int CreatorId { get; set; }

	[JsonProperty("x")]
	public int X { get; set; }

	[JsonProperty("y")]
	public int Y { get; set; }

	[JsonProperty("width")]
	public int Width { get; set; }

	[JsonProperty("height")]
	public int Height { get; set; }

	[JsonProperty("body")]
	public string? Body { get; set; }

	[JsonProperty("version")]
	public int Version { get; set; }

	[JsonProperty("is_active")]
	public bool IsActive { get; set; }

	[JsonProperty("post_id")]
	public int PostId { get; set; }

	[JsonProperty("creator_name")]
	public string? CreatorName { get; set; }
}
