using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Models;

namespace YiffBrowser.E621.Controls;

internal class HighlightBadgeControl : Control {
	static HighlightBadgeControl() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(HighlightBadgeControl),
			new FrameworkPropertyMetadata(typeof(HighlightBadgeControl)));
	}

	public HighlightBadge? Badge {
		get => (HighlightBadge?)GetValue(BadgeProperty);
		set => SetValue(BadgeProperty, value);
	}

	public static readonly DependencyProperty BadgeProperty = DependencyProperty.Register(
		nameof(Badge),
		typeof(HighlightBadge),
		typeof(HighlightBadgeControl),
		new PropertyMetadata(null, OnBadgeChanged));

	private static void OnBadgeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not HighlightBadgeControl self) {
			return;
		}

		if (e.NewValue is HighlightBadge badge) {
			self.SetCurrentValue(BackgroundProperty, badge.Brush);
			self.SetCurrentValue(ForegroundProperty, badge.ForegroundBrush);
			self.SetCurrentValue(IconProperty, FluentGlyphMap.FromGlyph(badge.Glyph));
			self.SetCurrentValue(ToolTipProperty, string.IsNullOrWhiteSpace(badge.ToolTipText) ? null : badge.ToolTipText);
		} else {
			self.ClearValue(BackgroundProperty);
			self.ClearValue(ForegroundProperty);
			self.ClearValue(IconProperty);
			self.ClearValue(ToolTipProperty);
		}
	}

	public IconNameEnum Icon {
		get => (IconNameEnum)GetValue(IconProperty);
		set => SetValue(IconProperty, value);
	}

	public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
		nameof(Icon),
		typeof(IconNameEnum),
		typeof(HighlightBadgeControl),
		new PropertyMetadata(IconNameEnum.Empty));

	public double IconSize {
		get => (double)GetValue(IconSizeProperty);
		set => SetValue(IconSizeProperty, value);
	}

	public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
		nameof(IconSize),
		typeof(double),
		typeof(HighlightBadgeControl),
		new PropertyMetadata(11d));

	public CornerRadius CornerRadius {
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
		nameof(CornerRadius),
		typeof(CornerRadius),
		typeof(HighlightBadgeControl),
		new PropertyMetadata(new CornerRadius(100)));

	public bool ShowShadow {
		get => (bool)GetValue(ShowShadowProperty);
		set => SetValue(ShowShadowProperty, value);
	}

	public static readonly DependencyProperty ShowShadowProperty = DependencyProperty.Register(
		nameof(ShowShadow),
		typeof(bool),
		typeof(HighlightBadgeControl),
		new PropertyMetadata(false));
}
