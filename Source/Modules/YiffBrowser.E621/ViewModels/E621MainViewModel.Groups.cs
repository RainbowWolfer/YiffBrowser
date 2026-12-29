using DevExpress.Mvvm;
using GongSolutions.Wpf.DragDrop;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.ViewModels;

internal partial class E621MainViewModel {
	public ObservableCollection<TabGroupItem> TabGroups { get; } = [];

	public ObservableCollection<TabOverviewSection> TabOverviewSections { get; } = [];

	public string TabOverviewFilterText {
		get => GetProperty(() => TabOverviewFilterText) ?? string.Empty;
		set {
			string next = value ?? string.Empty;
			if (SetProperty(() => TabOverviewFilterText, next)) {
				RebuildTabOverviewSections();
			}
		}
	}

	public bool IsTabOverviewEmpty => Tabs.Count == 0;

	public bool HasNoTabOverviewMatches => Tabs.Count > 0 && TabOverviewSections.Count == 0;

	public IReadOnlyList<TabGroupColorOption> TabGroupColorPresets => TabGroupColorPalette.Presets;

	public IDropTarget TabDropHandler { get; private set; } = null!;

	internal event Action<TabGroupItem>? GroupEditorRequested;

	private bool isSyncingGroups;
	private bool suppressAutoExpandGroup;
	private bool isUngroupedOverviewCollapsed;

	private DelegateCommand<TabGroupItem>? toggleGroupCollapsedCommand;
	public ICommand ToggleGroupCollapsedCommand => toggleGroupCollapsedCommand ??= new DelegateCommand<TabGroupItem>(ToggleGroupCollapsed, g => g != null);

	private DelegateCommand<TabGroupItem>? newTabInGroupCommand;
	public ICommand NewTabInGroupCommand => newTabInGroupCommand ??= new DelegateCommand<TabGroupItem>(NewTabInGroup, g => g != null);

	private DelegateCommand<TabGroupItem>? ungroupCommand;
	public ICommand UngroupCommand => ungroupCommand ??= new DelegateCommand<TabGroupItem>(Ungroup, g => g != null);

	private DelegateCommand<TabGroupItem>? closeGroupCommand;
	public ICommand CloseGroupCommand => closeGroupCommand ??= new DelegateCommand<TabGroupItem>(CloseGroup, g => g != null);

	private DelegateCommand<TabGroupItem>? requestEditGroupCommand;
	public ICommand RequestEditGroupCommand => requestEditGroupCommand ??= new DelegateCommand<TabGroupItem>(g => {
		if (g != null) {
			GroupEditorRequested?.Invoke(g);
		}
	}, g => g != null);

	private DelegateCommand<TabOverviewSection>? toggleOverviewSectionCommand;
	public ICommand ToggleOverviewSectionCommand => toggleOverviewSectionCommand ??= new DelegateCommand<TabOverviewSection>(ToggleOverviewSectionCollapsed, s => s != null);

	public IReadOnlyList<PostTabItem> GetTabsInGroup(TabGroupItem? group) {
		if (group == null) {
			return [];
		}

		return Tabs.Where(t => ReferenceEquals(t.Group, group)).ToList();
	}

	public TabGroupItem? CreateGroupFromTabs(IReadOnlyList<PostTabItem> targets, string? name = null, string? colorHex = null, bool openEditor = true) {
		List<PostTabItem> valid = targets.Where(t => t != null && Tabs.Contains(t)).Distinct().ToList();
		if (valid.Count == 0) {
			return null;
		}

		TabGroupItem group = new(
			name: name ?? string.Empty,
			colorHex: colorHex ?? TabGroupColorPalette.GetNextColorHex(TabGroups.Count));
		TabGroups.Add(group);

		Dictionary<string, TabGroupItem> lookup = BuildGroupLookup();
		PostTabItem? activeBefore = ActiveTab;

		RunGroupMutation(() => {
			TabGroupLayoutHelper.GroupTabs(
				Tabs,
				valid,
				group.Id,
				t => t.Group?.Id,
				(t, gid) => t.Group = ResolveGroup(gid, lookup));
		}, activeBefore);

		if (openEditor) {
			GroupEditorRequested?.Invoke(group);
		}

		return group;
	}

