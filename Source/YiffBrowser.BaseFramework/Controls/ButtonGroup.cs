using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace YiffBrowser.BaseFramework.Controls;

public enum ButtonGroupLayout {
	Uniform,
	Stack,
}

/// <summary>
/// Segmented button/radio group supporting Horizontal/Vertical orientation and Uniform/Stack layout.
/// Automatically manages connected corner radii and -1 DIP overlap margins across visible ButtonBase items.
/// </summary>
public class ButtonGroup : ItemsControl {
	static ButtonGroup() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(ButtonGroup),
			new FrameworkPropertyMetadata(typeof(ButtonGroup)));
	}

	public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
		nameof(Orientation),
		typeof(Orientation),
		typeof(ButtonGroup),
		new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsMeasure, OnLayoutPropertyChanged));

	public Orientation Orientation {
		get => (Orientation)GetValue(OrientationProperty);
		set => SetValue(OrientationProperty, value);
	}

	public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
		nameof(Layout),
		typeof(ButtonGroupLayout),
		typeof(ButtonGroup),
		new FrameworkPropertyMetadata(ButtonGroupLayout.Uniform, FrameworkPropertyMetadataOptions.AffectsMeasure, OnLayoutPropertyChanged));

	public ButtonGroupLayout Layout {
		get => (ButtonGroupLayout)GetValue(LayoutProperty);
		set => SetValue(LayoutProperty, value);
	}

	public static readonly DependencyProperty ItemCornerRadiusProperty = DependencyProperty.Register(
		nameof(ItemCornerRadius),
		typeof(CornerRadius),
		typeof(ButtonGroup),
		new FrameworkPropertyMetadata(new CornerRadius(4), FrameworkPropertyMetadataOptions.AffectsMeasure, OnLayoutPropertyChanged));

	public CornerRadius ItemCornerRadius {
		get => (CornerRadius)GetValue(ItemCornerRadiusProperty);
		set => SetValue(ItemCornerRadiusProperty, value);
	}

	private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ButtonGroup group) {
			group.UpdateChildChrome();
		}
	}

	protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
		base.OnItemsChanged(e);
		UpdateChildChrome();
	}

	protected override Size MeasureOverride(Size constraint) {
		UpdateChildChrome();
		return base.MeasureOverride(constraint);
	}

	private void UpdateChildChrome() {
		List<ButtonBase> visibleButtons = [];
		for (int i = 0; i < Items.Count; i++) {
			ButtonBase? button = Items[i] as ButtonBase ?? ItemContainerGenerator.ContainerFromIndex(i) as ButtonBase;
			if (button is not null && button.Visibility != Visibility.Collapsed) {
				visibleButtons.Add(button);
			}
		}

		int count = visibleButtons.Count;
		if (count == 0) {
			return;
		}

		CornerRadius r = ItemCornerRadius;
		bool vertical = Orientation == Orientation.Vertical;

		for (int i = 0; i < count; i++) {
			ButtonBase button = visibleButtons[i];
			CornerRadius targetRadius;
			Thickness targetMargin;

			if (count == 1) {
				targetRadius = r;
				targetMargin = new Thickness(0);
			} else if (i == 0) {
				targetRadius = vertical
					? new CornerRadius(r.TopLeft, r.TopRight, 0, 0)
					: new CornerRadius(r.TopLeft, 0, 0, r.BottomLeft);
				targetMargin = new Thickness(0);
			} else if (i == count - 1) {
				targetRadius = vertical
					? new CornerRadius(0, 0, r.BottomRight, r.BottomLeft)
					: new CornerRadius(0, r.TopRight, r.BottomRight, 0);
				targetMargin = vertical ? new Thickness(0, -1, 0, 0) : new Thickness(-1, 0, 0, 0);
			} else {
				targetRadius = new CornerRadius(0);
				targetMargin = vertical ? new Thickness(0, -1, 0, 0) : new Thickness(-1, 0, 0, 0);
			}

			if (ChromeAssist.GetCornerRadius(button) != targetRadius) {
				ChromeAssist.SetCornerRadius(button, targetRadius);
			}
			if (button.Margin != targetMargin) {
				button.SetCurrentValue(MarginProperty, targetMargin);
			}
		}
	}
}
