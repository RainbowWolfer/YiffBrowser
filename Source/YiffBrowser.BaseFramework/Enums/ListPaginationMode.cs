using System.ComponentModel;

namespace YiffBrowser.BaseFramework.Enums;

public enum ListPaginationMode {
	[Description("Paginator")]
	Paginator = 0,

	[Description("Infinite scroll")]
	InfiniteScroll = 1,
}