	public void AddTabsToGroup(IReadOnlyList<PostTabItem> targets, TabGroupItem group) {
		if (group == null || !TabGroups.Contains(group)) {
			return;
		}

		List<PostTabItem> valid = targets.Where(t => t != null && Tabs.Contains(t)).Distinct().ToList();
		if (valid.Count == 0) {
			return;
		}

		Dictionary<string, TabGroupItem> lookup = BuildGroupLookup();
		PostTabItem? activeBefore = ActiveTab;

		RunGroupMutation(() => {
			TabGroupLayoutHelper.AddTabsToExistingGroup(
				Tabs,
				valid,
				group.Id,
				t => t.Group?.Id,
				(t, gid) => t.Group = ResolveGroup(gid, lookup));
		}, activeBefore);
	}

	public void RemoveTabsFromGroup(IReadOnlyList<PostTabItem> targets) {
		List<PostTabItem> valid = targets.Where(t => t != null && Tabs.Contains(t) && t.Group != null).Distinct().ToList();
		if (valid.Count == 0) {
			return;
		}

		Dictionary<string, TabGroupItem> lookup = BuildGroupLookup();
		PostTabItem? activeBefore = ActiveTab;

		RunGroupMutation(() => {
			TabGroupLayoutHelper.RemoveTabsFromGroup(
				Tabs,
				valid,
				t => t.Group?.Id,
				(t, gid) => t.Group = ResolveGroup(gid, lookup));
		}, activeBefore);
	}

	public void ToggleGroupCollapsed(TabGroupItem group) {
		if (group == null) {
			return;
		}

		SetGroupCollapsed(group, !group.IsCollapsed);
	}

	public void SetGroupCollapsed(TabGroupItem group, bool collapsed) {
		if (group == null || group.IsCollapsed == collapsed) {
			return;
		}

		if (collapsed) {
			PostTabItem? active = ActiveTab;
			List<PostTabItem> mru = tabActivationHistory.OrderByMostRecent(Tabs, active);
			PostTabItem? fallback = TabGroupLayoutHelper.ChooseFallbackTabOnCollapse(
				Tabs,
				active,
				group.Id,
				t => t.Group?.Id,
				t => t.Group is { IsCollapsed: true },
				mru);

			group.IsCollapsed = true;

			if (fallback != null) {
				int fallbackIndex = Tabs.IndexOf(fallback);
				if (fallbackIndex >= 0 && fallbackIndex != TabSelectedIndex) {
					suppressAutoExpandGroup = true;
					try {
						TabSelectedIndex = fallbackIndex;
					} finally {
						suppressAutoExpandGroup = false;
					}
				}
			}
		} else {
			group.IsCollapsed = false;
		}

		SyncGroupLayoutAndSections(scheduleSave: true);
	}

	public void EnsureGroupExpandedForTab(PostTabItem? tab) {
		if (tab?.Group is { IsCollapsed: true } group) {
			group.IsCollapsed = false;
			SyncGroupLayoutAndSections(scheduleSave: true);
		}
	}

	public void ActivateTabFromGroupPreview(PostTabItem tab) {
		if (tab == null) {
			return;
		}

		int index = Tabs.IndexOf(tab);
		if (index < 0) {
			return;
		}

		if (tab.Group is { IsCollapsed: true } group) {
			group.IsCollapsed = false;
			SyncGroupLayoutAndSections(scheduleSave: true);
		}

		if (IsTabOverviewVisible) {
			IsTabsManageSelecting = false;
			ShowTabsManage = false;
		}

		TabSelectedIndex = index;
	}

	public void NewTabInGroup(TabGroupItem group) {
		if (group == null || !TabGroups.Contains(group)) {
			return;
		}

		PostTabItem? lastInGroup = Tabs.LastOrDefault(t => ReferenceEquals(t.Group, group));
		PostTabItem newTab = CreateTabItem([]);
		newTab.Group = group;

		if (group.IsCollapsed) {
			group.IsCollapsed = false;
		}

		if (lastInGroup != null) {
			InsertTabAdjacent(lastInGroup, newTab, activate: true);
		} else {
			Tabs.Add(newTab);
			TabSelectedIndex = Tabs.Count - 1;
		}
	}

	public void Ungroup(TabGroupItem group) {
		if (group == null) {
			return;
		}

		List<PostTabItem> members = GetTabsInGroup(group).ToList();
		foreach (PostTabItem tab in members) {
			tab.Group = null;
		}

		TabGroups.Remove(group);
		SyncGroupLayoutAndSections(scheduleSave: true);
	}

	public void CloseGroup(TabGroupItem group) {
		if (group == null) {
			return;
		}

		List<PostTabItem> members = GetTabsInGroup(group).ToList();
		if (members.Count == 0) {
			TabGroups.Remove(group);
			SyncGroupLayoutAndSections(scheduleSave: true);
			return;
		}

		RequestCloseTabs(members, confirmSingle: false);
	}

