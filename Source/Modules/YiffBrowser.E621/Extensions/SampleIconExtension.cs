using RW.Icons;
using System.Windows.Markup;

namespace YiffBrowser.E621.Extensions;

public class SampleIconExtension : MarkupExtension {
	private static int next;

	private static readonly IconNameEnum[] Icons = [
		IconNameEnum.Search,
		IconNameEnum.Bookmark,
		IconNameEnum.ArrowDownload,
		IconNameEnum.ChevronDown,
		IconNameEnum.ChevronUp,
		IconNameEnum.Dismiss,
		IconNameEnum.Toolbox,
		IconNameEnum.Settings,
		IconNameEnum.BookmarkMultiple,
		IconNameEnum.SelectAllOn,
		IconNameEnum.Delete,
		IconNameEnum.FolderAdd,
	];

	public override object ProvideValue(IServiceProvider serviceProvider) {
		int index = Interlocked.Increment(ref next);
		return Icons[index % Icons.Length];
	}
}
