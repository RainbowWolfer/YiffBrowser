using Newtonsoft.Json;
using System.Collections.ObjectModel;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Tests;

public class TabGroupTests {
	private sealed class FakeTab(string id, string? groupId = null, bool collapsed = false) {
		public string Id { get; } = id;
		public string? GroupId { get; set; } = groupId;
		public bool IsCollapsed { get; set; } = collapsed;
		public override string ToString() => $"{Id}({GroupId ?? "-"})";
	}

	[Fact]
	public void GroupTabs_GathersNonAdjacentTargetsContiguouslyAtEarliestIndex() {
		FakeTab a = new("A");
		FakeTab b = new("B");
		FakeTab c = new("C");
		FakeTab d = new("D");
		FakeTab e = new("E");
		ObservableCollection<FakeTab> tabs = [a, b, c, d, e];

		TabGroupLayoutHelper.GroupTabs(tabs, [d, b], "g1", t => t.GroupId, (t, g) => t.GroupId = g);

		Assert.Equal(["A", "B", "D", "C", "E"], tabs.Select(t => t.Id).ToArray());
		Assert.Null(a.GroupId);
		Assert.Equal("g1", b.GroupId);
		Assert.Equal("g1", d.GroupId);
		Assert.Null(c.GroupId);
		Assert.Null(e.GroupId);

		(bool IsFirst, bool IsLast)[] spans = TabGroupLayoutHelper.ComputeGroupSpans(tabs, t => t.GroupId);
		Assert.Equal((false, false), spans[0]);
		Assert.Equal((true, false), spans[1]);
		Assert.Equal((false, true), spans[2]);
		Assert.Equal((false, false), spans[3]);
	}

	[Fact]
	public void AddTabsToExistingGroup_AppendsToEndOfGroupContiguousSlice() {
		FakeTab a = new("A", "g1");
		FakeTab b = new("B", "g1");
		FakeTab c = new("C");
		FakeTab d = new("D");
		ObservableCollection<FakeTab> tabs = [a, b, c, d];

		TabGroupLayoutHelper.AddTabsToExistingGroup(tabs, [d], "g1", t => t.GroupId, (t, g) => t.GroupId = g);

		Assert.Equal(["A", "B", "D", "C"], tabs.Select(t => t.Id).ToArray());
		Assert.Equal("g1", d.GroupId);
	}

	[Fact]
	public void RemoveMiddleTabFromGroup_KeepsRemainingGroupContiguous() {
		FakeTab a = new("A", "g1");
		FakeTab b = new("B", "g1");
		FakeTab c = new("C", "g1");
		FakeTab d = new("D");
		ObservableCollection<FakeTab> tabs = [a, b, c, d];

		TabGroupLayoutHelper.RemoveTabsFromGroup(tabs, [b], t => t.GroupId, (t, g) => t.GroupId = g);

		Assert.Equal(["A", "C", "B", "D"], tabs.Select(t => t.Id).ToArray());
		Assert.Equal("g1", a.GroupId);
		Assert.Equal("g1", c.GroupId);
		Assert.Null(b.GroupId);
		Assert.Null(d.GroupId);
	}

	[Fact]
	public void MoveTabsOnDrop_InteriorDropJoinsGroup_ExteriorDropUngroups() {
		FakeTab a = new("A", "g1");
		FakeTab b = new("B", "g1");
		FakeTab c = new("C");
		FakeTab d = new("D");
		ObservableCollection<FakeTab> tabs = [a, b, c, d];

		// Drop C between A and B (rawInsertIndex = 1) -> joins g1!
		TabGroupLayoutHelper.MoveTabsOnDrop(tabs, [c], rawInsertIndex: 1, t => t.GroupId, (t, g) => t.GroupId = g);
		Assert.Equal(["A", "C", "B", "D"], tabs.Select(t => t.Id).ToArray());
		Assert.Equal("g1", c.GroupId);

		// Drag C out to end (rawInsertIndex = 4) -> ungroups!
		TabGroupLayoutHelper.MoveTabsOnDrop(tabs, [c], rawInsertIndex: 4, t => t.GroupId, (t, g) => t.GroupId = g);
		Assert.Equal(["A", "B", "D", "C"], tabs.Select(t => t.Id).ToArray());
		Assert.Null(c.GroupId);
	}

