using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Controls;

public class HorizontalIconText : Control {
	static HorizontalIconText() {
		DefaultStyleKeyProperty.OverrideMetadata(typeof(HorizontalIconText), new FrameworkPropertyMetadata(typeof(HorizontalIconText)));
	}

	public CornerRadius CornerRadius {
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
		nameof(CornerRadius),
		typeof(CornerRadius),
		typeof(HorizontalIconText),
		new PropertyMetadata(new CornerRadius(0))
	);

	public IconNameEnum IconName {
		get => (IconNameEnum)GetValue(IconNameProperty);
		set => SetValue(IconNameProperty, value);
	}

	public static readonly DependencyProperty IconNameProperty = DependencyProperty.Register(
		nameof(IconName),
		typeof(IconNameEnum),
		typeof(HorizontalIconText),
		new PropertyMetadata(IconNameEnum.Empty, OnIconChanged)
	);

	public bool ShowIcon {
		get => (bool)GetValue(ShowIconProperty);
		private set => SetValue(ShowIconPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ShowIconPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ShowIcon),
		typeof(bool),
		typeof(HorizontalIconText),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty ShowIconProperty = ShowIconPropertyKey.DependencyProperty;

	private static void OnIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is HorizontalIconText view) {
			view.ShowIcon = view.IconName != IconNameEnum.Empty;
		}
	}

	public string Text {
		get => (string)GetValue(TextProperty);
		set => SetValue(TextProperty, value);
	}

	public static readonly DependencyProperty TextProperty = TextBlock.TextProperty.AddOwner(
		typeof(HorizontalIconText),
		new PropertyMetadata(string.Empty)
	);

	public double IconSize {
		get => (double)GetValue(IconSizeProperty);
		set => SetValue(IconSizeProperty, value);
	}

	public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
		nameof(IconSize),
		typeof(double),
		typeof(HorizontalIconText),
		new PropertyMetadata(16d)
	);

	public double Spacing {
		get => (double)GetValue(SpacingProperty);
		set => SetValue(SpacingProperty, value);
	}

	public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
		nameof(Spacing),
		typeof(double),
		typeof(HorizontalIconText),
		new PropertyMetadata(4d)
	);

	public static readonly DependencyProperty TextAlignmentProperty = TextBlock.TextAlignmentProperty.AddOwner(
		typeof(HorizontalIconText),
		new FrameworkPropertyMetadata(TextAlignment.Left, FrameworkPropertyMetadataOptions.Inherits)
	);

	public TextAlignment TextAlignment {
		get => (TextAlignment)GetValue(TextAlignmentProperty);
		set => SetValue(TextAlignmentProperty, value);
	}

	public Brush? IconForeground {
		get => (Brush?)GetValue(IconForegroundProperty);
		set => SetValue(IconForegroundProperty, value);
	}

	public static readonly DependencyProperty IconForegroundProperty = DependencyProperty.Register(
		nameof(IconForeground),
		typeof(Brush),
		typeof(HorizontalIconText),
		new PropertyMetadata(null)
	);
}
