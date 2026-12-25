using DevExpress.Mvvm;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal sealed class TabGroupColorOption : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public string Name { get; }
	public string NameKey { get; }
	public string Hex { get; }
	public SolidColorBrush Brush { get; }
	public SolidColorBrush TintBrush { get; }
	public SolidColorBrush ForegroundBrush { get; }

	public string DisplayName => LocalizationService.Instance.GetString(NameKey);

	public TabGroupColorOption(string name, string nameKey, string hex) {
		Name = name;
		NameKey = nameKey;
		Hex = hex;
		Color color = TabGroupColorPalette.ParseColor(hex);
		Brush = TabGroupColorPalette.CreateFrozenBrush(color);
		TintBrush = TabGroupColorPalette.CreateFrozenBrush(Color.FromArgb(46, color.R, color.G, color.B));
		ForegroundBrush = TabGroupColorPalette.GetContrastingForeground(color);
	}

	public void RefreshLocalization() =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
}

internal static class TabGroupColorPalette {
	public const string DefaultHex = "#3B82F6";

	public static IReadOnlyList<TabGroupColorOption> Presets { get; } = [
		new("Blue", LocKeys.E621_TabGroups_Color_Blue, "#3B82F6"),
		new("Purple", LocKeys.E621_TabGroups_Color_Purple, "#8B5CF6"),
		new("Pink", LocKeys.E621_TabGroups_Color_Pink, "#EC4899"),
		new("Red", LocKeys.E621_TabGroups_Color_Red, "#EF4444"),
		new("Orange", LocKeys.E621_TabGroups_Color_Orange, "#F97316"),
		new("Yellow", LocKeys.E621_TabGroups_Color_Yellow, "#EAB308"),
		new("Green", LocKeys.E621_TabGroups_Color_Green, "#22C55E"),
		new("Cyan", LocKeys.E621_TabGroups_Color_Cyan, "#06B6D4"),
		new("Indigo", LocKeys.E621_TabGroups_Color_Indigo, "#6366F1"),
		new("Slate", LocKeys.E621_TabGroups_Color_Slate, "#64748B"),
	];

	private static readonly SolidColorBrush LightForeground = CreateFrozenBrush(Colors.White);
	private static readonly SolidColorBrush DarkForeground = CreateFrozenBrush(Color.FromRgb(0x11, 0x18, 0x27));
	private static readonly SolidColorBrush TransparentBrush = CreateFrozenBrush(Colors.Transparent);

	public static SolidColorBrush Transparent => TransparentBrush;

	public static string GetNextColorHex(int existingGroupCount) =>
		Presets[Math.Abs(existingGroupCount) % Presets.Count].Hex;

	public static string NormalizeHex(string? hex) {
		if (string.IsNullOrWhiteSpace(hex)) {
			return DefaultHex;
		}

		string trimmed = hex.Trim();
		try {
			Color c = (Color)ColorConverter.ConvertFromString(trimmed);
			return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
		} catch {
			return DefaultHex;
		}
	}

	public static Color ParseColor(string? hex) {
		try {
			if (!string.IsNullOrWhiteSpace(hex)) {
				return (Color)ColorConverter.ConvertFromString(hex.Trim());
			}
		} catch {
			// Fall back to default.
		}

		return (Color)ColorConverter.ConvertFromString(DefaultHex);
	}

	public static SolidColorBrush CreateFrozenBrush(Color color) {
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}

	public static SolidColorBrush GetContrastingForeground(Color color) {
		// Relative perceived brightness (WCAG-ish threshold tuned for saturated UI pills).
		double luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
		return luminance > 0.66 ? DarkForeground : LightForeground;
	}
}

internal sealed class TabGroupItem : BindableBase {
	public string Id { get; }

	public string Name {
		get => GetProperty(() => Name);
		set {
			string normalized = value ?? string.Empty;
			if (SetProperty(() => Name, normalized)) {
				RaisePropertyChanged(() => DisplayName);
				RaisePropertyChanged(() => PillLabel);
				RaisePropertyChanged(() => HeaderSummary);
			}
		}
	}

	public string ColorHex {
		get => GetProperty(() => ColorHex);
		set {
			string normalized = TabGroupColorPalette.NormalizeHex(value);
			if (SetProperty(() => ColorHex, normalized)) {
				RefreshBrushes();
			}
		}
	}