	[Fact]
	public void MoveTabsOnDrop_ExplicitGroupId_MovesIntoTargetSectionOrUngroups() {
		FakeTab a = new("A", "g1");
		FakeTab b = new("B", "g2");
		FakeTab c = new("C");
		ObservableCollection<FakeTab> tabs = [a, b, c];

		// Drop C into g1 explicitly
		TabGroupLayoutHelper.MoveTabsOnDrop(tabs, [c], rawInsertIndex: 1, t => t.GroupId, (t, g) => t.GroupId = g, explicitGroupId: "g1");
		Assert.Equal(["A", "C", "B"], tabs.Select(t => t.Id).ToArray());
		Assert.Equal("g1", c.GroupId);

		// Drop A explicitly into ungrouped ("")
		TabGroupLayoutHelper.MoveTabsOnDrop(tabs, [a], rawInsertIndex: 3, t => t.GroupId, (t, g) => t.GroupId = g, explicitGroupId: "");
		Assert.Equal(["C", "B", "A"], tabs.Select(t => t.Id).ToArray());
		Assert.Null(a.GroupId);
	}

	[Fact]
	public void ChooseFallbackTabOnCollapse_UsesMruNonCollapsedTab_OrNullWhenAllCollapsed() {
		FakeTab a = new("A", "g1");
		FakeTab b = new("B", "g1");
		FakeTab c = new("C", "g2", collapsed: true);
		FakeTab d = new("D");
		FakeTab e = new("E");
		List<FakeTab> tabs = [a, b, c, d, e];

		// Active tab A is in g1; MRU has C (collapsed, skip), E (eligible -> pick E!), D
		FakeTab? fallback = TabGroupLayoutHelper.ChooseFallbackTabOnCollapse(
			tabs, a, "g1", t => t.GroupId, t => t.IsCollapsed, mruOrder: [a, c, e, d]);
		Assert.Same(e, fallback);

		// When active tab is outside g1 -> returns null (no switch needed)
		FakeTab? noSwitch = TabGroupLayoutHelper.ChooseFallbackTabOnCollapse(
			tabs, d, "g1", t => t.GroupId, t => t.IsCollapsed, mruOrder: [d, e]);
		Assert.Null(noSwitch);

		// When all other tabs are collapsed -> returns null (stay on active content)
		d.GroupId = "g2";
		d.IsCollapsed = true;
		e.GroupId = "g2";
		e.IsCollapsed = true;
		FakeTab? allCollapsed = TabGroupLayoutHelper.ChooseFallbackTabOnCollapse(
			tabs, a, "g1", t => t.GroupId, t => t.IsCollapsed, mruOrder: [a, c, d, e]);
		Assert.Null(allCollapsed);
	}

	[Fact]
	public void TabGroupItem_PropertiesAndStateRoundtrip() {
		TabGroupItem group = new(id: "grp-1", name: "Artists", colorHex: "#eab308", isCollapsed: false) {
			TabCount = 3,
		};

		Assert.Equal("Artists", group.DisplayName);
		Assert.Equal("Artists", group.PillLabel);
		Assert.Equal("#EAB308", group.ColorHex);
		Assert.Equal("3 tabs", group.CountLabel);

		group.IsCollapsed = true;
		Assert.Equal("Artists · 3", group.PillLabel);
		Assert.Equal("Expand Group", group.CollapseToggleText);

		// Empty name falls back cleanly to "Group"
		group.Name = "   ";
		Assert.Equal("Group", group.DisplayName);
		Assert.Equal("Group · 3", group.PillLabel);

		// Roundtrip through JSON ModuleSessionState
		ModuleSessionState session = new() {
			Module = "E621",
			TabGroups = [group.ToState()],
			Tabs = [
				new TabSessionState { Tags = ["fox"], GroupId = group.Id },
				new TabSessionState { Tags = ["wolf"], GroupId = null },
			],
		};

		string json = JsonConvert.SerializeObject(session);
		ModuleSessionState? restored = JsonConvert.DeserializeObject<ModuleSessionState>(json);

		Assert.NotNull(restored);
		Assert.Single(restored!.TabGroups);
		Assert.Equal("grp-1", restored.TabGroups[0].Id);
		Assert.Equal("#EAB308", restored.TabGroups[0].ColorHex);
		Assert.True(restored.TabGroups[0].IsCollapsed);
		Assert.Equal("grp-1", restored.Tabs[0].GroupId);
		Assert.Null(restored.Tabs[1].GroupId);
	}
}
