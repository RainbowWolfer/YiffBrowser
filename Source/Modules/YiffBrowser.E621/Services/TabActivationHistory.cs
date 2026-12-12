namespace YiffBrowser.E621.Services;

/// <summary>
/// Remembers which tab was selected before the current one, so closing the current tab
/// returns to that previous tab instead of the neighbor in the strip.
/// </summary>
internal sealed class TabActivationHistory<T> where T : class {
	private readonly List<T> items = [];

	public void Record(T? tab) {
		if (tab == null) {
			return;
		}

		items.Remove(tab);
		items.Add(tab);
	}

	public void Forget(IEnumerable<T> tabs) {
		HashSet<T> closing = tabs as HashSet<T> ?? [.. tabs];
		if (closing.Count == 0) {
			return;
		}

		items.RemoveAll(closing.Contains);
	}

	public T? MostRecent(Func<T, bool> isAvailable) {
		for (int i = items.Count - 1; i >= 0; i--) {
			if (isAvailable(items[i])) {
				return items[i];
			}
		}

		return null;
	}

	/// <summary>
	/// Tab to show after <paramref name="closing"/> are removed.
	/// Prefers the still-open tab that was selected just before the current one.
	/// </summary>
	public T? ChooseAfterClose(IReadOnlyList<T> tabs, T? selected, IReadOnlyCollection<T> closing) {
		if (selected != null && !closing.Contains(selected)) {
			return selected;
		}

		T? recent = MostRecent(tab => !closing.Contains(tab));
		if (recent != null) {
			return recent;
		}

		if (selected == null) {
			return FirstRemaining(tabs, closing);
		}

		int index = IndexOf(tabs, selected);
		if (index < 0) {
			return FirstRemaining(tabs, closing);
		}

		for (int i = index - 1; i >= 0; i--) {
			if (!closing.Contains(tabs[i])) {
				return tabs[i];
			}
		}

		for (int i = index + 1; i < tabs.Count; i++) {
			if (!closing.Contains(tabs[i])) {
				return tabs[i];
			}
		}

		return null;
	}

	private static T? FirstRemaining(IReadOnlyList<T> tabs, IReadOnlyCollection<T> closing) {
		foreach (T tab in tabs) {
			if (!closing.Contains(tab)) {
				return tab;
			}
		}

		return null;
	}

	private static int IndexOf(IReadOnlyList<T> tabs, T item) {
		for (int i = 0; i < tabs.Count; i++) {
			if (ReferenceEquals(tabs[i], item)) {
				return i;
			}
		}

		return -1;
	}
}
