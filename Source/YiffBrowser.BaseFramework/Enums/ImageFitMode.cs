using System.ComponentModel;

namespace YiffBrowser.BaseFramework.Enums;

public enum ImageFitMode {
	[Description("Fit to window")] FitWindow = 0,
	[Description("Fit width (top)")] FitWidth = 1,
	[Description("Actual size (100%)")] ActualSize = 2,
}