	public bool IsCollapsed {
		get => GetProperty(() => IsCollapsed);
		set {
			if (SetProperty(() => IsCollapsed, value)) {
				RaisePropertyChanged(() => PillLabel);
				RaisePropertyChanged(() => HeaderSummary);
				RaisePropertyChanged(() => CollapseToggleText);
			}
		}
	}

	public int TabCount {
		get => GetProperty(() => TabCount);
		set {
			int clamped = Math.Max(0, value);
			if (SetProperty(() => TabCount, clamped)) {
				RaisePropertyChanged(() => PillLabel);
				RaisePropertyChanged(() => HeaderSummary);
				RaisePropertyChanged(() => CountLabel);
			}
		}
	}

	public SolidColorBrush AccentBrush {
		get => GetProperty(() => AccentBrush);
		private set => SetProperty(() => AccentBrush, value);
	}

	public SolidColorBrush TintBrush {
		get => GetProperty(() => TintBrush);
		private set => SetProperty(() => TintBrush, value);
	}

	public SolidColorBrush PillForegroundBrush {
		get => GetProperty(() => PillForegroundBrush);
		private set => SetProperty(() => PillForegroundBrush, value);
	}

	public string DisplayName => string.IsNullOrWhiteSpace(Name)
		? LocalizationService.Instance.GetString(LocKeys.E621_TabGroups_DefaultName)
		: Name.Trim();

	public string PillLabel => IsCollapsed && TabCount > 0 ? $"{DisplayName} · {TabCount}" : DisplayName;

	public string HeaderSummary => $"{DisplayName} · {CountLabel}";

	public string CountLabel => LocalizationService.Instance.Format(LocKeys.E621_Tabs_CountFormat, TabCount);

	public string CollapseToggleText => LocalizationService.Instance.GetString(
		IsCollapsed ? LocKeys.E621_TabGroups_ExpandGroup : LocKeys.E621_TabGroups_CollapseGroup);

	public void RefreshLocalization() {
		RaisePropertyChanged(() => DisplayName);
		RaisePropertyChanged(() => PillLabel);
		RaisePropertyChanged(() => HeaderSummary);
		RaisePropertyChanged(() => CountLabel);
		RaisePropertyChanged(() => CollapseToggleText);
	}

	public TabGroupItem(string? id = null, string? name = null, string? colorHex = null, bool isCollapsed = false) {
		Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id.Trim();
		Name = name ?? string.Empty;
		ColorHex = TabGroupColorPalette.NormalizeHex(colorHex);
		IsCollapsed = isCollapsed;
		RefreshBrushes();
	}

	private void RefreshBrushes() {
		Color color = TabGroupColorPalette.ParseColor(ColorHex);
		AccentBrush = TabGroupColorPalette.CreateFrozenBrush(color);
		TintBrush = TabGroupColorPalette.CreateFrozenBrush(Color.FromArgb(46, color.R, color.G, color.B));
		PillForegroundBrush = TabGroupColorPalette.GetContrastingForeground(color);
	}

	public TabGroupState ToState() => new() {
		Id = Id,
		Name = Name,
		ColorHex = ColorHex,
		IsCollapsed = IsCollapsed,
	};

	public static TabGroupItem FromState(TabGroupState state) => new(
		id: state.Id,
		name: state.Name,
		colorHex: state.ColorHex,
		isCollapsed: state.IsCollapsed);
}

internal sealed class TabOverviewSection : BindableBase {
	public TabGroupItem? Group { get; }
	public bool IsGrouped => Group != null;
	public bool ShowSectionHeader { get; }
	public ObservableCollection<PostTabItem> Tabs { get; }

	public string Title => Group?.DisplayName ?? LocalizationService.Instance.GetString(LocKeys.E621_TabGroups_Ungrouped);
	public SolidColorBrush AccentBrush => Group?.AccentBrush ?? TabGroupColorPalette.Transparent;
	public SolidColorBrush TintBrush => Group?.TintBrush ?? TabGroupColorPalette.Transparent;
	public SolidColorBrush PillForegroundBrush => Group?.PillForegroundBrush ?? TabGroupColorPalette.Presets[0].ForegroundBrush;

