using RW.Common.WPF.Controls;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Helpers;

public static class ClippingBorderSync {
	private static int registered;

	public static void EnsureRegistered() {
		if (Interlocked.Exchange(ref registered, 1) != 0) {
			return;
		}

		EventManager.RegisterClassHandler(
			typeof(ClippingBorder),
			FrameworkElement.SizeChangedEvent,
			new SizeChangedEventHandler(OnClippingBorderSizeChanged)
		);
	}

	public static void SyncChildClip(ClippingBorder clippingBorder) {
		if (clippingBorder.Child is UIElement child && child.Clip is RectangleGeometry rectClip) {
			double radius = Math.Max(0.0, clippingBorder.CornerRadius.TopLeft - (clippingBorder.BorderThickness.Left * 0.5));
			rectClip.RadiusX = radius;
			rectClip.RadiusY = radius;
			rectClip.Rect = new Rect(child.RenderSize);
			child.Clip = null;
			child.Clip = rectClip;
		}
		clippingBorder.InvalidateVisual();
	}

	private static void OnClippingBorderSizeChanged(object sender, SizeChangedEventArgs e) {
		if (sender is ClippingBorder clippingBorder) {
			SyncChildClip(clippingBorder);
		}
	}
}
