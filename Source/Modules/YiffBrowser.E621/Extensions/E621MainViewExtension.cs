using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.E621.Extensions;

internal static class E621MainViewExtension {
	public const double MinDockHeight = 100;
	public const double MaxDockHeight = 600;
	public const double DefaultDockHeight = 300;

	public static bool? GetDockPanelShow(DependencyObject obj) => (bool?)obj.GetValue(DockPanelShowProperty);

	public static void SetDockPanelShow(DependencyObject obj, bool? value) => obj.SetValue(DockPanelShowProperty, value);

	public static readonly DependencyProperty DockPanelShowProperty = DependencyProperty.RegisterAttached(
		"DockPanelShow",
		typeof(bool?),
		typeof(E621MainViewExtension),
		new PropertyMetadata(null, OnDockPanelShowChanged)
	);
	private static void OnDockPanelShowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => Update(d);


	public static bool GetIsDockPanelCollapsed(DependencyObject obj) => (bool)obj.GetValue(IsDockPanelCollapsedProperty);

	public static void SetIsDockPanelCollapsed(DependencyObject obj, bool value) => obj.SetValue(IsDockPanelCollapsedProperty, value);

	public static readonly DependencyProperty IsDockPanelCollapsedProperty = DependencyProperty.RegisterAttached(
		"IsDockPanelCollapsed",
		typeof(bool),
		typeof(E621MainViewExtension),
		new PropertyMetadata(false, OnIsDockPanelCollapsedChanged)
	);
	private static void OnIsDockPanelCollapsedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => Update(d);

	public static double GetDockPanelHeight(DependencyObject obj) => (double)obj.GetValue(DockPanelHeightProperty);

	public static void SetDockPanelHeight(DependencyObject obj, double value) => obj.SetValue(DockPanelHeightProperty, value);

	public static readonly DependencyProperty DockPanelHeightProperty = DependencyProperty.RegisterAttached(
		"DockPanelHeight",
		typeof(double),
		typeof(E621MainViewExtension),
		new FrameworkPropertyMetadata(DefaultDockHeight, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDockPanelHeightChanged)
	);

	private static readonly DependencyProperty HeightListenerAttachedProperty = DependencyProperty.RegisterAttached(
		"HeightListenerAttached",
		typeof(bool),
		typeof(E621MainViewExtension),
		new PropertyMetadata(false)
	);

	private static void OnDockPanelHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		EnsureHeightListener(d);
		Update(d);
	}

	private static void EnsureHeightListener(DependencyObject d) {
		if (d is not RowDefinition rowDefinition || (bool)d.GetValue(HeightListenerAttachedProperty)) {
			return;
		}
		d.SetValue(HeightListenerAttachedProperty, true);
		DependencyPropertyDescriptor? desc = DependencyPropertyDescriptor.FromProperty(RowDefinition.HeightProperty, typeof(RowDefinition));
		desc?.AddValueChanged(rowDefinition, (_, _) => {
			if (GetDockPanelShow(rowDefinition) is true && !GetIsDockPanelCollapsed(rowDefinition)
				&& rowDefinition.Height.IsAbsolute && rowDefinition.Height.Value >= MinDockHeight) {
				double clamped = Math.Clamp(rowDefinition.Height.Value, MinDockHeight, MaxDockHeight);
				if (Math.Abs(GetDockPanelHeight(rowDefinition) - clamped) > 0.5) {
					SetDockPanelHeight(rowDefinition, clamped);
				}
			}
		});
	}

	private static void Update(DependencyObject d) {
		if (d is RowDefinition rowDefinition) {
			EnsureHeightListener(rowDefinition);
			if (GetDockPanelShow(d) is true) {
				if (GetIsDockPanelCollapsed(d) is true) {
					rowDefinition.MinHeight = 0;
					rowDefinition.Height = new GridLength(1, GridUnitType.Auto);
				} else {
					double target = Math.Clamp(GetDockPanelHeight(d), MinDockHeight, MaxDockHeight);
					rowDefinition.MinHeight = MinDockHeight;
					if (!rowDefinition.Height.IsAbsolute || Math.Abs(rowDefinition.Height.Value - target) > 0.5) {
						rowDefinition.Height = new GridLength(target, GridUnitType.Pixel);
					}
				}
			} else {
				rowDefinition.MinHeight = 0;
				rowDefinition.Height = new GridLength(0, GridUnitType.Pixel);
			}
		}
	}
}
