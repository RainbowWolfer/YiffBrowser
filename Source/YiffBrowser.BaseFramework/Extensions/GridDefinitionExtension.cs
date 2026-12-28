using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.ViewModels;

namespace YiffBrowser.BaseFramework.Extensions;

public static class GridDefinitionExtension {

	public static GridDefinitionModel GetModel(DependencyObject obj) => (GridDefinitionModel)obj.GetValue(ModelProperty);

	public static void SetModel(DependencyObject obj, GridDefinitionModel value) => obj.SetValue(ModelProperty, value);

	public static readonly DependencyProperty ModelProperty = DependencyProperty.RegisterAttached(
		"Model",
		typeof(GridDefinitionModel),
		typeof(GridDefinitionExtension),
		new PropertyMetadata(null, OnModelChanged)
	);

	public static bool? GetExpandedOverride(DependencyObject obj) => (bool?)obj.GetValue(ExpandedOverrideProperty);

	public static void SetExpandedOverride(DependencyObject obj, bool? value) => obj.SetValue(ExpandedOverrideProperty, value);

	public static readonly DependencyProperty ExpandedOverrideProperty = DependencyProperty.RegisterAttached(
		"ExpandedOverride",
		typeof(bool?),
		typeof(GridDefinitionExtension),
		new PropertyMetadata(null, OnExpandedOverrideChanged)
	);

	private static void OnExpandedOverrideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (GetModel(d) is { } model) {
			Update(d, model);
		}
	}

	private static readonly DependencyProperty SizeListenerProperty = DependencyProperty.RegisterAttached(
		"SizeListener",
		typeof(EventHandler),
		typeof(GridDefinitionExtension),
		new PropertyMetadata(null)
	);

	private static bool ResolveEffectiveExpanded(DependencyObject d, GridDefinitionModel model) =>
		GetExpandedOverride(d) ?? model.IsExpanded;

	private static void OnModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (e.OldValue is GridDefinitionModel oldModel) {
			DetachSizeListener(d);
		}
		if (e.NewValue is not GridDefinitionModel model) {
			return;
		}

		model.PropertyChanged += (s, args) => {
			if (args.PropertyName == nameof(GridDefinitionModel.IsExpanded)) {
				Update(d, model);
			} else if (args.PropertyName == nameof(GridDefinitionModel.LastSize) && ResolveEffectiveExpanded(d, model)) {
				ApplyExpandedSize(d, model);
			}
		};
		AttachSizeListener(d, model);
		Update(d, model);
	}

	private static void AttachSizeListener(DependencyObject d, GridDefinitionModel model) {
		DetachSizeListener(d);
		if (d is ColumnDefinition columnDefinition) {
			DependencyPropertyDescriptor? desc = DependencyPropertyDescriptor.FromProperty(ColumnDefinition.WidthProperty, typeof(ColumnDefinition));
			if (desc != null) {
				EventHandler handler = (_, _) => {
					if (ResolveEffectiveExpanded(columnDefinition, model)
						&& columnDefinition.Width.IsAbsolute && columnDefinition.Width.Value > 0
						&& (!model.LastSize.IsAbsolute || Math.Abs(model.LastSize.Value - columnDefinition.Width.Value) > 0.5)) {
						model.LastSize = columnDefinition.Width;
					}
				};
				desc.AddValueChanged(columnDefinition, handler);
				columnDefinition.SetValue(SizeListenerProperty, handler);
			}
		} else if (d is RowDefinition rowDefinition) {
			DependencyPropertyDescriptor? desc = DependencyPropertyDescriptor.FromProperty(RowDefinition.HeightProperty, typeof(RowDefinition));
			if (desc != null) {
				EventHandler handler = (_, _) => {
					if (ResolveEffectiveExpanded(rowDefinition, model)
						&& rowDefinition.Height.IsAbsolute && rowDefinition.Height.Value > 0
						&& (!model.LastSize.IsAbsolute || Math.Abs(model.LastSize.Value - rowDefinition.Height.Value) > 0.5)) {
						model.LastSize = rowDefinition.Height;
					}
				};
				desc.AddValueChanged(rowDefinition, handler);
				rowDefinition.SetValue(SizeListenerProperty, handler);
			}
		}
	}

	private static void DetachSizeListener(DependencyObject d) {
		if (d.GetValue(SizeListenerProperty) is not EventHandler handler) {
			return;
		}
		d.ClearValue(SizeListenerProperty);
		if (d is ColumnDefinition columnDefinition) {
			DependencyPropertyDescriptor.FromProperty(ColumnDefinition.WidthProperty, typeof(ColumnDefinition))?.RemoveValueChanged(columnDefinition, handler);
		} else if (d is RowDefinition rowDefinition) {
			DependencyPropertyDescriptor.FromProperty(RowDefinition.HeightProperty, typeof(RowDefinition))?.RemoveValueChanged(rowDefinition, handler);
		}
	}

	private static void ApplyExpandedSize(DependencyObject d, GridDefinitionModel model) {
		if (d is ColumnDefinition columnDefinition) {
			if (!columnDefinition.Width.Equals(model.LastSize)) {
				columnDefinition.Width = model.LastSize;
			}
		} else if (d is RowDefinition rowDefinition) {
			if (!rowDefinition.Height.Equals(model.LastSize)) {
				rowDefinition.Height = model.LastSize;
			}
		}
	}

	private static void Update(DependencyObject d, GridDefinitionModel model) {
		bool expanded = ResolveEffectiveExpanded(d, model);
		if (d is ColumnDefinition columnDefinition) {
			if (expanded) {
				columnDefinition.MinWidth = model.Min;
				columnDefinition.Width = model.LastSize;
			} else {
				if (columnDefinition.MinWidth > 0) {
					model.Min = columnDefinition.MinWidth;
				}
				if (columnDefinition.Width.IsAbsolute && columnDefinition.Width.Value > 0) {
					model.LastSize = columnDefinition.Width;
				}
				columnDefinition.MinWidth = 0;
				columnDefinition.Width = new GridLength(0, GridUnitType.Pixel);
			}
		} else if (d is RowDefinition rowDefinition) {
			if (expanded) {
				rowDefinition.MinHeight = model.Min;
				rowDefinition.Height = model.LastSize;
			} else {
				if (rowDefinition.MinHeight > 0) {
					model.Min = rowDefinition.MinHeight;
				}
				if (rowDefinition.Height.IsAbsolute && rowDefinition.Height.Value > 0) {
					model.LastSize = rowDefinition.Height;
				}
				rowDefinition.MinHeight = 0;
				rowDefinition.Height = new GridLength(0, GridUnitType.Pixel);
			}
		}
	}

}