	public bool IsCollapsed {
		get => GetProperty(() => IsCollapsed);
		set => SetProperty(() => IsCollapsed, value);
	}

	public string CountLabel => LocalizationService.Instance.Format(LocKeys.E621_Tabs_CountFormat, Tabs.Count);

	public TabOverviewSection(TabGroupItem? group, IEnumerable<PostTabItem> tabs, bool showSectionHeader, bool isCollapsed) {
		Group = group;
		ShowSectionHeader = showSectionHeader;
		IsCollapsed = isCollapsed;
		Tabs = new ObservableCollection<PostTabItem>(tabs);
	}

	public void RefreshFromGroup() {
		if (Group != null) {
			IsCollapsed = Group.IsCollapsed;
		}
		RaisePropertyChanged(() => Title);
		RaisePropertyChanged(() => AccentBrush);
		RaisePropertyChanged(() => TintBrush);
		RaisePropertyChanged(() => PillForegroundBrush);
		RaisePropertyChanged(() => CountLabel);
	}
}

/// <summary>Pure layout &amp; contiguity rules for browser-style tab groups (fully unit-testable without WPF UI).</summary>
internal static class TabGroupLayoutHelper {
	/// <summary>
	/// Ensures that all tabs sharing the same non-empty group id occupy a contiguous slice in <paramref name="tabs"/>,
	/// anchored at the first occurrence of each group. Relative order within each group is preserved.
	/// </summary>
	public static void EnsureContiguous<TTab>(IList<TTab> tabs, Func<TTab, string?> getGroupId) where TTab : class {
		if (tabs.Count <= 2) {
			return;
		}

		List<TTab> result = new(tabs.Count);
		HashSet<string> emittedGroups = new(StringComparer.Ordinal);

		for (int i = 0; i < tabs.Count; i++) {
			TTab item = tabs[i];
			string? gid = getGroupId(item);
			if (string.IsNullOrEmpty(gid)) {
				result.Add(item);
				continue;
			}

			if (!emittedGroups.Add(gid)) {
				continue;
			}

			for (int j = i; j < tabs.Count; j++) {
				if (string.Equals(getGroupId(tabs[j]), gid, StringComparison.Ordinal)) {
					result.Add(tabs[j]);
				}
			}
		}

		ApplyOrder(tabs, result);
	}

	/// <summary>
	/// Returns (IsFirstInGroup, IsLastInGroup) flags for each index in <paramref name="tabs"/>.
	/// Ungrouped tabs return (false, false).
	/// </summary>
	public static (bool IsFirst, bool IsLast)[] ComputeGroupSpans<TTab>(IReadOnlyList<TTab> tabs, Func<TTab, string?> getGroupId) where TTab : class {
		(bool IsFirst, bool IsLast)[] spans = new (bool, bool)[tabs.Count];
		for (int i = 0; i < tabs.Count; i++) {
			string? gid = getGroupId(tabs[i]);
			if (string.IsNullOrEmpty(gid)) {
				continue;
			}

			bool isFirst = i == 0 || !string.Equals(getGroupId(tabs[i - 1]), gid, StringComparison.Ordinal);
			bool isLast = i == tabs.Count - 1 || !string.Equals(getGroupId(tabs[i + 1]), gid, StringComparison.Ordinal);
			spans[i] = (isFirst, isLast);
		}
		return spans;
	}

	/// <summary>
	/// Assigns <paramref name="groupId"/> to <paramref name="targets"/> and gathers them contiguously at the index
	/// of the earliest target in <paramref name="tabs"/>.
	/// </summary>
	public static void GroupTabs<TTab>(
		IList<TTab> tabs,
		IReadOnlyList<TTab> targets,
		string groupId,
		Func<TTab, string?> getGroupId,
		Action<TTab, string?> setGroupId
	) where TTab : class {
		HashSet<TTab> targetSet = [.. targets.Where(tabs.Contains)];
		if (targetSet.Count == 0) {
			return;
		}

		List<TTab> orderedTargets = [];
		int anchorIndex = -1;
		for (int i = 0; i < tabs.Count; i++) {
			if (targetSet.Contains(tabs[i])) {
				if (anchorIndex < 0) {
					anchorIndex = i;
				}
				orderedTargets.Add(tabs[i]);
			}
		}

		foreach (TTab tab in orderedTargets) {
			setGroupId(tab, groupId);
		}

		List<TTab> remaining = tabs.Where(t => !targetSet.Contains(t)).ToList();
		int insertAt = Math.Clamp(anchorIndex, 0, remaining.Count);
		remaining.InsertRange(insertAt, orderedTargets);
		EnsureContiguous(remaining, getGroupId);
		ApplyOrder(tabs, remaining);
	}

