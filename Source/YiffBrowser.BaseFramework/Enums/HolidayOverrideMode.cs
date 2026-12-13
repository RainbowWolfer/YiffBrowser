using System.ComponentModel;

namespace YiffBrowser.BaseFramework.Enums;

public enum HolidayOverrideMode {
	[Description("Auto (real date)")] Auto = 0,
	[Description("e621 Day (June 21)")] E621Day = 1,
	[Description("Account Anniversary")] AccountAnniversary = 2,
	[Description("New Year (Jan 1)")] NewYear = 3,
	[Description("Halloween (Oct 31)")] Halloween = 4,
	[Description("Christmas (Dec 24–25)")] Christmas = 5,
	[Description("Disabled")] Disabled = 6,
}
