using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Applies default themed element/editing styles to DataGrid columns when not explicitly overridden.
/// </summary>
public static class DataGridColumnAssist {
	public static readonly DependencyProperty ApplyDefaultStyleProperty = DependencyProperty.RegisterAttached(
		"ApplyDefaultStyle",
		typeof(bool),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(false, OnApplyDefaultStyleChanged));

	public static bool GetApplyDefaultStyle(DependencyObject obj) => (bool)obj.GetValue(ApplyDefaultStyleProperty);
	public static void SetApplyDefaultStyle(DependencyObject obj, bool value) => obj.SetValue(ApplyDefaultStyleProperty, value);

	public static readonly DependencyProperty TextColumnStyleProperty = DependencyProperty.RegisterAttached(
		"TextColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetTextColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(TextColumnStyleProperty);
	public static void SetTextColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(TextColumnStyleProperty, value);

	public static readonly DependencyProperty EditingTextColumnStyleProperty = DependencyProperty.RegisterAttached(
		"EditingTextColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetEditingTextColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(EditingTextColumnStyleProperty);
	public static void SetEditingTextColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(EditingTextColumnStyleProperty, value);

	public static readonly DependencyProperty ComboBoxColumnStyleProperty = DependencyProperty.RegisterAttached(
		"ComboBoxColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetComboBoxColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(ComboBoxColumnStyleProperty);
	public static void SetComboBoxColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(ComboBoxColumnStyleProperty, value);

	public static readonly DependencyProperty EditingComboBoxColumnStyleProperty = DependencyProperty.RegisterAttached(
		"EditingComboBoxColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetEditingComboBoxColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(EditingComboBoxColumnStyleProperty);
	public static void SetEditingComboBoxColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(EditingComboBoxColumnStyleProperty, value);

	public static readonly DependencyProperty CheckBoxColumnStyleProperty = DependencyProperty.RegisterAttached(
		"CheckBoxColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetCheckBoxColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(CheckBoxColumnStyleProperty);
	public static void SetCheckBoxColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(CheckBoxColumnStyleProperty, value);

	public static readonly DependencyProperty EditingCheckBoxColumnStyleProperty = DependencyProperty.RegisterAttached(
		"EditingCheckBoxColumnStyle",
		typeof(Style),
		typeof(DataGridColumnAssist),
		new PropertyMetadata(null));

	public static Style? GetEditingCheckBoxColumnStyle(DependencyObject obj) => (Style?)obj.GetValue(EditingCheckBoxColumnStyleProperty);
	public static void SetEditingCheckBoxColumnStyle(DependencyObject obj, Style? value) => obj.SetValue(EditingCheckBoxColumnStyleProperty, value);

	private static void OnApplyDefaultStyleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not DataGrid grid) {
			return;
		}

		if (e.NewValue is true) {
			grid.Loaded += OnGridLoaded;
			grid.AutoGeneratingColumn += OnAutoGeneratingColumn;
			grid.Columns.CollectionChanged += OnColumnsCollectionChanged;
			ApplyToColumns(grid);
		} else {
			grid.Loaded -= OnGridLoaded;
			grid.AutoGeneratingColumn -= OnAutoGeneratingColumn;
			grid.Columns.CollectionChanged -= OnColumnsCollectionChanged;
		}
	}

	private static void OnGridLoaded(object sender, RoutedEventArgs e) {
		if (sender is DataGrid grid) {
			ApplyToColumns(grid);
		}
	}

	private static void OnAutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e) {
		if (sender is DataGrid grid) {
			ApplyToColumn(grid, e.Column);
		}
	}

	private static void OnColumnsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		if (e.NewItems is null) {
			return;
		}
		foreach (object? item in e.NewItems) {
			if (item is DataGridColumn column && column.GetType().GetProperty("DataGridOwner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(column) is DataGrid grid) {
				ApplyToColumn(grid, column);
			}
		}
	}

	private static void ApplyToColumns(DataGrid grid) {
		foreach (DataGridColumn column in grid.Columns) {
			ApplyToColumn(grid, column);
		}
	}

	private static void ApplyToColumn(DataGrid grid, DataGridColumn column) {
		switch (column) {
			case DataGridTextColumn textColumn:
				if (textColumn.ElementStyle is null || textColumn.ElementStyle == DataGridTextColumn.DefaultElementStyle) {
					Style? style = GetTextColumnStyle(grid);
					if (style is not null) {
						textColumn.ElementStyle = style;
					}
				}
				if (textColumn.EditingElementStyle is null || textColumn.EditingElementStyle == DataGridTextColumn.DefaultEditingElementStyle) {
					Style? style = GetEditingTextColumnStyle(grid);
					if (style is not null) {
						textColumn.EditingElementStyle = style;
					}
				}
				break;
			case DataGridComboBoxColumn comboColumn:
				if (comboColumn.ElementStyle is null || comboColumn.ElementStyle == DataGridComboBoxColumn.DefaultElementStyle) {
					Style? style = GetComboBoxColumnStyle(grid);
					if (style is not null) {
						comboColumn.ElementStyle = style;
					}
				}
				if (comboColumn.EditingElementStyle is null || comboColumn.EditingElementStyle == DataGridComboBoxColumn.DefaultEditingElementStyle) {
					Style? style = GetEditingComboBoxColumnStyle(grid);
					if (style is not null) {
						comboColumn.EditingElementStyle = style;
					}
				}
				break;
			case DataGridCheckBoxColumn checkColumn:
				if (checkColumn.ElementStyle is null || checkColumn.ElementStyle == DataGridCheckBoxColumn.DefaultElementStyle) {
					Style? style = GetCheckBoxColumnStyle(grid);
					if (style is not null) {
						checkColumn.ElementStyle = style;
					}
				}
				if (checkColumn.EditingElementStyle is null || checkColumn.EditingElementStyle == DataGridCheckBoxColumn.DefaultEditingElementStyle) {
					Style? style = GetEditingCheckBoxColumnStyle(grid);
					if (style is not null) {
						checkColumn.EditingElementStyle = style;
					}
				}
				break;
		}
	}
}
