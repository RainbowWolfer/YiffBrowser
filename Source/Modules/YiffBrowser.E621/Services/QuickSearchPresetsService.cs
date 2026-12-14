using RW.Base.WPF.Extensions;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Services;

internal sealed class QuickSearchPresetsService {
	public static QuickSearchPresetsService Instance { get; } = new();

	private readonly IAppProfileService profileService = IoC.GetService<IAppProfileService>();
	private bool loaded;

	public event EventHandler? Changed;

	private QuickSearchPresetsService() {
		IoC.EventAggregator.GetEvent<ProfileDataImportedEvent>().Subscribe(args => {
			if (args.ImportedSections.HasFlag(SettingsPackageSections.QuickSearchPresets)) {
				loaded = false;
				EnsureLoaded();
				Changed?.Invoke(this, EventArgs.Empty);
			}
		});
	}

	public static List<QuickSearchPresetState> CreateDefaults() => [
		new() { Name = "Hot", Tags = "order:rank" },
		new() { Name = "Top Score", Tags = "order:score" },
		new() { Name = "Most Favorited", Tags = "order:favcount" },
		new() { Name = "Random", Tags = "order:random" },
		new() { Name = "Videos (WEBM)", Tags = "type:webm" },
		new() { Name = "Animated (GIF)", Tags = "type:gif" },
		new() { Name = "Safe", Tags = "rating:s" },
		new() { Name = "High Score", Tags = "score:>=100" },
	];

	public List<QuickSearchPresetState> EnsureLoaded() {
		if (!loaded) {
			if (profileService.Model.QuickSearchPresets == null) {
				profileService.Model.QuickSearchPresets = CreateDefaults();
			}

			foreach (QuickSearchPresetState item in profileService.Model.QuickSearchPresets) {
				if (string.IsNullOrWhiteSpace(item.Id)) {
					item.Id = Guid.NewGuid().ToString("N");
				}

				item.Name ??= string.Empty;
				item.Tags ??= string.Empty;
			}

			loaded = true;
		}

		return profileService.Model.QuickSearchPresets!;
	}

	public QuickSearchPresetState? Add(string? name, string tags) {
		string cleanTags = NormalizeTags(tags);
		if (cleanTags.Length == 0) {
			return null;
		}

		List<QuickSearchPresetState> list = EnsureLoaded();
		QuickSearchPresetState preset = new() {
			Name = (name ?? string.Empty).Trim(),
			Tags = cleanTags,
		};
		list.Add(preset);
		SaveAndNotify();
		return preset;
	}

	public bool Remove(QuickSearchPresetState preset) {
		List<QuickSearchPresetState> list = EnsureLoaded();
		if (!list.Remove(preset)) {
			return false;
		}

		SaveAndNotify();
		return true;
	}

	public bool Move(QuickSearchPresetState preset, int delta) {
		List<QuickSearchPresetState> list = EnsureLoaded();
		int index = list.IndexOf(preset);
		int target = index + delta;
		if (index < 0 || target < 0 || target >= list.Count || index == target) {
			return false;
		}

		list.RemoveAt(index);
		list.Insert(target, preset);
		SaveAndNotify();
		return true;
	}

	public void ResetDefaults() {
		profileService.Model.QuickSearchPresets = CreateDefaults();
		loaded = true;
		SaveAndNotify();
	}

	public void NotifyEdited() => SaveAndNotify();

	private void SaveAndNotify() {
		profileService.ScheduleSave();
		Changed?.Invoke(this, EventArgs.Empty);
	}

	public static string NormalizeTags(string? raw) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return string.Empty;
		}

		return string.Join(' ', TagMatcher.SplitTokens(raw));
	}

	/// <summary>
	/// Merges preset tokens into the current search box text without duplicating tokens,
	/// replacing conflicting single-value metatags (order:, rating:).
	/// </summary>
	public static string MergeIntoSearchText(string? currentText, string? presetTags) {
		string[] incoming = TagMatcher.SplitTokens(presetTags ?? string.Empty);
		if (incoming.Length == 0) {
			return currentText ?? string.Empty;
		}

		List<string> result = [.. TagMatcher.SplitTokens(currentText ?? string.Empty)];
		foreach (string token in incoming) {
			string? conflictPrefix = GetExclusiveMetaPrefix(token);
			if (conflictPrefix != null) {
				result.RemoveAll(t => t.StartsWith(conflictPrefix, StringComparison.OrdinalIgnoreCase));
			} else if (result.Any(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase))) {
				continue;
			}

			result.Add(token);
		}

		return result.Count == 0 ? string.Empty : $"{string.Join(' ', result)} ";
	}

	private static string? GetExclusiveMetaPrefix(string token) {
		if (token.StartsWith("order:", StringComparison.OrdinalIgnoreCase)) {
			return "order:";
		}

		if (token.StartsWith("rating:", StringComparison.OrdinalIgnoreCase)) {
			return "rating:";
		}

		return null;
	}
}
