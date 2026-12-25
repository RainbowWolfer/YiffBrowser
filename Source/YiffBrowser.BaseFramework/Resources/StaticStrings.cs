using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Resources;

public static class StaticStrings {
	public static string FileFilter_JsonFile => LocalizationService.Instance.GetString(LocKeys.Common_JsonFileFilter);
	public static string FileFilter_ZipFile => LocalizationService.Instance.GetString(LocKeys.Common_ZipFileFilter);
	public static string FileFilter_ImageFile => LocalizationService.Instance.GetString(LocKeys.Common_ImageFileFilter);
	public static string FileFilter_AllFile => LocalizationService.Instance.GetString(LocKeys.Common_AllFileFilter);
}
