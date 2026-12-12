using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using XamlAnimatedGif;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Controls;

public class ImageExtend : Image {

	static ImageExtend() => VisibilityProperty.OverrideMetadata(
			typeof(ImageExtend),
			new FrameworkPropertyMetadata(
				AppConfig.SafeMode ? Visibility.Hidden : Visibility.Visible,
				null,
				CoerceVisibility));

	private static object CoerceVisibility(DependencyObject d, object baseValue) => AppConfig.SafeMode ? Visibility.Hidden : baseValue;

	public ImageExtend() {
		Loaded += (_, _) => RestoreSource();
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is not true) {
				AnimationBehavior.GetAnimator(this)?.Pause();
				return;
			}

			// Hover / never are owned by ImageExtension; only resume here when that mode allows it.
			GifAutoPlayType type = ImageExtension.GetGifAutoPlayType(this);
			if (type == GifAutoPlayType.Always || (type == GifAutoPlayType.WhenMouseOver && IsMouseOver)) {
				AnimationBehavior.GetAnimator(this)?.Play();
			}
		};
	}

	private void RestoreSource() {
		if (GifImage != null) {
			LoadGif(GifImage);
		} else if (BitmapImage != null) {
			LoadBitmap(BitmapImage);
		}
	}

	public BitmapImage BitmapImage {
		get => (BitmapImage)GetValue(BitmapImageProperty);
		set => SetValue(BitmapImageProperty, value);
	}

	public static readonly DependencyProperty BitmapImageProperty = DependencyProperty.Register(
		nameof(BitmapImage),
		typeof(BitmapImage),
		typeof(ImageExtend),
		new PropertyMetadata(null, OnBitmapImageChanged, BitmapImageCoerce)
	);

	private static void OnBitmapImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageExtend control = (ImageExtend)d;
		if (e.NewValue is BitmapImage bitmap) {
			control.LoadBitmap(bitmap);
		} else if (e.OldValue != null && control.GifImage == null) {
			control.Clear();
		}
	}


	private static object BitmapImageCoerce(DependencyObject d, object baseValue) => baseValue;



	public GifImage GifImage {
		get => (GifImage)GetValue(GifImageProperty);
		set => SetValue(GifImageProperty, value);
	}

	public static readonly DependencyProperty GifImageProperty = DependencyProperty.Register(
		nameof(GifImage),
		typeof(GifImage),
		typeof(ImageExtend),
		new PropertyMetadata(null, OnGifImageChanged, GifImageCoerce)
	);

	private static void OnGifImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageExtend control = (ImageExtend)d;
		if (e.NewValue is GifImage gif) {
			control.LoadGif(gif);
		} else if (e.OldValue != null && control.BitmapImage == null) {
			control.Clear();
		}
	}

	private static object GifImageCoerce(DependencyObject d, object baseValue) => baseValue;


	private void LoadGif(GifImage gifImage) {
		ClearValue(AnimationBehavior.SourceStreamProperty);
		Source = null;
		MemoryStream? stream = gifImage.GetMemoryStream();
		if (stream == null) {
			return;
		}

		GifAutoPlayType type = ImageExtension.GetGifAutoPlayType(this);
		AnimationBehavior.SetAutoStart(this, type == GifAutoPlayType.Always);
		AnimationBehavior.SetSourceStream(this, stream);
		if (type == GifAutoPlayType.Always) {
			return;
		}

		AnimationBehavior.GetAnimator(this)?.Pause();
	}

	private void LoadBitmap(BitmapImage bitmapImage) {
		ClearValue(AnimationBehavior.SourceStreamProperty);
		// Same BitmapImage instance is a no-op after visual-tree detach; MIL drops the composition
		// and the Image stays blank until Source is cleared and set again.
		Source = null;
		Source = bitmapImage;
	}

	public void Clear() {
		ClearValue(AnimationBehavior.SourceStreamProperty);
		Source = null;
	}
}
