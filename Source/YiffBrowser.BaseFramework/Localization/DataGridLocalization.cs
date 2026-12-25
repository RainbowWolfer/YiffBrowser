using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace YiffBrowser.BaseFramework.Localization;

public static class DataGridLocalization {
	private static readonly ConditionalWeakTable<DataGrid, LanguageTracker> Trackers = [];

	public static readonly DependencyProperty AutoResizeColumnsProperty = DependencyProperty.RegisterAttached(
		"AutoResizeColumns",
		typeof(bool),
		typeof(DataGridLocalization),
		new PropertyMetadata(false, OnAutoResizeColumnsChanged));

	public static bool GetAutoResizeColumns(DataGrid element) => (bool)element.GetValue(AutoResizeColumnsProperty);

	public static void SetAutoResizeColumns(DataGrid element, bool value) => element.SetValue(AutoResizeColumnsProperty, value);

	public static void ResetAutoColumnWidths(DataGrid dataGrid) {
		ArgumentNullException.ThrowIfNull(dataGrid);

		List<(DataGridColumn Column, double Weight)> starColumns = [];
		bool hasAutoColumn = false;

		foreach (DataGridColumn column in dataGrid.Columns) {
			DataGridLength width = column.Width;
			if (width.IsStar) {
				starColumns.Add((column, width.Value));
			} else if (width.IsAuto || width.IsSizeToCells || width.IsSizeToHeader) {
				hasAutoColumn = true;
			}
		}

		if (!hasAutoColumn) {
			return;
		}

		try {
			foreach ((DataGridColumn column, double _) in starColumns) {
				column.Width = new DataGridLength(column.MinWidth);
			}

			foreach (DataGridColumn column in dataGrid.Columns) {
				DataGridLength width = column.Width;
				if (!width.IsAuto && !width.IsSizeToCells && !width.IsSizeToHeader) {
					continue;
				}

				DataGridLengthUnitType unitType = width.UnitType;
				column.Width = new DataGridLength(0.0);
				column.Width = new DataGridLength(1.0, unitType);
			}

			if (dataGrid.IsLoaded && starColumns.Count > 0) {
				dataGrid.UpdateLayout();
			}
		} finally {
			foreach ((DataGridColumn column, double weight) in starColumns) {
				column.Width = new DataGridLength(weight, DataGridLengthUnitType.Star);
			}
		}
	}

	private static void OnAutoResizeColumnsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is not DataGrid dataGrid) {
			return;
		}

		if (e.NewValue is true) {
			if (!Trackers.TryGetValue(dataGrid, out LanguageTracker? tracker)) {
				tracker = new LanguageTracker(dataGrid);
				Trackers.Add(dataGrid, tracker);
			}
			tracker.Attach();
		} else if (Trackers.TryGetValue(dataGrid, out LanguageTracker? tracker)) {
			tracker.Detach();
			Trackers.Remove(dataGrid);
		}
	}

	private sealed class LanguageTracker {
		private readonly WeakReference<DataGrid> gridRef;
		private bool attached;
		private bool pendingReset;

		public LanguageTracker(DataGrid dataGrid) => gridRef = new WeakReference<DataGrid>(dataGrid);

		public void Attach() {
			if (attached) {
				return;
			}

			attached = true;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);

			if (gridRef.TryGetTarget(out DataGrid? dataGrid)) {
				dataGrid.Loaded += OnDataGridLoaded;
			}
		}

		public void Detach() {
			if (!attached) {
				return;
			}

			attached = false;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);

			if (gridRef.TryGetTarget(out DataGrid? dataGrid)) {
				dataGrid.Loaded -= OnDataGridLoaded;
			}
		}

		private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
			if (!gridRef.TryGetTarget(out DataGrid? dataGrid)) {
				Detach();
				return;
			}

			if (!dataGrid.IsLoaded) {
				pendingReset = true;
				return;
			}

			ScheduleReset(dataGrid);
		}

		private void OnDataGridLoaded(object sender, RoutedEventArgs e) {
			if (!pendingReset || sender is not DataGrid dataGrid) {
				return;
			}

			pendingReset = false;
			ScheduleReset(dataGrid);
		}

		private void ScheduleReset(DataGrid dataGrid) {
			_ = dataGrid.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => {
				if (dataGrid.IsLoaded) {
					ResetAutoColumnWidths(dataGrid);
				} else {
					pendingReset = true;
				}
			});
		}
	}
}