	public void RenameGroup(TabGroupItem group, string newName) {
		if (group == null) {
			return;
		}

		group.Name = newName ?? string.Empty;
		RefreshOverviewSectionMetadata(group);
		ScheduleSessionSave();
	}

	public void SetGroupColor(TabGroupItem group, string colorHex) {
		if (group == null) {
			return;
		}

		group.ColorHex = colorHex;
		RefreshOverviewSectionMetadata(group);
		ScheduleSessionSave();
	}

	private void ToggleOverviewSectionCollapsed(TabOverviewSection section) {
		if (section == null) {
			return;
		}

		if (section.Group != null) {
			ToggleGroupCollapsed(section.Group);
		} else {
			isUngroupedOverviewCollapsed = !isUngroupedOverviewCollapsed;
			section.IsCollapsed = isUngroupedOverviewCollapsed;
		}
	}

	private void RefreshOverviewSectionMetadata(TabGroupItem group) {
		foreach (TabOverviewSection section in TabOverviewSections) {
			if (ReferenceEquals(section.Group, group)) {
				section.RefreshFromGroup();
			}
		}
	}

	internal void HandleTabStripDrop(IReadOnlyList<PostTabItem> dragged, int rawInsertIndex, TabGroupItem? explicitGroup = null, bool forceUngroup = false) {
		if (dragged.Count == 0) {
			return;
		}

		Dictionary<string, TabGroupItem> lookup = BuildGroupLookup();
		PostTabItem? activeBefore = !IsTabOverviewVisible && dragged.Count == 1
			? dragged[0]
			: ActiveTab;
		string? explicitGroupId = forceUngroup
			? string.Empty
			: explicitGroup?.Id;

		RunGroupMutation(() => {
			TabGroupLayoutHelper.MoveTabsOnDrop(
				Tabs,
				dragged,
				rawInsertIndex,
				t => t.Group?.Id,
				(t, gid) => t.Group = ResolveGroup(gid, lookup),
				explicitGroupId: explicitGroupId);
		}, activeBefore);

		if (explicitGroup is { IsCollapsed: true } && dragged.Any(t => ReferenceEquals(t, ActiveTab))) {
			EnsureGroupExpandedForTab(ActiveTab);
		}
	}

	private void RunGroupMutation(Action mutation, PostTabItem? activeTabToPreserve) {
		bool previousSuppressHistory = suppressTabHistory;
		bool previousSuppressExpand = suppressAutoExpandGroup;
		suppressTabHistory = true;
		suppressAutoExpandGroup = true;
		isSyncingGroups = true;
		try {
			mutation();
			if (activeTabToPreserve != null) {
				int newActiveIdx = Tabs.IndexOf(activeTabToPreserve);
				if (newActiveIdx >= 0 && newActiveIdx != TabSelectedIndex) {
					TabSelectedIndex = newActiveIdx;
				}
			}
		} finally {
			isSyncingGroups = false;
			suppressAutoExpandGroup = previousSuppressExpand;
			suppressTabHistory = previousSuppressHistory;
		}

		SyncGroupLayoutAndSections(scheduleSave: true);
	}

	internal void SyncGroupLayoutAndSections(bool scheduleSave = true) {
		if (isSyncingGroups) {
			return;
		}

		isSyncingGroups = true;
		try {
			// Ensure every group referenced by a live tab is registered in TabGroups.
			foreach (PostTabItem tab in Tabs) {
				if (tab.Group != null && !TabGroups.Contains(tab.Group)) {
					TabGroups.Add(tab.Group);
				}
			}

			// Count members per group and prune empty groups.
			Dictionary<TabGroupItem, int> counts = [];
			foreach (PostTabItem tab in Tabs) {
				if (tab.Group is { } grp) {
					counts[grp] = counts.GetValueOrDefault(grp) + 1;
				}
			}

			for (int i = TabGroups.Count - 1; i >= 0; i--) {
				TabGroupItem grp = TabGroups[i];
				int count = counts.GetValueOrDefault(grp);
				grp.TabCount = count;
				if (count == 0) {
					TabGroups.RemoveAt(i);
				}
			}

			// Ensure contiguity in case external operations modified Tabs directly.
			if (TabGroups.Count > 0) {
				PostTabItem? activeBefore = ActiveTab;
				bool prevSuppress = suppressTabHistory;
				bool prevExpand = suppressAutoExpandGroup;
				suppressTabHistory = true;
				suppressAutoExpandGroup = true;
				try {
					TabGroupLayoutHelper.EnsureContiguous(Tabs, t => t.Group?.Id);
					if (activeBefore != null) {
						int idx = Tabs.IndexOf(activeBefore);
						if (idx >= 0 && idx != TabSelectedIndex) {
							TabSelectedIndex = idx;
						}
					}
				} finally {
					suppressAutoExpandGroup = prevExpand;
					suppressTabHistory = prevSuppress;
				}
			}

			// Update IsFirstInGroup / IsLastInGroup flags on every tab.
			(bool IsFirst, bool IsLast)[] spans = TabGroupLayoutHelper.ComputeGroupSpans(Tabs, t => t.Group?.Id);
			for (int i = 0; i < Tabs.Count; i++) {
				Tabs[i].RefreshGroupVisualState(spans[i].IsFirst, spans[i].IsLast);
			}

			RebuildTabOverviewSections();
		} finally {
			isSyncingGroups = false;
		}

		if (scheduleSave && !isRestoringSession) {
			ScheduleSessionSave();
		}
	}

