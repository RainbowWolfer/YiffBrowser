using RW.Icons;
using System.Globalization;

namespace YiffBrowser.BaseFramework.Helpers;

public static class FluentGlyphMap {
	private static readonly Dictionary<string, IconNameEnum> ByGlyph = new(StringComparer.OrdinalIgnoreCase) {
		["E121"] = IconNameEnum.Clock,
		["E12B"] = IconNameEnum.Globe,
		["E152"] = IconNameEnum.CheckboxChecked,
		["E163"] = IconNameEnum.CalendarLtr,
		["E16F"] = IconNameEnum.Copy,
		["E19F"] = IconNameEnum.Pin,
		["E2AF"] = IconNameEnum.Folder,
		["E70A"] = IconNameEnum.Copy,
		["E70D"] = IconNameEnum.ChevronDown,
		["E70E"] = IconNameEnum.ChevronUp,
		["E70F"] = IconNameEnum.Edit,
		["E710"] = IconNameEnum.Add,
		["E711"] = IconNameEnum.Dismiss,
		["E713"] = IconNameEnum.Settings,
		["E714"] = IconNameEnum.Video,
		["E715"] = IconNameEnum.Mail,
		["E71B"] = IconNameEnum.Link,
		["E71C"] = IconNameEnum.Block,
		["E71E"] = IconNameEnum.ZoomIn,
		["E721"] = IconNameEnum.Search,
		["E723"] = IconNameEnum.Attach,
		["E728"] = IconNameEnum.FavoriteList,
		["E72A"] = IconNameEnum.ArrowRight,
		["E72B"] = IconNameEnum.ArrowLeft,
		["E72C"] = IconNameEnum.ArrowClockwise,
		["E734"] = IconNameEnum.Star,
		["E73E"] = IconNameEnum.Checkmark,
		["E740"] = IconNameEnum.FullScreenMaximize,
		["E74A"] = IconNameEnum.ArrowUp,
		["E74B"] = IconNameEnum.ArrowDown,
		["E74D"] = IconNameEnum.Delete,
		["E74E"] = IconNameEnum.Save,
		["E74F"] = IconNameEnum.SpeakerMute,
		["E753"] = IconNameEnum.Cloud,
		["E75A"] = IconNameEnum.PanelLeft,
		["E762"] = IconNameEnum.SelectAllOn,
		["E767"] = IconNameEnum.Speaker2,
		["E768"] = IconNameEnum.Play,
		["E769"] = IconNameEnum.Pause,
		["E76B"] = IconNameEnum.ChevronLeft,
		["E76C"] = IconNameEnum.ChevronRight,
		["E774"] = IconNameEnum.Globe,
		["E777"] = IconNameEnum.ArrowSync,
		["E77B"] = IconNameEnum.Person,
		["E7A7"] = IconNameEnum.ArrowUndo,
		["E7B3"] = IconNameEnum.EyeOpen,
		["E7BA"] = IconNameEnum.Warning,
		["E7C1"] = IconNameEnum.Flag,
		["E814"] = IconNameEnum.Warning,
		["E81C"] = IconNameEnum.History,
		["E823"] = IconNameEnum.History,
		["E838"] = IconNameEnum.FolderOpen,
		["E878"] = IconNameEnum.CaretSolidUp,
		["E894"] = IconNameEnum.Dismiss,
		["E896"] = IconNameEnum.ArrowDownload,
		["E897"] = IconNameEnum.QuestionCircle,
		["E898"] = IconNameEnum.ArrowUpload,
		["E89F"] = IconNameEnum.PanelLeft,
		["E8A0"] = IconNameEnum.PanelRight,
		["E8A5"] = IconNameEnum.Bookmark,
		["E8A7"] = IconNameEnum.Open,
		["E8B3"] = IconNameEnum.SelectAllOn,
		["E8B7"] = IconNameEnum.Folder,
		["E8BB"] = IconNameEnum.Dismiss,
		["E8C4"] = IconNameEnum.MoreHorizontal,
		["E8C7"] = IconNameEnum.Copy,
		["E8C8"] = IconNameEnum.Copy,
		["E8CE"] = IconNameEnum.TextFont,
		["E8D4"] = IconNameEnum.Person,
		["E8E6"] = IconNameEnum.SelectAllOff,
		["E8EA"] = IconNameEnum.Comment,
		["E8F1"] = IconNameEnum.Tag,
		["E8F4"] = IconNameEnum.FolderAdd,
		["E8FB"] = IconNameEnum.Checkmark,
		["E90A"] = IconNameEnum.Comment,
		["E90E"] = IconNameEnum.PanelLeft,
		["E912"] = IconNameEnum.Manage,
		["E91B"] = IconNameEnum.Image,
		["E945"] = IconNameEnum.FlashOn,
		["E946"] = IconNameEnum.Info,
		["E948"] = IconNameEnum.AddCircle,
		["E949"] = IconNameEnum.SubtractCircle,
		["E96F"] = IconNameEnum.ChevronLeft,
		["E970"] = IconNameEnum.ChevronRight,
		["E97A"] = IconNameEnum.ArrowUndo,
		["E97C"] = IconNameEnum.MoreHorizontal,
		["E993"] = IconNameEnum.Speaker2,
		["E994"] = IconNameEnum.Speaker1,
		["E995"] = IconNameEnum.Speaker2,
		["E9A6"] = IconNameEnum.FullScreenMaximize,
		["E9CE"] = IconNameEnum.QuestionCircle,
		["E9E9"] = IconNameEnum.DataBarVertical,
		["E9F5"] = IconNameEnum.Highlight,
		["EA39"] = IconNameEnum.ErrorCircle,
		["EA62"] = IconNameEnum.ArrowRight,
		["EA80"] = IconNameEnum.Lightbulb,
		["EA85"] = IconNameEnum.SpeakerOff,
		["EA8C"] = IconNameEnum.PersonFilled,
		["EB51"] = IconNameEnum.Heart,
		["EB52"] = IconNameEnum.HeartFilled,
		["EB9F"] = IconNameEnum.Image,
		["EBC3"] = IconNameEnum.Cloud,
		["ECC8"] = IconNameEnum.TabAdd,
		["EDDB"] = IconNameEnum.CaretUp,
		["EDDC"] = IconNameEnum.CaretDown,
		["EE93"] = IconNameEnum.DateTime,
		["EF1F"] = IconNameEnum.SelectAllOff,
		["EF3B"] = IconNameEnum.ArrowClockwise,
		["F08C"] = IconNameEnum.BlueLight,
		["F157"] = IconNameEnum.Dismiss,
		["F3B1"] = IconNameEnum.SignOut,
		["F439"] = IconNameEnum.Password,
		["F4A9"] = IconNameEnum.Gif,
		["F577"] = IconNameEnum.EyeOpen,
		["F58A"] = IconNameEnum.PanelRightExpand,
		["F58C"] = IconNameEnum.PanelRightContract,
		["F5A1"] = IconNameEnum.Previous,
		["F5A4"] = IconNameEnum.Next,
		["F78C"] = IconNameEnum.CheckmarkCircle,
	};