	/// <summary>
	/// Adds <paramref name="targets"/> to an existing group <paramref name="targetGroupId"/>, placing newly added
	/// tabs right after the group's last current member.
	/// </summary>
	public static void AddTabsToExistingGroup<TTab>(
		IList<TTab> tabs,
		IReadOnlyList<TTab> targets,
		string targetGroupId,
		Func<TTab, string?> getGroupId,
		Action<TTab, string?> setGroupId
	) where TTab : class {
		List<TTab> toMove = targets
			.Where(t => tabs.Contains(t) && !string.Equals(getGroupId(t), targetGroupId, StringComparison.Ordinal))
			.Distinct()
			.ToList();
		if (toMove.Count == 0) {
			return;
		}

		HashSet<TTab> moveSet = [.. toMove];
		List<TTab> orderedMove = tabs.Where(moveSet.Contains).ToList();
		List<TTab> remaining = tabs.Where(t => !moveSet.Contains(t)).ToList();

		int lastInGroup = -1;
		for (int i = 0; i < remaining.Count; i++) {
			if (string.Equals(getGroupId(remaining[i]), targetGroupId, StringComparison.Ordinal)) {
				lastInGroup = i;
			}
		}

		foreach (TTab tab in orderedMove) {
			setGroupId(tab, targetGroupId);
		}

		int insertAt = lastInGroup >= 0 ? lastInGroup + 1 : remaining.Count;
		remaining.InsertRange(insertAt, orderedMove);
		EnsureContiguous(remaining, getGroupId);
		ApplyOrder(tabs, remaining);
	}

	/// <summary>
	/// Removes <paramref name="targets"/> from their groups. If removing a middle tab would split a group,
	/// the ungrouped tab is placed immediately after that group's remaining members so the group stays contiguous.
	/// </summary>
	public static void RemoveTabsFromGroup<TTab>(
		IList<TTab> tabs,
		IReadOnlyList<TTab> targets,
		Func<TTab, string?> getGroupId,
		Action<TTab, string?> setGroupId
	) where TTab : class {
		List<TTab> valid = targets.Where(t => tabs.Contains(t) && !string.IsNullOrEmpty(getGroupId(t))).Distinct().ToList();
		if (valid.Count == 0) {
			return;
		}

		// Record original group of each removed tab so if it sat inside a group, we move it cleanly past the group tail.
		Dictionary<TTab, string> priorGroups = [];
		foreach (TTab tab in valid) {
			priorGroups[tab] = getGroupId(tab)!;
			setGroupId(tab, null);
		}

		// EnsureContiguous pulls remaining members of each split group together anchored at the group's first member,
		// which naturally shifts any ungrouped middle tab to right after the group's last member!
		EnsureContiguous(tabs, getGroupId);
	}

