using System.ComponentModel;
using System.Windows;
using YiffBrowser.BaseFramework.Interfaces;

namespace YiffBrowser.BaseFramework.Controls;

public class VariableSizedWrapGridView : ListBoxEx {
	private readonly Dictionary<IVariableSizedGridItem, DependencyObject> itemContainers = new(ReferenceEqualityComparer.Instance);

	protected override void PrepareContainerForItemOverride(DependencyObject element, object item) {
		base.PrepareContainerForItemOverride(element, item);

		if (item is IVariableSizedGridItem model) {
			itemContainers[model] = element;
			UpdateSpans(element, model);

			model.PropertyChanged -= OnItemPropertyChanged;
			model.PropertyChanged += OnItemPropertyChanged;

			element.SetValue(TagProperty, model);
		}
	}

	protected override void ClearContainerForItemOverride(DependencyObject element, object item) {
		if (item is IVariableSizedGridItem model) {
			model.PropertyChanged -= OnItemPropertyChanged;
			itemContainers.Remove(model);
		} else if (element.GetValue(TagProperty) is IVariableSizedGridItem taggedModel) {
			taggedModel.PropertyChanged -= OnItemPropertyChanged;
			itemContainers.Remove(taggedModel);
		}
		element.ClearValue(TagProperty);
		base.ClearContainerForItemOverride(element, item);
	}

	private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (sender is not IVariableSizedGridItem model) {
			return;
		}
		if (e.PropertyName is (nameof(IVariableSizedGridItem.ColSpan)) or (nameof(IVariableSizedGridItem.RowSpan))) {
			if (itemContainers.TryGetValue(model, out DependencyObject? mapped)) {
				UpdateSpans(mapped, model);
			} else if (ItemContainerGenerator.ContainerFromItem(model) is UIElement container) {
				UpdateSpans(container, model);
			}
		}
	}

	private static void UpdateSpans(DependencyObject container, IVariableSizedGridItem model) {
		container.SetValue(VariableSizedWrapGrid.ColumnSpanProperty, Math.Max(1, model.ColSpan));
		container.SetValue(VariableSizedWrapGrid.RowSpanProperty, Math.Max(1, model.RowSpan));
	}
}