	public static IconNameEnum FromGlyph(string? glyph) {
		if (string.IsNullOrWhiteSpace(glyph)) {
			return IconNameEnum.Empty;
		}

		if (Enum.TryParse<IconNameEnum>(glyph, ignoreCase: true, out IconNameEnum named) && named != IconNameEnum.Empty) {
			return named;
		}

		string hex = Normalize(glyph);
		if (hex.Length > 0 && ByGlyph.TryGetValue(hex, out IconNameEnum icon)) {
			return icon;
		}

		return IconNameEnum.Empty;
	}

	private static string Normalize(string glyph) {
		string text = glyph.Trim();
		if (text.StartsWith("&#x", StringComparison.OrdinalIgnoreCase) && text.EndsWith(';')) {
			text = text[3..^1];
		}

		if (text.StartsWith("\\u", StringComparison.OrdinalIgnoreCase) || text.StartsWith("\\U", StringComparison.OrdinalIgnoreCase)) {
			text = text[2..];
		}

		if (text.StartsWith("U+", StringComparison.OrdinalIgnoreCase)) {
			text = text[2..];
		}

		if (text.Length == 1) {
			return ((int)text[0]).ToString("X", CultureInfo.InvariantCulture);
		}

		return text.Trim().ToUpperInvariant();
	}
}
