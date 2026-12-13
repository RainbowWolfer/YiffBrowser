namespace YiffBrowser.E621.Models.E621;

public class E621Paginator {
	public int MaxPage { get; set; }
	/// <summary>True when the count API succeeded and returned an authoritative total (including 0).</summary>
	public bool IsKnown { get; set; }
	public int TotalCount { get; set; }
}