	private void RebuildTabOverviewSections() {
		TabOverviewSections.Clear();
		if (Tabs.Count == 0) {
			RaisePropertyChanged(() => IsTabOverviewEmpty);
			RaisePropertyChanged(() => HasNoTabOverviewMatches);
			return;
		}

		string filter = TabOverviewFilterText.Trim();
		bool hasFilter = filter.Length > 0;
		bool hasAnyGroups = TabGroups.Count > 0;
		List<TabGroupItem> orderedGroups = [];
		HashSet<TabGroupItem> seenGroups = [];
		List<PostTabItem> ungrouped = [];

		foreach (PostTabItem tab in Tabs) {
			if (tab.Group is { } grp) {
				if (seenGroups.Add(grp)) {
					orderedGroups.Add(grp);
				}
			} else if (!hasFilter || MatchesOverviewFilter(tab, filter)) {
				ungrouped.Add(tab);
			}
		}

		foreach (TabGroupItem grp in orderedGroups) {
			List<PostTabItem> members = Tabs
				.Where(t => ReferenceEquals(t.Group, grp) && (!hasFilter || MatchesOverviewFilter(t, filter)))
				.ToList();
			if (members.Count > 0) {
				TabOverviewSections.Add(new TabOverviewSection(
					group: grp,
					tabs: members,
					showSectionHeader: true,
					isCollapsed: !hasFilter && grp.IsCollapsed));
			}
		}

		if (ungrouped.Count > 0) {
			TabOverviewSections.Add(new TabOverviewSection(
				group: null,
				tabs: ungrouped,
				showSectionHeader: hasAnyGroups,
				isCollapsed: !hasFilter && hasAnyGroups && isUngroupedOverviewCollapsed));
		}

		RaisePropertyChanged(() => IsTabOverviewEmpty);
		RaisePropertyChanged(() => HasNoTabOverviewMatches);
	}

	internal static bool MatchesOverviewFilter(PostTabItem tab, string? query) {
		if (string.IsNullOrWhiteSpace(query)) {
			return true;
		}

		string[] tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (tokens.Length == 0) {
			return true;
		}

		string tagsJoined = tab.Tags is { Length: > 0 } ? string.Join(" ", tab.Tags) : string.Empty;
		string groupName = tab.Group?.DisplayName ?? string.Empty;
		string customTitle = tab.CustomTitle ?? string.Empty;
		string poolName = tab.Pool?.Name ?? string.Empty;
		string setName = tab.PostSet?.DisplayName ?? string.Empty;
		string pageLabel = $"p{tab.CurrentPage} p.{tab.CurrentPage}";

		foreach (string token in tokens) {
			bool hit = tab.Title.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| tagsJoined.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| groupName.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| customTitle.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| poolName.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| setName.Contains(token, StringComparison.OrdinalIgnoreCase)
				|| pageLabel.Contains(token, StringComparison.OrdinalIgnoreCase);
			if (!hit) {
				return false;
			}
		}

		return true;
	}

	private Dictionary<string, TabGroupItem> BuildGroupLookup() {
		Dictionary<string, TabGroupItem> map = new(StringComparer.Ordinal);
		foreach (TabGroupItem g in TabGroups) {
			map[g.Id] = g;
		}
		return map;
	}

	private static TabGroupItem? ResolveGroup(string? groupId, Dictionary<string, TabGroupItem> lookup) =>
		!string.IsNullOrEmpty(groupId) && lookup.TryGetValue(groupId, out TabGroupItem? found) ? found : null;

