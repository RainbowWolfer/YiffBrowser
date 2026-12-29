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
			Thickness bt = clippingBorder.BorderThickness;
			double radius = Math.Max(0.0, clippingBorder.CornerRadius.TopLeft - (bt.Left * 0.5));
			Size outer = clippingBorder.RenderSize;
			double innerWidth = Math.Max(0.0, outer.Width - bt.Left - bt.Right);
			double innerHeight = Math.Max(0.0, outer.Height - bt.Top - bt.Bottom);
			Size childSize = child.RenderSize;
			rectClip.RadiusX = radius;
			rectClip.RadiusY = radius;
			rectClip.Rect = new Rect(0, 0, Math.Max(innerWidth, childSize.Width), Math.Max(innerHeight, childSize.Height));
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
