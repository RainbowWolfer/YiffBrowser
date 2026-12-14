using System.Windows;
using Xunit;
using YiffBrowser.BaseFramework.Controls;

namespace YiffBrowser.E621.Tests;

public class ImageViewerResizeTests {
	[Fact]
	public void Fitted_Image_Refits_And_Centers_When_Viewport_Shrinks() {
		// 2000x1000 image initially fitted into a 1600x900 maximized viewport (fit = 0.8 -> 1600x800, centered top=50).
		Size oldViewport = new(1600, 900);
		double oldFit = 0.8;
		Thickness oldMargin = new(0, 50, 0, 0);

		// Shrink window to 800x600 (new fit = 0.4 -> 800x400, centered top=100).
		Size newViewport = new(800, 600);
		(double scale, Thickness margin) = ImageViewer.ComputeResizedViewport(
			2000, 1000, oldViewport, newViewport, oldFit, oldMargin);

		Assert.Equal(0.4, scale, precision: 6);
		Assert.Equal(0, margin.Left, precision: 4);
		Assert.Equal(100, margin.Top, precision: 4);
	}

	[Fact]
	public void Fitted_Image_Refits_And_Centers_When_Viewport_Expands() {
		// 1000x1500 portrait image initially fitted into 600x600 (fit = 0.4 -> 400x600, centered left=100).
		Size oldViewport = new(600, 600);
		double oldFit = 0.4;
		Thickness oldMargin = new(100, 0, 0, 0);

		// Expand to 1500x900 (new fit = 0.6 -> 600x900, centered left=450).
		Size newViewport = new(1500, 900);
		(double scale, Thickness margin) = ImageViewer.ComputeResizedViewport(
			1000, 1500, oldViewport, newViewport, oldFit, oldMargin);

		Assert.Equal(0.6, scale, precision: 6);
		Assert.Equal(450, margin.Left, precision: 4);
		Assert.Equal(0, margin.Top, precision: 4);
	}

	[Fact]
	public void Zoomed_Image_Preserves_Relative_Fit_Scale_And_Viewport_Center_Point() {
		// 2000x1000 image in 1000x600 viewport -> oldFit = 0.5.
		// User zoomed to 2.5x fit (scale = 1.25 -> displayed 2500x1250), centered on image normalized point (0.3, 0.7).
		Size oldViewport = new(1000, 600);
		double oldScale = 1.25;
		double oldW = 2000 * oldScale;
		double oldH = 1000 * oldScale;
		Thickness oldMargin = new(
			(oldViewport.Width / 2) - (0.3 * oldW),
			(oldViewport.Height / 2) - (0.7 * oldH),
			0, 0);

		// Resize viewport to 1400x800 -> newFit = 0.7 -> expected scale = 0.7 * 2.5 = 1.75 (displayed 3500x1750).
		Size newViewport = new(1400, 800);
		(double scale, Thickness margin) = ImageViewer.ComputeResizedViewport(
			2000, 1000, oldViewport, newViewport, oldScale, oldMargin);

		Assert.Equal(1.75, scale, precision: 6);
		double newW = 2000 * scale;
		double newH = 1000 * scale;
		double actualNormX = ((newViewport.Width / 2) - margin.Left) / newW;
		double actualNormY = ((newViewport.Height / 2) - margin.Top) / newH;
		Assert.Equal(0.3, actualNormX, precision: 5);
		Assert.Equal(0.7, actualNormY, precision: 5);
	}

	[Fact]
	public void Zoomed_Image_Clamps_Margin_When_Anchored_Near_Edge_On_Resize() {
		// 2000x1000 image in 1000x600 viewport (oldFit = 0.5), zoomed 2x (scale = 1.0 -> 2000x1000),
		// panned all the way to the top-left corner (margin = 0, 0).
		Size oldViewport = new(1000, 600);
		double oldScale = 1.0;
		Thickness oldMargin = new(0, 0, 0, 0);

		// Shrink viewport to 800x400 (newFit = 0.4, relativeScale = 2.0 -> newScale = 0.8 -> 1600x800).
		Size newViewport = new(800, 400);
		(double scale, Thickness margin) = ImageViewer.ComputeResizedViewport(
			2000, 1000, oldViewport, newViewport, oldScale, oldMargin);

		Assert.Equal(0.8, scale, precision: 6);
		Assert.InRange(margin.Left, newViewport.Width - (2000 * scale), 0);
		Assert.InRange(margin.Top, newViewport.Height - (1000 * scale), 0);
	}

	[Fact]
	public void Continuous_Fit_Resize_RoundTrip_Has_Zero_Drift() {
		Size start = new(1600, 900);
		double scale = 0.8;
		Thickness margin = new(0, 50, 0, 0);

		Size current = start;
		Size[] steps = [new(1200, 700), new(900, 500), new(640, 480), new(1024, 600), start];
		foreach (Size next in steps) {
			(scale, margin) = ImageViewer.ComputeResizedViewport(2000, 1000, current, next, scale, margin);
			current = next;
		}

		Assert.Equal(0.8, scale, precision: 6);
		Assert.Equal(0, margin.Left, precision: 4);
		Assert.Equal(50, margin.Top, precision: 4);
	}
}
