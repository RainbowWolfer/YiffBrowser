using System.Windows;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;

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

	[Fact]
	public void FitWidthLayout_AlignsTallComicToTop_AndCentersShortLandscape() {
		// Tall comic page (1000x3000) in 800x600 viewport -> scale 0.8 -> 800x2400 pinned at top=0.
		(double tallScale, Thickness tallMargin) = ImageViewer.ComputeFitWidthLayout(1000, 3000, new Size(800, 600), alignTop: true);
		Assert.Equal(0.8, tallScale, precision: 6);
		Assert.Equal(0, tallMargin.Left, precision: 4);
		Assert.Equal(0, tallMargin.Top, precision: 4);

		// Wide landscape (2000x800) in 800x600 viewport -> scale 0.4 -> 800x320 vertically centered at top=140.
		(double wideScale, Thickness wideMargin) = ImageViewer.ComputeFitWidthLayout(2000, 800, new Size(800, 600), alignTop: true);
		Assert.Equal(0.4, wideScale, precision: 6);
		Assert.Equal(0, wideMargin.Left, precision: 4);
		Assert.Equal(140, wideMargin.Top, precision: 4);
	}

	[Fact]
	public void FitWidth_Resize_KeepsWidthFitAndTopOrScrollAnchor() {
		// Tall comic 1000x3000 fitted to width in 800x600 (scale=0.8, 800x2400) pinned at top=0.
		(double scaleTop, Thickness marginTop) = ImageViewer.ComputeResizedViewport(
			1000, 3000, new Size(800, 600), new Size(1000, 700), 0.8, new Thickness(0, 0, 0, 0), ImageFitMode.FitWidth);
		Assert.Equal(1.0, scaleTop, precision: 6);
		Assert.Equal(0, marginTop.Left, precision: 4);
		Assert.Equal(0, marginTop.Top, precision: 4);

		// Scrolled halfway down (normY = 0.5 -> top = 300 - 1200 = -900) in 800x600, then resized to 1000x700.
		(double scaleMid, Thickness marginMid) = ImageViewer.ComputeResizedViewport(
			1000, 3000, new Size(800, 600), new Size(1000, 700), 0.8, new Thickness(0, -900, 0, 0), ImageFitMode.FitWidth);
		Assert.Equal(1.0, scaleMid, precision: 6);
		double actualNormY = ((700.0 / 2.0) - marginMid.Top) / (3000.0 * scaleMid);
		Assert.Equal(0.5, actualNormY, precision: 5);
	}

	[Fact]
	public void PostDetailLayoutState_Clone_PreservesImageFitMode() {
		PostDetailLayoutState original = new() {
			ImageFitMode = ImageFitMode.FitWidth,
			SlideshowIntervalSeconds = 8,
		};
		PostDetailLayoutState clone = original.Clone();
		Assert.Equal(ImageFitMode.FitWidth, clone.ImageFitMode);
		Assert.Equal(8, clone.SlideshowIntervalSeconds);
	}
}