	/// <summary>
	/// Handles drag-and-drop reordering of <paramref name="dragged"/> to <paramref name="rawInsertIndex"/> in <paramref name="tabs"/>.
	/// Automatically joins a group when dropped inside its contiguous block or when <paramref name="explicitGroupId"/> is specified
	/// (pass <c>""</c> to force ungrouped, <c>null</c> to infer from drop neighbors).
	/// </summary>
	public static void MoveTabsOnDrop<TTab>(
		IList<TTab> tabs,
		IReadOnlyList<TTab> dragged,
		int rawInsertIndex,
		Func<TTab, string?> getGroupId,
		Action<TTab, string?> setGroupId,
		string? explicitGroupId = null,
		bool joinAdjacentGroupIfInterior = true
	) where TTab : class {
		HashSet<TTab> dragSet = [.. dragged.Where(tabs.Contains)];
		if (dragSet.Count == 0) {
			return;
		}

		List<TTab> orderedDragged = tabs.Where(dragSet.Contains).ToList();
		int adjustedInsert = Math.Clamp(rawInsertIndex, 0, tabs.Count);
		int removedBefore = 0;
		for (int i = 0; i < adjustedInsert && i < tabs.Count; i++) {
			if (dragSet.Contains(tabs[i])) {
				removedBefore++;
			}
		}

		List<TTab> remaining = tabs.Where(t => !dragSet.Contains(t)).ToList();
		int insertIndex = Math.Clamp(adjustedInsert - removedBefore, 0, remaining.Count);

		string? targetGroupId;
		if (explicitGroupId != null) {
			targetGroupId = explicitGroupId.Length == 0 ? null : explicitGroupId;
		} else {
			string? leftGroup = insertIndex > 0 ? getGroupId(remaining[insertIndex - 1]) : null;
			string? rightGroup = insertIndex < remaining.Count ? getGroupId(remaining[insertIndex]) : null;

			if (joinAdjacentGroupIfInterior && !string.IsNullOrEmpty(leftGroup) && string.Equals(leftGroup, rightGroup, StringComparison.Ordinal)) {
				// Dropped strictly between two tabs of the same group -> join that group.
				targetGroupId = leftGroup;
			} else {
				// Dropped outside any group interior -> ungroup.
				targetGroupId = null;
			}
		}

		foreach (TTab tab in orderedDragged) {
			setGroupId(tab, targetGroupId);
		}

		remaining.InsertRange(insertIndex, orderedDragged);
		EnsureContiguous(remaining, getGroupId);
		ApplyOrder(tabs, remaining);
	}

	/// <summary>
	/// Chrome/Edge collapse behavior: when collapsing a group containing the active tab, picks the most recently
	/// used non-collapsed tab outside the collapsing group; returns <c>null</c> if no switch is needed or no
	/// non-collapsed tab exists (in which case the active tab stays displayed while headers collapse).
	/// </summary>
	public static TTab? ChooseFallbackTabOnCollapse<TTab>(
		IReadOnlyList<TTab> tabs,
		TTab? activeTab,
		string collapsingGroupId,
		Func<TTab, string?> getGroupId,
		Func<TTab, bool> isTabCollapsed,
		IReadOnlyList<TTab> mruOrder
	) where TTab : class {
		if (activeTab == null || !string.Equals(getGroupId(activeTab), collapsingGroupId, StringComparison.Ordinal)) {
			return null;
		}

		bool IsEligible(TTab candidate) =>
			!ReferenceEquals(candidate, activeTab) &&
			!string.Equals(getGroupId(candidate), collapsingGroupId, StringComparison.Ordinal) &&
			!isTabCollapsed(candidate);

		HashSet<TTab> validTabs = [.. tabs];
		foreach (TTab candidate in mruOrder) {
			if (validTabs.Contains(candidate) && IsEligible(candidate)) {
				return candidate;
			}
		}

		int activeIndex = -1;
		for (int i = 0; i < tabs.Count; i++) {
			if (ReferenceEquals(tabs[i], activeTab)) {
				activeIndex = i;
				break;
			}
		}

		for (int i = Math.Max(0, activeIndex + 1); i < tabs.Count; i++) {
			if (IsEligible(tabs[i])) {
				return tabs[i];
			}
		}

		for (int i = Math.Min(tabs.Count - 1, activeIndex - 1); i >= 0; i--) {
			if (IsEligible(tabs[i])) {
				return tabs[i];
			}
		}

		return null;
	}

	private static void ApplyOrder<TTab>(IList<TTab> target, List<TTab> desired) where TTab : class {
		if (target.Count != desired.Count) {
			return;
		}

		bool identical = true;
		for (int i = 0; i < desired.Count; i++) {
			if (!ReferenceEquals(target[i], desired[i])) {
				identical = false;
				break;
			}
		}

		if (identical) {
			return;
		}

		if (target is ObservableCollection<TTab> observable) {
			for (int i = 0; i < desired.Count; i++) {
				if (ReferenceEquals(observable[i], desired[i])) {
					continue;
				}
				int currentIdx = observable.IndexOf(desired[i]);
				if (currentIdx >= 0 && currentIdx != i) {
					observable.Move(currentIdx, i);
				}
			}
		} else {
			for (int i = 0; i < desired.Count; i++) {
				target[i] = desired[i];
			}
		}
	}
}
