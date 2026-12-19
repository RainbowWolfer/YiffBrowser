using RW.Icons;
using System.Windows.Markup;

namespace YiffBrowser.E621.Extensions;

public class SampleIconExtension : MarkupExtension {
	private static int next;

	private static readonly IconNameEnum[] Icons = [
		IconNameEnum.Search_Regular,
		IconNameEnum.Bookmark_Regular,
		IconNameEnum.ArrowDownload_Regular,
		IconNameEnum.ChevronDown_Regular,
		IconNameEnum.ChevronUp_Regular,
		IconNameEnum.Dismiss_Regular,
		IconNameEnum.Toolbox_Regular,
		IconNameEnum.Settings_Regular,
		IconNameEnum.BookmarkMultiple_Regular,
		IconNameEnum.SelectAllOn_Regular,
		IconNameEnum.Delete_Regular,
		IconNameEnum.FolderAdd_Regular,
	];

	public override object ProvideValue(IServiceProvider serviceProvider) {
		int index = Interlocked.Increment(ref next);
		return Icons[index % Icons.Length];
	}
}
