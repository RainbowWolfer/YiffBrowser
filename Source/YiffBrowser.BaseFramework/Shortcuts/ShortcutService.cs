using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Events;
using RW.Base.WPF.Interfaces;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Shortcuts;

public interface IShortcutService {
	event EventHandler? ShortcutsChanged;

	ShortcutBindingPair GetBinding(string actionId);
	string GetDisplayText(string actionId, bool includeSecondary = false);
	bool MatchesKey(string actionId, Key key, ModifierKeys modifiers, bool isRepeat = false);
	bool MatchesMouse(string actionId, MouseButton button, ModifierKeys modifiers);
	IReadOnlyList<ShortcutActionDefinition> MatchKey(ShortcutScope scope, Key key, ModifierKeys modifiers, bool isRepeat = false);
	IReadOnlyList<ShortcutActionDefinition> MatchMouse(ShortcutScope scope, MouseButton button, ModifierKeys modifiers);
	IReadOnlyDictionary<string, ShortcutBindingPair> CreateEffectiveSnapshot();
	IReadOnlyList<ShortcutConflict> FindConflicts();
	ShortcutSettingsModel ExportOverrides();
	void ApplyOverrides(ShortcutSettingsModel overrides, bool saveSettings = true);
	void ResetAll(bool saveSettings = true);
}

public sealed class ShortcutService : IShortcutService, ISingletonDependency, IAppInitialize {
	public static ShortcutService? Instance { get; private set; }

	private readonly IAppSettingsService appSettingsService;
	private readonly IEventAggregator? eventAggregator;
	private readonly object gate = new();
	private Dictionary<string, ShortcutBindingPair> effectiveBindings = new(StringComparer.Ordinal);

	public string Description => "Initialize keyboard shortcuts";
	public int Priority => IntPriority.Normal;

	public event EventHandler? ShortcutsChanged;

	public ShortcutService(IAppSettingsService appSettingsService, IEventAggregator? eventAggregator = null) {
		this.appSettingsService = appSettingsService;
		this.eventAggregator = eventAggregator;
		Instance = this;
		RebuildEffectiveMap();
	}

	public void AppInitialize(IStatusReport statusReport) {
		RebuildEffectiveMap();
		LeftHandNavigationHelper.EnsureContextMenuKeyboardHooks();
		eventAggregator?.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		RebuildEffectiveMap();
		ShortcutsChanged?.Invoke(this, EventArgs.Empty);
	}

	public void RebuildEffectiveMap() {
		ShortcutSettingsModel? stored = appSettingsService.Model.Shortcuts;
		Dictionary<string, ShortcutBindingPair> next = BuildEffectiveMap(stored);
		lock (gate) {
			effectiveBindings = next;
		}
	}

