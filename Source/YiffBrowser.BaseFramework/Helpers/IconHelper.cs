using RW.Icons;
using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Helpers;

public static class IconHelper {
	public static void EnsureLoaded() {
		try {
			IconLibrary.EnsureLoaded();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	public static Image ToContextMenuIcon(this ImageSource imageSource) {
		return new Image() {
			Source = imageSource,
			Height = 16,
			Width = 16,
		};
	}

	public static ImageSource? ToIcon(this object? obj) {
		return obj switch {
			null => null,
			IconNameEnum iconNameEnum => iconNameEnum.GetImageSource(),
			ImageSource imageSource => imageSource,
			_ => null,
		};
	}

	public static Image ToImage(this ImageSource imageSource) {
		return new Image() {
			Source = imageSource,
		};
	}
}
