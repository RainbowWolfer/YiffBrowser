using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.ViewModels;

public sealed class ShortcutScopeGroupViewModel : BindableBase {
	private readonly Action<ShortcutScope, bool>? onExpandedChanged;
	private bool suppressExpandedCallback;

	public ShortcutScope Scope { get; }
	public IconNameEnum Icon { get; }
	public ObservableCollection<ShortcutEditorItemViewModel> Items { get; } = [];

	public string ScopeName {
		get => GetProperty(() => ScopeName);
		private set => SetProperty(() => ScopeName, value);
	}

	public bool IsExpanded {
		get => GetProperty(() => IsExpanded);
		set {
			if (SetProperty(() => IsExpanded, value) && !suppressExpandedCallback) {
				onExpandedChanged?.Invoke(Scope, value);
			}
		}
	}

	public int Count => Items.Count;

	public int ConflictCount {
		get => GetProperty(() => ConflictCount);
		private set {
			if (SetProperty(() => ConflictCount, value)) {
				RaisePropertyChanged(nameof(HasConflicts));
				RaisePropertyChanged(nameof(ConflictBadgeText));
			}
		}
	}

	public bool HasConflicts => ConflictCount > 0;

	public string ConflictBadgeText => ConflictCount > 0
		? LocalizationService.Instance.FormatNamed(LocKeys.Settings_Shortcuts_GroupConflicts, ("count", ConflictCount))
		: string.Empty;

	public ShortcutScopeGroupViewModel(
		ShortcutScope scope,
		bool initialExpanded,
		Action<ShortcutScope, bool>? onExpandedChanged = null) {
		Scope = scope;
		Icon = ResolveScopeIcon(scope);
		this.onExpandedChanged = onExpandedChanged;
		ScopeName = ShortcutScopeFilterOption.ResolveDisplayName(scope);

		suppressExpandedCallback = true;
		IsExpanded = initialExpanded;
		suppressExpandedCallback = false;
	}

	public void RefreshCounts() {
		RaisePropertyChanged(nameof(Count));
		ConflictCount = Items.Count(static item => item.HasAnyConflict);
	}

	public void RefreshLocalization() {
		ScopeName = ShortcutScopeFilterOption.ResolveDisplayName(Scope);
		RaisePropertyChanged(nameof(ConflictBadgeText));
	}

	public static IconNameEnum ResolveScopeIcon(ShortcutScope scope) => scope switch {
		ShortcutScope.Navigation => IconNameEnum.Target_Regular,
		ShortcutScope.Global => IconNameEnum.Globe_Regular,
		ShortcutScope.PostsGrid => IconNameEnum.Grid_Regular,
		ShortcutScope.PostDetail => IconNameEnum.Document_Regular,
		ShortcutScope.ImageViewer => IconNameEnum.Image_Regular,
		ShortcutScope.VideoPlayer => IconNameEnum.Video_Regular,
		ShortcutScope.RelationsGraph => IconNameEnum.Organization_Regular,
		_ => IconNameEnum.Settings_Regular,
	};
}

public sealed class ShortcutScopeFilterOption : BindableBase {
	public ShortcutScope? Scope { get; }

	public string DisplayName {
		get => GetProperty(() => DisplayName);
		private set => SetProperty(() => DisplayName, value);
	}

	public ShortcutScopeFilterOption(ShortcutScope? scope) {
		Scope = scope;
		DisplayName = ResolveDisplayName(scope);
	}

	public void RefreshDisplay() => DisplayName = ResolveDisplayName(Scope);

	public override string ToString() => DisplayName;

	public static string ResolveDisplayName(ShortcutScope? scope) =>
		scope.HasValue
			? LocalizationService.Instance.GetString($"Shortcut.Scope.{scope.Value}")
			: LocalizationService.Instance.GetString(LocKeys.Shortcut_Scope_All);
}

public sealed class ShortcutEditorItemViewModel : BindableBase {
	private readonly Action<ShortcutEditorItemViewModel, ShortcutSlot, ShortcutGesture?> onSlotChanged;
	private readonly Action<ShortcutEditorItemViewModel> onOverrideConflicts;
	private readonly Action<ShortcutEditorItemViewModel> onSwapConflict;
	private bool suppressCallback;

	public ShortcutActionDefinition Definition { get; }
	public string Id => Definition.Id;
	public ShortcutScope Scope => Definition.Scope;
	public string ScopeName => ShortcutScopeFilterOption.ResolveDisplayName(Definition.Scope);
	public string Title => Definition.GetLocalizedTitle();
	public string Description => Definition.GetLocalizedDescription();

	public void RefreshLocalization() {
		RaisePropertyChanged(nameof(ScopeName));
		RaisePropertyChanged(nameof(Title));
		RaisePropertyChanged(nameof(Description));
	}

	public ShortcutGesture? LastPreviousPrimary { get; private set; }
	public ShortcutGesture? LastPreviousSecondary { get; private set; }
	public ShortcutSlot LastEditedSlot { get; private set; } = ShortcutSlot.Primary;

