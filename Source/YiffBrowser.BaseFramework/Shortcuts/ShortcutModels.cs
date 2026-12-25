using Newtonsoft.Json;
using System.Windows;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Localization;

namespace YiffBrowser.BaseFramework.Shortcuts;

public enum ShortcutScope {
	Global,
	Navigation,
	PostsGrid,
	PostDetail,
	ImageViewer,
	VideoPlayer,
	RelationsGraph,
}

public enum ShortcutInputKind {
	None,
	Key,
	Mouse,
}

public enum ShortcutMouseButton {
	None,
	Middle,
	XButton1,
	XButton2,
}

public enum ShortcutSlot {
	Primary,
	Secondary,
}

[JsonObject(MemberSerialization.OptIn)]
public sealed class ShortcutGesture : IEquatable<ShortcutGesture> {
	[JsonProperty]
	public ShortcutInputKind InputKind { get; set; } = ShortcutInputKind.None;

	[JsonProperty]
	public Key Key { get; set; } = Key.None;

	[JsonProperty]
	public ShortcutMouseButton MouseButton { get; set; } = ShortcutMouseButton.None;

	[JsonProperty]
	public ModifierKeys Modifiers { get; set; } = ModifierKeys.None;

	[JsonIgnore]
	public bool IsEmpty => InputKind switch {
		ShortcutInputKind.Key => Key == Key.None,
		ShortcutInputKind.Mouse => MouseButton == ShortcutMouseButton.None,
		_ => true,
	};

	public ShortcutGesture() { }

	public static ShortcutGesture FromKey(Key key, ModifierKeys modifiers = ModifierKeys.None) {
		Key normalized = NormalizeKey(key);
		if (normalized == Key.None) {
			return new ShortcutGesture();
		}

		return new ShortcutGesture {
			InputKind = ShortcutInputKind.Key,
			Key = normalized,
			Modifiers = NormalizeModifiers(modifiers),
		};
	}

	public static ShortcutGesture FromMouse(ShortcutMouseButton button, ModifierKeys modifiers = ModifierKeys.None) {
		if (button == ShortcutMouseButton.None) {
			return new ShortcutGesture();
		}

		return new ShortcutGesture {
			InputKind = ShortcutInputKind.Mouse,
			MouseButton = button,
			Modifiers = NormalizeModifiers(modifiers),
		};
	}

	public static ShortcutMouseButton ToShortcutMouseButton(System.Windows.Input.MouseButton button) => button switch {
		System.Windows.Input.MouseButton.Middle => ShortcutMouseButton.Middle,
		System.Windows.Input.MouseButton.XButton1 => ShortcutMouseButton.XButton1,
		System.Windows.Input.MouseButton.XButton2 => ShortcutMouseButton.XButton2,
		_ => ShortcutMouseButton.None,
	};

	public static Key ResolveEventKey(KeyEventArgs e) {
		Key key = e.Key == Key.System ? e.SystemKey : e.Key;
		if (key == Key.ImeProcessed) {
			DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
			if (!ShortcutInputGuard.IsTextInputElement(focused) && !ShortcutInputGuard.IsCapturingShortcut(focused)) {
				key = e.ImeProcessedKey;
			} else {
				return Key.None;
			}
		} else if (key == Key.DeadCharProcessed) {
			return Key.None;
		}

		return NormalizeKey(key);
	}

	public static Key NormalizeKey(Key key) => key switch {
		Key.None
		or Key.LeftCtrl or Key.RightCtrl
		or Key.LeftShift or Key.RightShift
		or Key.LeftAlt or Key.RightAlt
		or Key.LWin or Key.RWin
		or Key.System
		or Key.ImeProcessed
		or Key.DeadCharProcessed => Key.None,
		_ => key,
	};

