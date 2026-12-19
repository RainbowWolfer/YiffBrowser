using RW.Icons;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Helpers;

internal static class InternalHelper {
	public static Color GetRatingColor(this E621Rating rating) {
		//bool isDark = YiffApp.IsDarkTheme();
		bool isDark = false;
		return rating switch {
			E621Rating.Safe => (isDark ? "#008000" : "#36973E").HexToColor(),
			E621Rating.Questionable => (isDark ? "#FFFF00" : "#EFC50C").HexToColor(),
			E621Rating.Explicit => (isDark ? "#FF0000" : "#C92A2D").HexToColor(),
			_ => (isDark ? "#FFF" : "#000").HexToColor(),
		};
	}

	public static IconNameEnum GetRatingIcon(this E621Rating rating) => rating switch {
		E621Rating.Safe => IconNameEnum.CheckmarkCircle_Regular,
		E621Rating.Questionable => IconNameEnum.QuestionCircle_Regular,
		E621Rating.Explicit => IconNameEnum.Warning_Regular,
		_ => IconNameEnum.Dismiss_Regular,
	};

}
