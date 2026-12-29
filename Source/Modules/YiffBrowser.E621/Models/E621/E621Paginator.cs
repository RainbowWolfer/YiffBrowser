namespace YiffBrowser.E621.Models.E621;

public class E621Paginator {
	public int MaxPage { get; set; }
	/// <summary>Total pages without e621's 750 numbered-page cap, reachable sequentially via ID cursors (<c>page=b&lt;id&gt;</c> / <c>page=a&lt;id&gt;</c>).</summary>
	public int UncappedMaxPage { get; set; }
	/// <summary>True when the count API succeeded and returned an authoritative total (including 0).</summary>
	public bool IsKnown { get; set; }
	public int TotalCount { get; set; }
}