	public static ModifierKeys NormalizeModifiers(ModifierKeys modifiers) =>
		modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);

	public bool MatchesKey(Key key, ModifierKeys modifiers) =>
		InputKind == ShortcutInputKind.Key
		&& Key != Key.None
		&& Key == NormalizeKey(key)
		&& NormalizeModifiers(Modifiers) == NormalizeModifiers(modifiers);

	public bool MatchesMouse(MouseButton button, ModifierKeys modifiers) {
		ShortcutMouseButton mapped = ToShortcutMouseButton(button);
		return InputKind == ShortcutInputKind.Mouse
			&& mapped != ShortcutMouseButton.None
			&& MouseButton == mapped
			&& NormalizeModifiers(Modifiers) == NormalizeModifiers(modifiers);
	}

	public ShortcutGesture Clone() => new() {
		InputKind = InputKind,
		Key = Key,
		MouseButton = MouseButton,
		Modifiers = Modifiers,
	};

	public string ToDisplayString() {
		if (IsEmpty) {
			return string.Empty;
		}

		List<string> parts = [];
		ModifierKeys mods = NormalizeModifiers(Modifiers);
		if (mods.HasFlag(ModifierKeys.Control)) {
			parts.Add("Ctrl");
		}
		if (mods.HasFlag(ModifierKeys.Alt)) {
			parts.Add("Alt");
		}
		if (mods.HasFlag(ModifierKeys.Shift)) {
			parts.Add("Shift");
		}

		string main = InputKind == ShortcutInputKind.Mouse
			? FormatMouseButton(MouseButton)
			: FormatKey(Key);

		parts.Add(main);
		return string.Join("+", parts);
	}

	private static string FormatMouseButton(ShortcutMouseButton button) => button switch {
		ShortcutMouseButton.Middle => "Mouse Middle",
		ShortcutMouseButton.XButton1 => "Mouse Back",
		ShortcutMouseButton.XButton2 => "Mouse Forward",
		_ => string.Empty,
	};

	private static string FormatKey(Key key) => key switch {
		Key.Escape => "Esc",
		Key.Return => "Enter",
		Key.Back => "Backspace",
		Key.Space => "Space",
		Key.Tab => "Tab",
		Key.Up => "↑",
		Key.Down => "↓",
		Key.Left => "←",
		Key.Right => "→",
		Key.PageUp => "PgUp",
		Key.PageDown => "PgDn",
		Key.Delete => "Del",
		Key.Insert => "Ins",
		Key.Apps => "Menu",
		Key.D0 => "0",
		Key.D1 => "1",
		Key.D2 => "2",
		Key.D3 => "3",
		Key.D4 => "4",
		Key.D5 => "5",
		Key.D6 => "6",
		Key.D7 => "7",
		Key.D8 => "8",
		Key.D9 => "9",
		Key.NumPad0 => "Num 0",
		Key.NumPad1 => "Num 1",
		Key.NumPad2 => "Num 2",
		Key.NumPad3 => "Num 3",
		Key.NumPad4 => "Num 4",
		Key.NumPad5 => "Num 5",
		Key.NumPad6 => "Num 6",
		Key.NumPad7 => "Num 7",
		Key.NumPad8 => "Num 8",
		Key.NumPad9 => "Num 9",
		Key.Oem3 => "`",
		Key.OemMinus => "-",
		Key.OemPlus => "=",
		Key.OemOpenBrackets => "[",
		Key.OemCloseBrackets => "]",
		Key.Oem5 => "\\",
		Key.OemSemicolon => ";",
		Key.OemQuotes => "'",
		Key.OemComma => ",",
		Key.OemPeriod => ".",
		Key.OemQuestion => "/",
		Key.Add => "Num +",
		Key.Subtract => "Num -",
		Key.Multiply => "Num *",
		Key.Divide => "Num /",
		Key.BrowserBack => "Browser Back",
		Key.BrowserForward => "Browser Forward",
		_ => key.ToString(),
	};

	public bool Equals(ShortcutGesture? other) {
		if (other is null) {
			return false;
		}
		if (ReferenceEquals(this, other)) {
			return true;
		}
		if (IsEmpty && other.IsEmpty) {
			return true;
		}
		return InputKind == other.InputKind
			&& Key == other.Key
			&& MouseButton == other.MouseButton
			&& NormalizeModifiers(Modifiers) == NormalizeModifiers(other.Modifiers);
	}

	public override bool Equals(object? obj) => obj is ShortcutGesture other && Equals(other);

	public override int GetHashCode() {
		if (IsEmpty) {
			return 0;
		}
		return HashCode.Combine(InputKind, Key, MouseButton, NormalizeModifiers(Modifiers));
	}

	public override string ToString() => ToDisplayString();
}

[JsonObject(MemberSerialization.OptIn)]
public sealed class ShortcutBindingPair : IEquatable<ShortcutBindingPair> {
	[JsonProperty]
	public ShortcutGesture? Primary { get; set; }

	[JsonProperty]
	public ShortcutGesture? Secondary { get; set; }

	public ShortcutBindingPair() { }

	public ShortcutBindingPair(ShortcutGesture? primary, ShortcutGesture? secondary = null) {
		Primary = primary is { IsEmpty: false } ? primary.Clone() : null;
		Secondary = secondary is { IsEmpty: false } ? secondary.Clone() : null;
	}

