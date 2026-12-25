using System.ComponentModel;
using System.Windows.Markup;

namespace YiffBrowser.BaseFramework.Localization;

public sealed class LocalizedEnumItem : INotifyPropertyChanged {
	public object? Value { get; }
	public Type EnumType { get; }
	public string? NullKey { get; }

	public event PropertyChangedEventHandler? PropertyChanged;

	public string Display => Value is null
		? (string.IsNullOrEmpty(NullKey) ? string.Empty : LocalizationService.Instance.GetString(NullKey))
		: LocalizationService.Instance.GetEnumDisplay(EnumType, Value);

	public LocalizedEnumItem(Type enumType, object? value, string? nullKey = null) {
		EnumType = enumType;
		Value = value;
		NullKey = nullKey;
		LocalizedEnumRegistry.Register(this);
	}

	public void RefreshDisplay() =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));

	public override string ToString() => Display;
}

internal static class LocalizedEnumRegistry {
	private static readonly object Gate = new();
	private static readonly List<WeakReference<LocalizedEnumItem>> Items = [];

	public static void Register(LocalizedEnumItem item) {
		lock (Gate) {
			if (Items.Count > 256) {
				PruneLocked();
			}
			Items.Add(new WeakReference<LocalizedEnumItem>(item));
		}
	}

	public static void RefreshAll() {
		List<LocalizedEnumItem> live = [];
		lock (Gate) {
			for (int i = Items.Count - 1; i >= 0; i--) {
				if (Items[i].TryGetTarget(out LocalizedEnumItem? item)) {
					live.Add(item);
				} else {
					Items.RemoveAt(i);
				}
			}
		}

		foreach (LocalizedEnumItem item in live) {
			item.RefreshDisplay();
		}
	}

	private static void PruneLocked() {
		for (int i = Items.Count - 1; i >= 0; i--) {
			if (!Items[i].TryGetTarget(out _)) {
				Items.RemoveAt(i);
			}
		}
	}
}

[MarkupExtensionReturnType(typeof(IReadOnlyList<LocalizedEnumItem>))]
public sealed class EnumItemsExtension : MarkupExtension {
	[ConstructorArgument("enumType")]
	public Type? EnumType { get; set; }

	public bool AllowNull { get; set; }

	public string? NullKey { get; set; }

	public EnumItemsExtension() { }

	public EnumItemsExtension(Type enumType) => EnumType = enumType;

	public override object ProvideValue(IServiceProvider serviceProvider) {
		if (EnumType == null || !EnumType.IsEnum) {
			return Array.Empty<LocalizedEnumItem>();
		}

		List<LocalizedEnumItem> list = [];
		if (AllowNull) {
			list.Add(new LocalizedEnumItem(EnumType, value: null, nullKey: NullKey));
		}

		Array values = Enum.GetValues(EnumType);
		foreach (object value in values) {
			list.Add(new LocalizedEnumItem(EnumType, value));
		}
		return list;
	}
}
