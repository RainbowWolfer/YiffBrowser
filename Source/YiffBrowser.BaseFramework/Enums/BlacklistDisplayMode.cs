using System.ComponentModel;

namespace YiffBrowser.BaseFramework.Enums;

public enum BlacklistDisplayMode {
	[Description("Hide posts")]
	Hide = 0,

	[Description("Black overlay")]
	Overlay = 1,

	[Description("Blur")]
	Blur = 2,
}