	internal List<PostTabItem> ResolveOverviewOrBarTargets(PostTabItem item) {
		if (IsTabsManageSelecting && item.IsManageSelected) {
			return Tabs.Where(t => t.IsManageSelected).ToList();
		}

		return ResolveTabBarTargets(item);
	}

	private sealed class TabStripDropHandler(E621MainViewModel vm) : IDropTarget {
		public void DragOver(IDropInfo dropInfo) {
			List<PostTabItem> dragged = ExtractDraggedTabs(dropInfo);
			if (dragged.Count == 0) {
				dropInfo.Effects = DragDropEffects.None;
				return;
			}

			dropInfo.Effects = DragDropEffects.Move;
			if (dropInfo.VisualTarget is FrameworkElement fe && fe.DataContext is TabOverviewSection) {
				dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
			} else if (IsHoveringGroupPill(dropInfo)) {
				dropInfo.DropTargetAdorner = DropTargetAdorners.Highlight;
			} else {
				dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
			}
		}

		public void Drop(IDropInfo dropInfo) {
			List<PostTabItem> dragged = ExtractDraggedTabs(dropInfo);
			if (dragged.Count == 0) {
				return;
			}

			// Case 1: Dropped into a TabOverviewSection's inner ItemsControl or section header.
			if (dropInfo.VisualTarget is FrameworkElement fe && fe.DataContext is TabOverviewSection section) {
				int rawIndex = ComputeRawIndexInOverviewSection(section, dropInfo);
				if (section.Group != null) {
					vm.HandleTabStripDrop(dragged, rawIndex, explicitGroup: section.Group);
				} else {
					vm.HandleTabStripDrop(dragged, rawIndex, forceUngroup: true);
				}
				return;
			}

			// Case 2: Dropped directly onto a collapsed or expanded Group Pill in TabControlEx -> join that group!
			if (dropInfo.TargetItem is PostTabItem pillOwner && pillOwner.Group != null && IsHoveringGroupPill(dropInfo)) {
				vm.AddTabsToGroup(dragged, pillOwner.Group);
				return;
			}

			// Case 3: Standard TabControlEx tab strip drop.
			int insertIndex = dropInfo.InsertIndex;
			// If dropping onto the right half of a grouped tab that is the last tab of a group, let left/right neighbor check decide;
			// if dropping onto an expanded grouped tab's body (not its pill), insert naturally:
			vm.HandleTabStripDrop(dragged, insertIndex);
		}

		private int ComputeRawIndexInOverviewSection(TabOverviewSection section, IDropInfo dropInfo) {
			if (section.Tabs.Count == 0) {
				return vm.Tabs.Count;
			}

			int localIndex = Math.Clamp(dropInfo.InsertIndex, 0, section.Tabs.Count);
			if (localIndex < section.Tabs.Count) {
				int idx = vm.Tabs.IndexOf(section.Tabs[localIndex]);
				return idx >= 0 ? idx : vm.Tabs.Count;
			}

			int lastIdx = vm.Tabs.IndexOf(section.Tabs[^1]);
			return lastIdx >= 0 ? lastIdx + 1 : vm.Tabs.Count;
		}

		private List<PostTabItem> ExtractDraggedTabs(IDropInfo dropInfo) {
			if (dropInfo.Data is PostTabItem single) {
				if (vm.Tabs.Contains(single)) {
					return vm.ResolveOverviewOrBarTargets(single);
				}
				return [];
			}

			if (dropInfo.Data is IEnumerable<object> many) {
				return many.OfType<PostTabItem>().Where(vm.Tabs.Contains).Distinct().ToList();
			}

			return [];
		}

		private static bool IsHoveringGroupPill(IDropInfo dropInfo) {
			if (dropInfo.VisualTargetItem is not DependencyObject container) {
				return false;
			}

			if (container is UIElement ui && dropInfo.DropPosition != default) {
				Point rel = dropInfo.DropPosition;
				if (dropInfo.VisualTarget is Visual rootVisual && ui.IsDescendantOf(rootVisual)) {
					HitTestResult? hit = VisualTreeHelper.HitTest(rootVisual, rel);
					DependencyObject? current = hit?.VisualHit;
					while (current != null && !ReferenceEquals(current, rootVisual)) {
						if (current is FrameworkElement f && (f.Name == "PART_GroupPill" || Equals(f.Tag, "TabGroupPill"))) {
							return true;
						}
						current = VisualTreeHelper.GetParent(current);
					}
				}
			}

			return false;
		}
	}
}
