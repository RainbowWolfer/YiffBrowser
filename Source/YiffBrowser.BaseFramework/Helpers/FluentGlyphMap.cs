using RW.Icons;
using System.Globalization;

namespace YiffBrowser.BaseFramework.Helpers;

public static class FluentGlyphMap {
	private static readonly Dictionary<string, IconNameEnum> ByGlyph = new(StringComparer.OrdinalIgnoreCase) {
		["E121"] = IconNameEnum.Clock_Regular,
		["E12B"] = IconNameEnum.Globe_Regular,
		["E152"] = IconNameEnum.CheckboxChecked_Regular,
		["E163"] = IconNameEnum.CalendarLtr_Regular,
		["E16F"] = IconNameEnum.Copy_Regular,
		["E19F"] = IconNameEnum.Pin_Regular,
		["E2AF"] = IconNameEnum.Folder_Regular,
		["E70A"] = IconNameEnum.Copy_Regular,
		["E70D"] = IconNameEnum.ChevronDown_Regular,
		["E70E"] = IconNameEnum.ChevronUp_Regular,
		["E70F"] = IconNameEnum.Edit_Regular,
		["E710"] = IconNameEnum.Add_Regular,
		["E711"] = IconNameEnum.Dismiss_Regular,
		["E713"] = IconNameEnum.Settings_Regular,
		["E714"] = IconNameEnum.Video_Regular,
		["E715"] = IconNameEnum.Mail_Regular,
		["E71B"] = IconNameEnum.Link_Regular,
		["E71C"] = IconNameEnum.Block,
		["E71E"] = IconNameEnum.ZoomIn_Regular,
		["E721"] = IconNameEnum.Search_Regular,
		["E723"] = IconNameEnum.Attach_Regular,
		["E728"] = IconNameEnum.FavoriteList,
		["E72A"] = IconNameEnum.ArrowRight_Regular,
		["E72B"] = IconNameEnum.ArrowLeft_Regular,
		["E72C"] = IconNameEnum.ArrowClockwise_Regular,
		["E734"] = IconNameEnum.Star_Regular,
		["E73E"] = IconNameEnum.Checkmark_Regular,
		["E740"] = IconNameEnum.FullScreenMaximize_Regular,
		["E74A"] = IconNameEnum.ArrowUp_Regular,
		["E74B"] = IconNameEnum.ArrowDown_Regular,
		["E74D"] = IconNameEnum.Delete_Regular,
		["E74E"] = IconNameEnum.Save_Regular,
		["E74F"] = IconNameEnum.SpeakerMute_Regular,
		["E753"] = IconNameEnum.Cloud_Regular,
		["E75A"] = IconNameEnum.PanelLeft_Regular,
		["E762"] = IconNameEnum.SelectAllOn_Regular,
		["E767"] = IconNameEnum.Speaker2_Regular,
		["E768"] = IconNameEnum.Play_Regular,
		["E769"] = IconNameEnum.Pause_Regular,
		["E76B"] = IconNameEnum.ChevronLeft_Regular,
		["E76C"] = IconNameEnum.ChevronRight_Regular,
		["E774"] = IconNameEnum.Globe_Regular,
		["E777"] = IconNameEnum.ArrowSync_Regular,
		["E77B"] = IconNameEnum.Person_Regular,
		["E7A7"] = IconNameEnum.ArrowUndo_Regular,
		["E7B3"] = IconNameEnum.EyeOpen,
		["E7BA"] = IconNameEnum.Warning_Regular,
		["E7C1"] = IconNameEnum.Flag_Regular,
		["E814"] = IconNameEnum.Warning_Regular,
		["E81C"] = IconNameEnum.History_Regular,
		["E823"] = IconNameEnum.History_Regular,
		["E838"] = IconNameEnum.FolderOpen_Regular,
		["E878"] = IconNameEnum.CaretSolidUp,
		["E894"] = IconNameEnum.Dismiss_Regular,
		["E896"] = IconNameEnum.ArrowDownload_Regular,
		["E897"] = IconNameEnum.QuestionCircle_Regular,
		["E898"] = IconNameEnum.ArrowUpload_Regular,
		["E89F"] = IconNameEnum.PanelLeft_Regular,
		["E8A0"] = IconNameEnum.PanelRight_Regular,
		["E8A5"] = IconNameEnum.Bookmark_Regular,
		["E8A7"] = IconNameEnum.Open_Regular,
		["E8B3"] = IconNameEnum.SelectAllOn_Regular,
		["E8B7"] = IconNameEnum.Folder_Regular,
		["E8BB"] = IconNameEnum.Dismiss_Regular,
		["E8C4"] = IconNameEnum.MoreHorizontal_Regular,
		["E8C7"] = IconNameEnum.Copy_Regular,
		["E8C8"] = IconNameEnum.Copy_Regular,
		["E8CE"] = IconNameEnum.TextFont_Regular,
		["E8D4"] = IconNameEnum.Person_Regular,
		["E8E6"] = IconNameEnum.SelectAllOff_Regular,
		["E8EA"] = IconNameEnum.Comment_Regular,
		["E8F1"] = IconNameEnum.Tag_Regular,
		["E8F4"] = IconNameEnum.FolderAdd_Regular,
		["E8FB"] = IconNameEnum.Checkmark_Regular,
		["E90A"] = IconNameEnum.Comment_Regular,
		["E90E"] = IconNameEnum.PanelLeft_Regular,
		["E912"] = IconNameEnum.Manage,
		["E91B"] = IconNameEnum.Image_Regular,
		["E945"] = IconNameEnum.FlashOn,
		["E946"] = IconNameEnum.Info_Regular,
		["E948"] = IconNameEnum.AddCircle_Regular,
		["E949"] = IconNameEnum.SubtractCircle_Regular,
		["E96F"] = IconNameEnum.ChevronLeft_Regular,
		["E970"] = IconNameEnum.ChevronRight_Regular,
		["E97A"] = IconNameEnum.ArrowUndo_Regular,
		["E97C"] = IconNameEnum.MoreHorizontal_Regular,
		["E993"] = IconNameEnum.Speaker2_Regular,
		["E994"] = IconNameEnum.Speaker1_Regular,
		["E995"] = IconNameEnum.Speaker2_Regular,
		["E9A6"] = IconNameEnum.FullScreenMaximize_Regular,
		["E9CE"] = IconNameEnum.QuestionCircle_Regular,
		["E9E9"] = IconNameEnum.DataBarVertical_Regular,
		["E9F5"] = IconNameEnum.Highlight_Regular,
		["EA39"] = IconNameEnum.ErrorCircle_Regular,
		["EA62"] = IconNameEnum.ArrowRight_Regular,
		["EA80"] = IconNameEnum.Lightbulb_Regular,
		["EA85"] = IconNameEnum.SpeakerOff_Regular,
		["EA8C"] = IconNameEnum.Person_Filled,
		["EB51"] = IconNameEnum.Heart_Regular,
		["EB52"] = IconNameEnum.Heart_Filled,
		["EB9F"] = IconNameEnum.Image_Regular,
		["EBC3"] = IconNameEnum.Cloud_Regular,
		["ECC8"] = IconNameEnum.TabAdd_Regular,
		["EDDB"] = IconNameEnum.CaretUp_Regular,
		["EDDC"] = IconNameEnum.CaretDown_Regular,
		["EE93"] = IconNameEnum.DateTime,
		["EF1F"] = IconNameEnum.SelectAllOff_Regular,
		["EF3B"] = IconNameEnum.ArrowClockwise_Regular,
		["F08C"] = IconNameEnum.BlueLight,
		["F157"] = IconNameEnum.Dismiss_Regular,
		["F3B1"] = IconNameEnum.SignOut_Regular,
		["F439"] = IconNameEnum.Password_Regular,
		["F4A9"] = IconNameEnum.Gif_Regular,
		["F577"] = IconNameEnum.EyeOpen,
		["F58A"] = IconNameEnum.PanelRightExpand_Regular,
		["F58C"] = IconNameEnum.PanelRightContract_Regular,
		["F5A1"] = IconNameEnum.Previous_Regular,
		["F5A4"] = IconNameEnum.Next_Regular,
		["F78C"] = IconNameEnum.CheckmarkCircle_Regular,
	};

	public static IconNameEnum FromGlyph(string? glyph) {
		if (string.IsNullOrWhiteSpace(glyph)) {
			return IconNameEnum.Empty;
		}

		string trimmed = glyph.Trim();
		if (string.Equals(trimmed, "PersonFilled", StringComparison.OrdinalIgnoreCase)) {
			return IconNameEnum.Person_Filled;
		}
		if (string.Equals(trimmed, "HeartFilled", StringComparison.OrdinalIgnoreCase)) {
			return IconNameEnum.Heart_Filled;
		}

		if (Enum.TryParse<IconNameEnum>(trimmed, ignoreCase: true, out IconNameEnum named) && named != IconNameEnum.Empty) {
			return named;
		}

		// Backward compatibility for v1.x suffixless Fluent enum names saved in existing AppProfile.json files.
		if (!trimmed.Contains('_') && Enum.TryParse<IconNameEnum>($"{trimmed}_Regular", ignoreCase: true, out IconNameEnum regularNamed) && regularNamed != IconNameEnum.Empty) {
			return regularNamed;
		}

		string hex = Normalize(trimmed);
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
