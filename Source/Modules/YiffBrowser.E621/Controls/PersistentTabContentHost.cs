using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.E621.Controls;

/// <summary>
/// Hosts every visited tab's content in the visual tree and toggles <see cref="UIElement.Visibility"/>
/// instead of swapping <see cref="ContentPresenter"/> content. WPF's TabControl unloads the
/// unselected tree, which drops <see cref="System.Windows.Controls.Image.Source"/> and tears down
/// video surfaces; switching back then shows a blank viewer.
/// </summary>
internal class PersistentTabContentHost : Grid {

	private readonly Dictionary<object, ContentPresenter> presenters = [];
	private INotifyCollectionChanged? subscribed;

	public PersistentTabContentHost() {
		Loaded += (_, _) => ResubscribeAndSync();
		Unloaded += (_, _) => Unsubscribe();
	}

	private void ResubscribeAndSync() {
		if (subscribed == null && ItemsSource is INotifyCollectionChanged ncc) {
			ncc.CollectionChanged += OnCollectionChanged;
			subscribed = ncc;
		}
		PruneRemovedPresenters(ItemsSource);
		ShowSelected();
	}

	private void PruneRemovedPresenters(IEnumerable? source) {
		HashSet<object> live = ToSet(source);
		foreach (object key in presenters.Keys.ToArray()) {
			if (!live.Contains(key)) {
				RemovePresenter(key);
			}
		}
	}

	public IEnumerable? ItemsSource {
		get => (IEnumerable?)GetValue(ItemsSourceProperty);
		set => SetValue(ItemsSourceProperty, value);
	}

	public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
		nameof(ItemsSource),
		typeof(IEnumerable),
		typeof(PersistentTabContentHost),
		new PropertyMetadata(null, OnItemsSourceChanged)
	);

	public object? SelectedItem {
		get => GetValue(SelectedItemProperty);
		set => SetValue(SelectedItemProperty, value);
	}

	public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(
		nameof(SelectedItem),
		typeof(object),
		typeof(PersistentTabContentHost),
		new PropertyMetadata(null, OnSelectedItemChanged)
	);

	public DataTemplate? ItemTemplate {
		get => (DataTemplate?)GetValue(ItemTemplateProperty);
		set => SetValue(ItemTemplateProperty, value);
	}

	public static readonly DependencyProperty ItemTemplateProperty = DependencyProperty.Register(
		nameof(ItemTemplate),
		typeof(DataTemplate),
		typeof(PersistentTabContentHost),
		new PropertyMetadata(null, OnItemTemplateChanged)
	);

	private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((PersistentTabContentHost)d).OnItemsSourceChanged(e.OldValue as IEnumerable, e.NewValue as IEnumerable);

	private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((PersistentTabContentHost)d).ShowSelected();

	private static void OnItemTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((PersistentTabContentHost)d).ApplyTemplateToPresenters();

	private void OnItemsSourceChanged(IEnumerable? oldValue, IEnumerable? newValue) {
		Unsubscribe();
		if (newValue is INotifyCollectionChanged ncc) {
			ncc.CollectionChanged += OnCollectionChanged;
			subscribed = ncc;
		}

		PruneRemovedPresenters(newValue);

		ShowSelected();
	}

	private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		switch (e.Action) {
			case NotifyCollectionChangedAction.Remove:
			case NotifyCollectionChangedAction.Replace:
				if (e.OldItems != null) {
					foreach (object item in e.OldItems) {
						RemovePresenter(item);
					}
				}
				break;
			case NotifyCollectionChangedAction.Reset:
				HashSet<object> live = ToSet(ItemsSource);
				foreach (object key in presenters.Keys.ToArray()) {
					if (!live.Contains(key)) {
						RemovePresenter(key);
					}
				}
				break;
		}

		ShowSelected();
	}

	private void ShowSelected() {
		object? selected = SelectedItem;
		if (selected != null && ContainsItem(selected) && !presenters.ContainsKey(selected)) {
			AddPresenter(selected);
		}

		foreach (KeyValuePair<object, ContentPresenter> pair in presenters) {
			pair.Value.Visibility = ReferenceEquals(pair.Key, selected)
				? Visibility.Visible
				: Visibility.Collapsed;
		}
	}

	private bool ContainsItem(object item) {
		if (ItemsSource == null) {
			return false;
		}

		foreach (object? candidate in ItemsSource) {
			if (ReferenceEquals(candidate, item)) {
				return true;
			}
		}

		return false;
	}

	private void AddPresenter(object item) {
		ContentPresenter presenter = new() {
			Content = item,
			ContentTemplate = ItemTemplate,
			Visibility = Visibility.Collapsed,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			SnapsToDevicePixels = SnapsToDevicePixels,
		};
		presenters[item] = presenter;
		Children.Add(presenter);
	}

	private void RemovePresenter(object item) {
		if (!presenters.TryGetValue(item, out ContentPresenter? presenter)) {
			return;
		}

		presenters.Remove(item);
		Children.Remove(presenter);
		presenter.Content = null;
		presenter.ContentTemplate = null;
	}

	private void ApplyTemplateToPresenters() {
		foreach (ContentPresenter presenter in presenters.Values) {
			presenter.ContentTemplate = ItemTemplate;
		}
	}

	private void Unsubscribe() {
		if (subscribed == null) {
			return;
		}

		subscribed.CollectionChanged -= OnCollectionChanged;
		subscribed = null;
	}

	private static HashSet<object> ToSet(IEnumerable? source) {
		HashSet<object> set = [];
		if (source == null) {
			return set;
		}

		foreach (object? item in source) {
			if (item != null) {
				set.Add(item);
			}
		}

		return set;
	}
}
