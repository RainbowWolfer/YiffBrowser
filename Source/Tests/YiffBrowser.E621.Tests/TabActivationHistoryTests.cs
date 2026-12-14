using Xunit;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class TabActivationHistoryTests {
	private static readonly object A = new();
	private static readonly object B = new();
	private static readonly object C = new();
	private static readonly object D = new();
	private static readonly object E = new();

	[Fact]
	public void Close_current_after_switch_returns_to_previous() {
		// A B C D, on B, click D, close D → B
		object[] tabs = [A, B, C, D];
		TabActivationHistory<object> history = new();
		history.Record(B);

		object? next = history.ChooseAfterClose(tabs, D, [D]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_newly_created_tab_returns_to_opener() {
		// on B, create E, close E → B
		object[] tabs = [A, B, C, D, E];
		TabActivationHistory<object> history = new();
		history.Record(B);

		object? next = history.ChooseAfterClose(tabs, E, [E]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_current_uses_most_recent_still_open_tab() {
		// B → C → D, close D → C
		object[] tabs = [A, B, C, D];
		TabActivationHistory<object> history = new();
		history.Record(B);
		history.Record(C);

		object? next = history.ChooseAfterClose(tabs, D, [D]);

		Assert.Same(C, next);
	}

	[Fact]
	public void Close_non_selected_tab_keeps_current() {
		object[] tabs = [A, B, C, D];
		TabActivationHistory<object> history = new();
		history.Record(A);

		object? next = history.ChooseAfterClose(tabs, B, [D]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_current_and_previous_falls_back_to_earlier_history() {
		object[] tabs = [A, B, C, D];
		TabActivationHistory<object> history = new();
		history.Record(B);
		history.Record(C);

		object? next = history.ChooseAfterClose(tabs, D, [C, D]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_current_with_empty_history_prefers_left_neighbor() {
		object[] tabs = [A, B, C, D];
		TabActivationHistory<object> history = new();

		object? next = history.ChooseAfterClose(tabs, C, [C]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_first_tab_with_empty_history_selects_right_neighbor() {
		object[] tabs = [A, B, C];
		TabActivationHistory<object> history = new();

		object? next = history.ChooseAfterClose(tabs, A, [A]);

		Assert.Same(B, next);
	}

	[Fact]
	public void Close_all_returns_null() {
		object[] tabs = [A, B];
		TabActivationHistory<object> history = new();
		history.Record(A);

		object? next = history.ChooseAfterClose(tabs, B, [A, B]);

		Assert.Null(next);
	}

	[Fact]
	public void OrderByMostRecent_PlacesCurrentFirst_ThenRecentNewestToOldest_ThenUnvisited() {
		object[] tabs = [A, B, C, D, E];
		TabActivationHistory<object> history = new();
		history.Record(B);
		history.Record(D);
		history.Record(B); // B is now more recent than D

		List<object> ordered = history.OrderByMostRecent(tabs, current: E);

		Assert.Equal([E, B, D, A, C], ordered);
	}

	[Fact]
	public void OrderByMostRecent_IgnoresClosedHistoryEntries() {
		object[] tabs = [A, C, E];
		TabActivationHistory<object> history = new();
		history.Record(B);
		history.Record(D);
		history.Record(C);

		List<object> ordered = history.OrderByMostRecent(tabs, current: E);

		Assert.Equal([E, C, A], ordered);
	}

	[Fact]
	public void Replace_PreservesHistoryPosition() {
		object[] tabs = [A, B, C];
		TabActivationHistory<object> history = new();
		history.Record(A);
		history.Record(B);

		object replacement = new();
		history.Replace(B, replacement);
		tabs = [A, replacement, C];

		List<object> ordered = history.OrderByMostRecent(tabs, current: C);

		Assert.Equal([C, replacement, A], ordered);
	}
}