	public ShortcutGesture? GetSlot(ShortcutSlot slot) => slot == ShortcutSlot.Primary ? Primary : Secondary;

	public void SetSlot(ShortcutSlot slot, ShortcutGesture? gesture) {
		ShortcutGesture? normalized = gesture is { IsEmpty: false } ? gesture.Clone() : null;
		if (slot == ShortcutSlot.Primary) {
			Primary = normalized;
		} else {
			Secondary = normalized;
		}
	}

	public bool MatchesKey(Key key, ModifierKeys modifiers) =>
		(Primary?.MatchesKey(key, modifiers) ?? false)
		|| (Secondary?.MatchesKey(key, modifiers) ?? false);

	public bool MatchesMouse(MouseButton button, ModifierKeys modifiers) =>
		(Primary?.MatchesMouse(button, modifiers) ?? false)
		|| (Secondary?.MatchesMouse(button, modifiers) ?? false);

	public string ToPrimaryDisplayString() {
		if (Primary is { IsEmpty: false }) {
			return Primary.ToDisplayString();
		}
		if (Secondary is { IsEmpty: false }) {
			return Secondary.ToDisplayString();
		}
		return string.Empty;
	}

	public string ToCombinedDisplayString() {
		string p = Primary is { IsEmpty: false } ? Primary.ToDisplayString() : string.Empty;
		string s = Secondary is { IsEmpty: false } ? Secondary.ToDisplayString() : string.Empty;
		if (p.Length > 0 && s.Length > 0) {
			return $"{p} / {s}";
		}
		return p.Length > 0 ? p : s;
	}

	public ShortcutBindingPair Clone() => new(Primary, Secondary);

	public bool Equals(ShortcutBindingPair? other) {
		if (other is null) {
			return false;
		}
		return EqualsNullable(Primary, other.Primary) && EqualsNullable(Secondary, other.Secondary);
	}

	private static bool EqualsNullable(ShortcutGesture? a, ShortcutGesture? b) {
		bool aEmpty = a is null or { IsEmpty: true };
		bool bEmpty = b is null or { IsEmpty: true };
		if (aEmpty && bEmpty) {
			return true;
		}
		if (aEmpty || bEmpty) {
			return false;
		}
		return a!.Equals(b);
	}

	public override bool Equals(object? obj) => obj is ShortcutBindingPair other && Equals(other);

	public override int GetHashCode() => HashCode.Combine(
		Primary is { IsEmpty: false } ? Primary : null,
		Secondary is { IsEmpty: false } ? Secondary : null);
}

public sealed record ShortcutActionDefinition(
	string Id,
	ShortcutScope Scope,
	string Title,
	string Description,
	ShortcutGesture? DefaultPrimary,
	ShortcutGesture? DefaultSecondary = null,
	bool SupportsRepeat = false
) {
	public string TitleKey => $"Shortcut.Action.{Id}.Title";
	public string DescriptionKey => $"Shortcut.Action.{Id}.Desc";

	public string GetLocalizedTitle() {
		string value = LocalizationService.Instance.GetString(TitleKey);
		return string.Equals(value, TitleKey, StringComparison.Ordinal) ? Title : value;
	}

	public string GetLocalizedDescription() {
		string value = LocalizationService.Instance.GetString(DescriptionKey);
		return string.Equals(value, DescriptionKey, StringComparison.Ordinal) ? Description : value;
	}

	public ShortcutBindingPair CreateDefaultPair() => new(DefaultPrimary, DefaultSecondary);
}

public sealed record ShortcutConflict(
	string ActionId,
	ShortcutSlot Slot,
	string ConflictingActionId,
	ShortcutSlot ConflictingSlot,
	ShortcutGesture Gesture
);

[JsonObject(MemberSerialization.OptIn)]
public sealed class ShortcutSettingsModel {
	/// <summary>
	/// Overrides keyed by <see cref="ShortcutActionDefinition.Id"/>.
	/// Storing overrides (including explicitly cleared bindings) lets newly introduced actions
	/// automatically receive their default bindings without overwriting user customizations.
	/// </summary>
	[JsonProperty]
	public Dictionary<string, ShortcutBindingPair> Bindings { get; set; } = new(StringComparer.Ordinal);

	public ShortcutSettingsModel Clone() {
		ShortcutSettingsModel copy = new();
		if (Bindings != null) {
			foreach ((string key, ShortcutBindingPair value) in Bindings) {
				if (value != null) {
					copy.Bindings[key] = value.Clone();
				}
			}
		}
		return copy;
	}
}
