using Newtonsoft.Json;

namespace YiffBrowser.BaseFramework.Services;

[JsonObject]
public class ModuleTagListsState {
	public string Module { get; set; } = string.Empty;

	public List<TagBlockGroupState> BlockGroups { get; set; } = [];

	public List<HighlightGroupState> HighlightGroups { get; set; } = [];

	public List<TagBookmarkNodeState> BookmarkRoots { get; set; } = [];

	/// <summary>
	/// The account blacklist was edited locally and has not been pushed yet. While set for the same
	/// <see cref="SyncedUser"/>, startup/login preserves the local rules instead of overwriting them
	/// with the server copy until the user explicitly pushes or pulls.
	/// </summary>
	public bool AccountPendingUpload { get; set; }

	/// <summary>Same as <see cref="AccountPendingUpload"/> for followed tags.</summary>
	public bool FollowPendingUpload { get; set; }

	/// <summary>Account the synced groups belong to. Pending edits never leak into another account.</summary>
	public string? SyncedUser { get; set; }
}

[JsonObject]
public class TagBlockGroupState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = "Default";
	public bool IsEnabled { get; set; } = true;
	public bool IsAccount { get; set; }
	public List<string> Rules { get; set; } = [];
}

[JsonObject]
public class HighlightGroupState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = "Default";
	public bool IsEnabled { get; set; } = true;
	public bool IsFollow { get; set; }
	public List<HighlightRuleState> Rules { get; set; } = [];
}

[JsonObject]
public class HighlightRuleState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	public List<string> Tags { get; set; } = [];
	public string Color { get; set; } = "#FF9800";
	public string Glyph { get; set; } = "\uE753";
}

[JsonObject]
public class TagBookmarkNodeState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	/// <summary>Null means folder; non-null means a saved tag query.</summary>
	public string[]? Tags { get; set; }
	public string Notes { get; set; } = string.Empty;
	public List<TagBookmarkNodeState> Children { get; set; } = [];
}
