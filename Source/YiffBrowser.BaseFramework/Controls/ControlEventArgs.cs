using System.Windows;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Typed RoutedEventArgs carrying a payload value (used by PaginationEx.PageUpdated and SearchBox.SearchStarted).
/// </summary>
public sealed class ValueEventArgs<T> : RoutedEventArgs {
	public ValueEventArgs(T info) {
		Info = info;
	}

	public ValueEventArgs(RoutedEvent routedEvent, object source, T info)
		: base(routedEvent, source) {
		Info = info;
	}

	public T Info { get; }
}