	public static Dictionary<string, ShortcutBindingPair> BuildEffectiveMap(ShortcutSettingsModel? overrides) {
		Dictionary<string, ShortcutBindingPair> map = new(StringComparer.Ordinal);
		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			if (overrides?.Bindings != null && overrides.Bindings.TryGetValue(def.Id, out ShortcutBindingPair? custom) && custom != null) {
				map[def.Id] = custom.Clone();
			} else {
				map[def.Id] = def.CreateDefaultPair();
			}
		}
		return map;
	}

	public static ShortcutSettingsModel ExtractOverrides(IReadOnlyDictionary<string, ShortcutBindingPair> effectiveMap) {
		ShortcutSettingsModel model = new();
		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			if (!effectiveMap.TryGetValue(def.Id, out ShortcutBindingPair? current) || current == null) {
				continue;
			}
			ShortcutBindingPair defaults = def.CreateDefaultPair();
			if (!current.Equals(defaults)) {
				model.Bindings[def.Id] = current.Clone();
			}
		}
		return model;
	}

	public ShortcutBindingPair GetBinding(string actionId) {
		lock (gate) {
			if (effectiveBindings.TryGetValue(actionId, out ShortcutBindingPair? pair)) {
				return pair.Clone();
			}
		}
		return ShortcutRegistry.Find(actionId)?.CreateDefaultPair() ?? new ShortcutBindingPair();
	}

	public string GetDisplayText(string actionId, bool includeSecondary = false) {
		ShortcutBindingPair pair = GetBinding(actionId);
		return includeSecondary ? pair.ToCombinedDisplayString() : pair.ToPrimaryDisplayString();
	}

	public bool MatchesKey(string actionId, Key key, ModifierKeys modifiers, bool isRepeat = false) {
		ShortcutActionDefinition? def = ShortcutRegistry.Find(actionId);
		if (def == null) {
			return false;
		}
		if (isRepeat && !def.SupportsRepeat) {
			return false;
		}

		lock (gate) {
			return effectiveBindings.TryGetValue(actionId, out ShortcutBindingPair? pair)
				&& pair.MatchesKey(key, modifiers);
		}
	}

	public bool MatchesMouse(string actionId, MouseButton button, ModifierKeys modifiers) {
		lock (gate) {
			return effectiveBindings.TryGetValue(actionId, out ShortcutBindingPair? pair)
				&& pair.MatchesMouse(button, modifiers);
		}
	}

	public IReadOnlyList<ShortcutActionDefinition> MatchKey(ShortcutScope scope, Key key, ModifierKeys modifiers, bool isRepeat = false) {
		Key normalized = ShortcutGesture.NormalizeKey(key);
		if (normalized == Key.None) {
			return [];
		}

		List<ShortcutActionDefinition> results = [];
		lock (gate) {
			foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
				if (def.Scope != scope) {
					continue;
				}
				if (isRepeat && !def.SupportsRepeat) {
					continue;
				}
				if (effectiveBindings.TryGetValue(def.Id, out ShortcutBindingPair? pair) && pair.MatchesKey(normalized, modifiers)) {
					results.Add(def);
				}
			}
		}
		return results;
	}

	public IReadOnlyList<ShortcutActionDefinition> MatchMouse(ShortcutScope scope, MouseButton button, ModifierKeys modifiers) {
		if (ShortcutGesture.ToShortcutMouseButton(button) == ShortcutMouseButton.None) {
			return [];
		}

		List<ShortcutActionDefinition> results = [];
		lock (gate) {
			foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
				if (def.Scope != scope) {
					continue;
				}
				if (effectiveBindings.TryGetValue(def.Id, out ShortcutBindingPair? pair) && pair.MatchesMouse(button, modifiers)) {
					results.Add(def);
				}
			}
		}
		return results;
	}

	public IReadOnlyDictionary<string, ShortcutBindingPair> CreateEffectiveSnapshot() {
		Dictionary<string, ShortcutBindingPair> copy = new(StringComparer.Ordinal);
		lock (gate) {
			foreach ((string id, ShortcutBindingPair pair) in effectiveBindings) {
				copy[id] = pair.Clone();
			}
		}
		return copy;
	}

	public IReadOnlyList<ShortcutConflict> FindConflicts() => FindConflicts(CreateEffectiveSnapshot());

	public static IReadOnlyList<ShortcutConflict> FindConflicts(IReadOnlyDictionary<string, ShortcutBindingPair> effectiveMap) {
		List<ShortcutConflict> conflicts = [];
		List<(ShortcutActionDefinition Def, ShortcutSlot Slot, ShortcutGesture Gesture)> entries = [];

		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			if (!effectiveMap.TryGetValue(def.Id, out ShortcutBindingPair? pair) || pair == null) {
				continue;
			}
			if (pair.Primary is { IsEmpty: false } p) {
				entries.Add((def, ShortcutSlot.Primary, p));
			}
			if (pair.Secondary is { IsEmpty: false } s) {
				entries.Add((def, ShortcutSlot.Secondary, s));
			}
		}

		for (int i = 0; i < entries.Count; i++) {
			var a = entries[i];
			for (int j = i + 1; j < entries.Count; j++) {
				var b = entries[j];
				if (!a.Gesture.Equals(b.Gesture)) {
					continue;
				}
				if (!ShortcutRegistry.ScopesConflict(a.Def.Scope, b.Def.Scope)) {
					continue;
				}
				conflicts.Add(new ShortcutConflict(a.Def.Id, a.Slot, b.Def.Id, b.Slot, a.Gesture));
				conflicts.Add(new ShortcutConflict(b.Def.Id, b.Slot, a.Def.Id, a.Slot, b.Gesture));
			}
		}

		return conflicts;
	}

	public ShortcutSettingsModel ExportOverrides() {
		lock (gate) {
			return ExtractOverrides(effectiveBindings);
		}
	}

	public void ApplyOverrides(ShortcutSettingsModel overrides, bool saveSettings = true) {
		Dictionary<string, ShortcutBindingPair> effective = BuildEffectiveMap(overrides);
		ShortcutSettingsModel compact = ExtractOverrides(effective);
		appSettingsService.Model.Shortcuts = compact;
		lock (gate) {
			effectiveBindings = effective;
		}
		if (saveSettings) {
			appSettingsService.SaveSettings();
		}
		ShortcutsChanged?.Invoke(this, EventArgs.Empty);
	}

	public void ResetAll(bool saveSettings = true) => ApplyOverrides(new ShortcutSettingsModel(), saveSettings);
}
