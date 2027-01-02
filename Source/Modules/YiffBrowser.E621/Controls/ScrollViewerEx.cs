using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using YiffBrowser.BaseFramework.Extensions;

namespace YiffBrowser.E621.Controls;

internal class ScrollViewerEx : ScrollViewer {
	public void StopScrollAnimations() {
		double currentV = VerticalOffset;
		BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
		SetCurrentValue(ScrollViewerBehavior.VerticalOffsetProperty, currentV);

		double currentH = HorizontalOffset;
		BeginAnimation(ScrollViewerBehavior.HorizontalOffsetProperty, null);
		SetCurrentValue(ScrollViewerBehavior.HorizontalOffsetProperty, currentH);
	}

	public void ScrollToElement(FrameworkElement element, double margin, Dock dock) {
		if (element == null || !IsVisible || !element.IsVisible || !element.IsDescendantOf(this)) {
			return;
		}

		StopScrollAnimations();

		GeneralTransform transform = element.TransformToVisual(this);
		Rect elementRect = new(transform.Transform(new Point(0, 0)), new Size(element.ActualWidth, element.ActualHeight));

		if (dock is Dock.Top or Dock.Bottom) {
			double targetOffset = HorizontalOffset;
			if (elementRect.Right + margin > ViewportWidth) {
				targetOffset += elementRect.Right + margin - ViewportWidth;
			} else if (elementRect.Left - margin < 0) {
				targetOffset += elementRect.Left - margin;
			} else {
				return;
			}

			AnimateScrollHorizontal(targetOffset);
		} else {
			double targetOffset = VerticalOffset;
			if (elementRect.Bottom + margin > ViewportHeight) {
				targetOffset += elementRect.Bottom + margin - ViewportHeight;
			} else if (elementRect.Top - margin < 0) {
				targetOffset += elementRect.Top - margin;
			} else {
				return;
			}

			AnimateScrollVertical(targetOffset);
		}
	}

	private void AnimateScrollHorizontal(double targetOffset) {
		DoubleAnimation animation = new() {
			To = targetOffset,
			Duration = TimeSpan.FromMilliseconds(200),
			EasingFunction = new ExponentialEase {
				EasingMode = EasingMode.EaseOut,
				Exponent = 10,
			}
		};

		BeginAnimation(ScrollViewerBehavior.HorizontalOffsetProperty, animation);
	}

	private void AnimateScrollVertical(double targetOffset) {
		DoubleAnimation animation = new() {
			To = targetOffset,
			Duration = TimeSpan.FromMilliseconds(200),
			EasingFunction = new ExponentialEase {
				EasingMode = EasingMode.EaseOut,
				Exponent = 10,
			}
		};

		BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, animation);
	}
}
