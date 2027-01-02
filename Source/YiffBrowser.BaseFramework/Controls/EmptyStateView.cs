using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Lightweight themed empty-state placeholder for empty ListBox, TreeView, and DataGrid surfaces.
/// </summary>
public class EmptyStateView : Control {
	static EmptyStateView() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(EmptyStateView),
			new FrameworkPropertyMetadata(typeof(EmptyStateView)));
	}

	public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
		nameof(Description),
		typeof(object),
		typeof(EmptyStateView),
		new PropertyMetadata(null));

	public object? Description {
		get => GetValue(DescriptionProperty);
		set => SetValue(DescriptionProperty, value);
	}
}
