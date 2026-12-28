using System.ComponentModel;

namespace YiffBrowser.BaseFramework.Enums;

public enum DetailPrefetchMode {
	[Description("Off")] Off = 0,
	[Description("Images & GIFs only")] ImagesOnly = 1,
	[Description("Images, GIFs & videos")] ImagesAndVideos = 2,
}
