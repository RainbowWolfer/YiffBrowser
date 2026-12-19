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

	public static IconView ToContextMenuIcon(this IconNameEnum icon) => new() {
		Icon = icon,
		FontSize = 16.0,
	};

	public static Image ToContextMenuIcon(this ImageSource imageSource) => new() {
		Source = imageSource,
		Height = 16,
		Width = 16,
	};

	public static ImageSource? ToIcon(this object? obj) => obj switch {
		null => null,
		IconNameEnum iconNameEnum => iconNameEnum.GetImageSource(),
		ImageSource imageSource => imageSource,
		_ => null,
	};

	public static Image ToImage(this ImageSource imageSource) => new() {
		Source = imageSource,
	};
}