	public ShortcutEditorItemViewModel(
		ShortcutActionDefinition definition,
		ShortcutBindingPair initialPair,
		Action<ShortcutEditorItemViewModel, ShortcutSlot, ShortcutGesture?> onSlotChanged,
		Action<ShortcutEditorItemViewModel> onOverrideConflicts,
		Action<ShortcutEditorItemViewModel> onSwapConflict
	) {
		Definition = definition;
		this.onSlotChanged = onSlotChanged;
		this.onOverrideConflicts = onOverrideConflicts;
		this.onSwapConflict = onSwapConflict;

		suppressCallback = true;
		Primary = initialPair.Primary?.Clone();
		Secondary = initialPair.Secondary?.Clone();
		suppressCallback = false;
		RefreshIsModified();
	}

	public ShortcutGesture? Primary {
		get => GetProperty(() => Primary);
		set {
			ShortcutGesture? old = Primary;
			ShortcutGesture? normalized = value is { IsEmpty: false } ? value.Clone() : null;
			if (EqualsNullable(old, normalized)) {
				return;
			}
			LastPreviousPrimary = old?.Clone();
			LastEditedSlot = ShortcutSlot.Primary;
			SetProperty(() => Primary, normalized);
			RefreshIsModified();
			if (!suppressCallback) {
				onSlotChanged(this, ShortcutSlot.Primary, old);
			}
		}
	}

	public ShortcutGesture? Secondary {
		get => GetProperty(() => Secondary);
		set {
			ShortcutGesture? old = Secondary;
			ShortcutGesture? normalized = value is { IsEmpty: false } ? value.Clone() : null;
			if (EqualsNullable(old, normalized)) {
				return;
			}
			LastPreviousSecondary = old?.Clone();
			LastEditedSlot = ShortcutSlot.Secondary;
			SetProperty(() => Secondary, normalized);
			RefreshIsModified();
			if (!suppressCallback) {
				onSlotChanged(this, ShortcutSlot.Secondary, old);
			}
		}
	}

	public bool IsModified {
		get => GetProperty(() => IsModified);
		private set => SetProperty(() => IsModified, value);
	}

	public bool PrimaryHasConflict {
		get => GetProperty(() => PrimaryHasConflict);
		private set => SetProperty(() => PrimaryHasConflict, value);
	}

	public bool SecondaryHasConflict {
		get => GetProperty(() => SecondaryHasConflict);
		private set => SetProperty(() => SecondaryHasConflict, value);
	}

	public bool HasAnyConflict => PrimaryHasConflict || SecondaryHasConflict;

	public string ConflictSummary {
		get => GetProperty(() => ConflictSummary);
		private set => SetProperty(() => ConflictSummary, value);
	}

	public ShortcutBindingPair ToPair() => new(Primary, Secondary);

	public void SetSilently(ShortcutBindingPair pair) {
		suppressCallback = true;
		SetProperty(() => Primary, pair.Primary?.Clone());
		SetProperty(() => Secondary, pair.Secondary?.Clone());
		suppressCallback = false;
		RefreshIsModified();
	}

	public void SetSlotSilently(ShortcutSlot slot, ShortcutGesture? gesture) {
		suppressCallback = true;
		ShortcutGesture? normalized = gesture is { IsEmpty: false } ? gesture.Clone() : null;
		if (slot == ShortcutSlot.Primary) {
			SetProperty(() => Primary, normalized);
		} else {
			SetProperty(() => Secondary, normalized);
		}
		suppressCallback = false;
		RefreshIsModified();
	}

	public void ApplyConflictState(bool primaryConflict, bool secondaryConflict, string summary) {
		PrimaryHasConflict = primaryConflict;
		SecondaryHasConflict = secondaryConflict;
		ConflictSummary = summary;
		RaisePropertyChanged(nameof(HasAnyConflict));
	}

	public void RefreshIsModified() {
		IsModified = !ToPair().Equals(Definition.CreateDefaultPair());
		resetCommand?.RaiseCanExecuteChanged();
	}

	private DelegateCommand? resetCommand;
	public IDelegateCommand ResetCommand => resetCommand ??= new(ResetToDefault, () => IsModified);

	public void ResetToDefault() {
		ShortcutBindingPair defaults = Definition.CreateDefaultPair();
		SetSilently(defaults);
		onSlotChanged(this, ShortcutSlot.Primary, null);
	}

	private DelegateCommand? resolveOverrideCommand;
	public IDelegateCommand ResolveOverrideCommand => resolveOverrideCommand ??= new(() => onOverrideConflicts(this));

	private DelegateCommand? resolveSwapCommand;
	public IDelegateCommand ResolveSwapCommand => resolveSwapCommand ??= new(() => onSwapConflict(this));

	private static bool EqualsNullable(ShortcutGesture? a, ShortcutGesture? b) {
		bool aEmpty = a is null or { IsEmpty: true };
		bool bEmpty = b is null or { IsEmpty: true };
		if (aEmpty && bEmpty) return true;
		if (aEmpty || bEmpty) return false;
		return a!.Equals(b);
	}
}
