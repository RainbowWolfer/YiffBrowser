using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using XamlAnimatedGif;
using YiffBrowser.BaseFramework.Enums;

namespace YiffBrowser.BaseFramework.Extensions;

public static class ImageExtension {

	private static readonly ConditionalWeakTable<ScrollViewer, List<WeakReference<Image>>> TrackedImages = [];

	/// <summary>
	/// When <see langword="true"/>, suppresses GIF animation (e.g. while a blacklist cover/blur is active).
	/// </summary>
	public static bool GetSuppressGifPlayback(DependencyObject obj) => (bool)obj.GetValue(SuppressGifPlaybackProperty);

	public static void SetSuppressGifPlayback(DependencyObject obj, bool value) => obj.SetValue(SuppressGifPlaybackProperty, value);

	public static readonly DependencyProperty SuppressGifPlaybackProperty = DependencyProperty.RegisterAttached(
		"SuppressGifPlayback",
		typeof(bool),
		typeof(ImageExtension),
		new PropertyMetadata(false, OnSuppressGifPlaybackChanged)
	);

	private static void OnSuppressGifPlaybackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is Image image) {
			SyncPlayback(image);
		}
	}

	/// <summary>
	/// <see langword="null"/> (default) means the image is not governed by the list auto-play preference
	/// (e.g. the full post preview) and plays whenever visible.
	/// The default must not be a real enum value: WPF skips the changed callback when a binding
	/// sets a value equal to the default, which would leave hover / viewport handlers unattached.
	/// </summary>
	public static GifAutoPlayType? GetGifAutoPlayType(DependencyObject obj) => (GifAutoPlayType?)obj.GetValue(GifAutoPlayTypeProperty);

	public static void SetGifAutoPlayType(DependencyObject obj, GifAutoPlayType? value) => obj.SetValue(GifAutoPlayTypeProperty, value);

	public static readonly DependencyProperty GifAutoPlayTypeProperty = DependencyProperty.RegisterAttached(
		"GifAutoPlayType",
		typeof(GifAutoPlayType?),
		typeof(ImageExtension),
		new PropertyMetadata(null, OnGifAutoPlayTypeChanged)
	);

	/// <summary>Whether the GIF on <paramref name="image"/> should currently be animating.</summary>
	public static bool ShouldPlay(Image image) {
		if (GetSuppressGifPlayback(image)) {
			return false;
		}
		return GetGifAutoPlayType(image) switch {
			null => image.IsVisible,
			GifAutoPlayType.Never => false,
			GifAutoPlayType.WhenMouseOver => image.IsVisible && image.IsMouseOver,
			GifAutoPlayType.Always => IsInViewport(image),
			_ => false,
		};
	}

	/// <summary>Plays or pauses the current animator to match <see cref="ShouldPlay"/>.</summary>
	public static void SyncPlayback(Image image) {
		Animator? animator = AnimationBehavior.GetAnimator(image);
		if (animator is null) {
			return;
		}
		if (ShouldPlay(image)) {
			animator.Play();
		} else {
			animator.Pause();
		}
	}

	private static readonly DependencyProperty ViewportScrollViewerProperty = DependencyProperty.RegisterAttached(
		"ViewportScrollViewer",
		typeof(ScrollViewer),
		typeof(ImageExtension),
		new PropertyMetadata(null)
	);

	private static void OnGifAutoPlayTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not Image image) {
			return;
		}

		DetachHoverHandlers(image);
		DetachViewportTracking(image);

		if (e.NewValue is not GifAutoPlayType type) {
			AnimationBehavior.SetAutoStart(image, true);
			SyncPlayback(image);
			return;
		}

		switch (type) {
			case GifAutoPlayType.Never:
				AnimationBehavior.SetAutoStart(image, false);
				AnimationBehavior.GetAnimator(image)?.Pause();
				break;
			case GifAutoPlayType.WhenMouseOver:
				AnimationBehavior.SetAutoStart(image, false);
				AnimationBehavior.GetAnimator(image)?.Pause();
				image.MouseEnter += Image_MouseEnter;
				image.MouseLeave += Image_MouseLeave;
				image.IsVisibleChanged += Image_HoverVisibilityChanged;
				SyncPlayback(image);
				break;
			case GifAutoPlayType.Always:
				AttachViewportTracking(image);
				UpdateAlwaysPlayback(image);
				break;
			default:
				throw new NotImplementedException();
		}
	}

	private static void DetachHoverHandlers(Image image) {
		image.MouseEnter -= Image_MouseEnter;
		image.MouseLeave -= Image_MouseLeave;
		image.IsVisibleChanged -= Image_HoverVisibilityChanged;
	}

	private static void Image_HoverVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (sender is Image image) {
			SyncPlayback(image);
		}
	}

	private static void Image_MouseLeave(object sender, MouseEventArgs e) {
		if (sender is Image image) {
			AnimationBehavior.GetAnimator(image)?.Pause();
		}
	}

	private static void Image_MouseEnter(object sender, MouseEventArgs e) {
		if (sender is Image image) {
			SyncPlayback(image);
		}
	}

	private static void AttachViewportTracking(Image image) {
		image.Loaded += Image_ViewportLoaded;
		image.Unloaded += Image_ViewportUnloaded;
		image.IsVisibleChanged += Image_ViewportIsVisibleChanged;
		image.SizeChanged += Image_ViewportSizeChanged;
		TryAttachScrollViewer(image);
	}

	private static void DetachViewportTracking(Image image) {
		image.Loaded -= Image_ViewportLoaded;
		image.Unloaded -= Image_ViewportUnloaded;
		image.IsVisibleChanged -= Image_ViewportIsVisibleChanged;
		image.SizeChanged -= Image_ViewportSizeChanged;
		UnregisterFromScrollViewer(image);
	}

	private static void Image_ViewportLoaded(object sender, RoutedEventArgs e) {
		if (sender is Image image) {
			TryAttachScrollViewer(image);
			UpdateAlwaysPlayback(image);
		}
	}

	private static void Image_ViewportUnloaded(object sender, RoutedEventArgs e) {
		if (sender is Image image) {
			AnimationBehavior.GetAnimator(image)?.Pause();
			UnregisterFromScrollViewer(image);
		}
	}

	private static void Image_ViewportIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (sender is Image image) {
			UpdateAlwaysPlayback(image);
		}
	}

	private static void Image_ViewportSizeChanged(object sender, SizeChangedEventArgs e) {
		if (sender is Image image) {
			UpdateAlwaysPlayback(image);
		}
	}

	private static void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		if (sender is not ScrollViewer scrollViewer) {
			return;
		}
		if (!TrackedImages.TryGetValue(scrollViewer, out List<WeakReference<Image>>? list)) {
			return;
		}

		for (int i = list.Count - 1; i >= 0; i--) {
			if (list[i].TryGetTarget(out Image? image)) {
				UpdateAlwaysPlayback(image);
			} else {
				list.RemoveAt(i);
			}
		}

		if (list.Count == 0) {
			scrollViewer.ScrollChanged -= ScrollViewer_ScrollChanged;
			TrackedImages.Remove(scrollViewer);
		}
	}

	private static void TryAttachScrollViewer(Image image) {
		ScrollViewer? found = FindParentScrollViewer(image);
		ScrollViewer? current = image.GetValue(ViewportScrollViewerProperty) as ScrollViewer;
		if (ReferenceEquals(current, found)) {
			return;
		}

		UnregisterFromScrollViewer(image);

		if (found is null) {
			return;
		}

		if (!TrackedImages.TryGetValue(found, out List<WeakReference<Image>>? list)) {
			list = [];
			TrackedImages.Add(found, list);
			found.ScrollChanged += ScrollViewer_ScrollChanged;
		}

		list.Add(new WeakReference<Image>(image));
		image.SetValue(ViewportScrollViewerProperty, found);
	}

	private static void UnregisterFromScrollViewer(Image image) {
		if (image.GetValue(ViewportScrollViewerProperty) is not ScrollViewer scrollViewer) {
			return;
		}

		image.ClearValue(ViewportScrollViewerProperty);

		if (!TrackedImages.TryGetValue(scrollViewer, out List<WeakReference<Image>>? list)) {
			return;
		}

		for (int i = list.Count - 1; i >= 0; i--) {
			if (!list[i].TryGetTarget(out Image? target) || ReferenceEquals(target, image)) {
				list.RemoveAt(i);
			}
		}

		if (list.Count == 0) {
			scrollViewer.ScrollChanged -= ScrollViewer_ScrollChanged;
			TrackedImages.Remove(scrollViewer);
		}
	}

	private static ScrollViewer? FindParentScrollViewer(DependencyObject? child) {
		while (child != null) {
			if (child is ScrollViewer scrollViewer) {
				return scrollViewer;
			}
			child = VisualTreeHelper.GetParent(child);
		}
		return null;
	}

	private static void UpdateAlwaysPlayback(Image image) {
		if (GetGifAutoPlayType(image) != GifAutoPlayType.Always) {
			return;
		}

		bool shouldPlay = !GetSuppressGifPlayback(image) && IsInViewport(image);
		AnimationBehavior.SetAutoStart(image, shouldPlay);

		Animator? animator = AnimationBehavior.GetAnimator(image);
		if (animator is null) {
			return;
		}

		if (shouldPlay) {
			animator.Play();
		} else {
			animator.Pause();
		}
	}

	private static bool IsInViewport(FrameworkElement element) {
		if (!element.IsLoaded || !element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0) {
			return false;
		}

		ScrollViewer? scrollViewer = element.GetValue(ViewportScrollViewerProperty) as ScrollViewer
			?? FindParentScrollViewer(element);
		if (scrollViewer is null) {
			return element.IsVisible;
		}

		try {
			GeneralTransform transform = element.TransformToAncestor(scrollViewer);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
			Rect viewport = new(0, 0, scrollViewer.ViewportWidth, scrollViewer.ViewportHeight);
			return viewport.IntersectsWith(bounds);
		} catch (InvalidOperationException) {
			return false;
		}
	}
}
