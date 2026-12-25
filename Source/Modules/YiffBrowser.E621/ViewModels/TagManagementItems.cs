using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal sealed class BlockRuleItem : BindableBase {
	public BlockRuleItem(string text) {
		Text = text;
		DraftText = text;
	}

	public string Text {
		get => GetProperty(() => Text);
		set => SetProperty(() => Text, value);
	}

	public bool IsEditing {
		get => GetProperty(() => IsEditing);
		set => SetProperty(() => IsEditing, value);
	}

	public string DraftText {
		get => GetProperty(() => DraftText);
		set => SetProperty(() => DraftText, value);
	}
}

internal sealed class BlockGroupItem : BindableBase {
	private readonly Action<bool> notifyChanged;
	private string rulesTextDraft = string.Empty;

	public BlockGroupItem(TagBlockGroupState state, Action<bool> notifyChanged) {
		State = state;
		this.notifyChanged = notifyChanged;
		SyncRulesFromState();
	}

	public TagBlockGroupState State { get; }
	public string Id => State.Id;
	public bool IsAccount => State.IsAccount;
	public bool CanRename => !IsAccount;
	public bool CanDelete => !IsAccount;
	public IconNameEnum Icon => IsAccount ? IconNameEnum.Person_Regular : IconNameEnum.Block;

	public ObservableCollection<BlockRuleItem> Rules { get; } = [];

	public int RuleCount => State.Rules.Count;
	public bool HasRules => State.Rules.Count > 0;

	public string Name {
		get => State.Name;
		set {
			if (IsAccount || string.Equals(State.Name, value, StringComparison.Ordinal)) {
				return;
			}

			State.Name = value;
			RaisePropertyChanged(() => Name);
			RaisePropertyChanged(() => DisplayName);
			notifyChanged(false);
		}
	}

	public string DisplayName {
		get => IsAccount ? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_AccountCloudSuffix, Name) : Name;
		set {
			if (!IsAccount) {
				Name = value;
			}
		}
	}

	public void RefreshLocalization() => RaisePropertyChanged(() => DisplayName);

	public bool IsEnabled {
		get => State.IsEnabled;
		set {
			if (State.IsEnabled == value) {
				return;
			}

			State.IsEnabled = value;
			RaisePropertyChanged(() => IsEnabled);
			notifyChanged(false);
		}
	}

	public string RulesText {
		get => rulesTextDraft;
		set {
			string next = value ?? string.Empty;
			if (string.Equals(rulesTextDraft, next, StringComparison.Ordinal)) {
				return;
			}

			rulesTextDraft = next;
			RaisePropertyChanged(() => RulesText);

			List<string> parsed = [.. TagMatcher.SplitLines(next)];
			if (parsed.SequenceEqual(State.Rules, StringComparer.Ordinal)) {
				return;
			}

			State.Rules = parsed;
			RebuildRulesList();
			RaisePropertyChanged(() => RuleCount);
			RaisePropertyChanged(() => HasRules);
			notifyChanged(IsAccount);
		}
	}

	public bool AddRule(string rawLine) {
		string[] lines = TagMatcher.SplitLines(rawLine);
		if (lines.Length == 0) {
			return false;
		}

		bool added = false;
		foreach (string line in lines) {
			if (State.Rules.Any(r => string.Equals(r, line, StringComparison.OrdinalIgnoreCase))) {
				continue;
			}

			State.Rules.Add(line);
			Rules.Add(new BlockRuleItem(line));
			added = true;
		}

		if (added) {
			rulesTextDraft = FormatRulesText(State.Rules);
			RaisePropertyChanged(() => RuleCount);
			RaisePropertyChanged(() => HasRules);
			RaisePropertyChanged(() => RulesText);
			notifyChanged(IsAccount);
		}

		return added;
	}

	public void RemoveRule(BlockRuleItem item) {
		int index = Rules.IndexOf(item);
		if (index < 0) {
			return;
		}

		Rules.RemoveAt(index);
		if (index < State.Rules.Count) {
			State.Rules.RemoveAt(index);
		} else {
			State.Rules.Remove(item.Text);
		}

		rulesTextDraft = FormatRulesText(State.Rules);
		RaisePropertyChanged(() => RuleCount);
		RaisePropertyChanged(() => HasRules);
		RaisePropertyChanged(() => RulesText);
		notifyChanged(IsAccount);
	}

	public void CommitRuleEdit(BlockRuleItem item) {
		item.IsEditing = false;
		string trimmed = (item.DraftText ?? string.Empty).Trim();
		if (trimmed.Length == 0) {
			RemoveRule(item);
			return;
		}

		int index = Rules.IndexOf(item);
		if (index < 0 || index >= State.Rules.Count) {
			return;
		}

		if (string.Equals(item.Text, trimmed, StringComparison.Ordinal)) {
			return;
		}

		item.Text = trimmed;
		State.Rules[index] = trimmed;
		rulesTextDraft = FormatRulesText(State.Rules);
		RaisePropertyChanged(() => RulesText);
		notifyChanged(IsAccount);
	}

	public void SyncRulesFromState() {
		RebuildRulesList();
		rulesTextDraft = FormatRulesText(State.Rules);
		RaisePropertyChanged(() => RuleCount);
		RaisePropertyChanged(() => HasRules);
		RaisePropertyChanged(() => RulesText);
	}

	public void EnsureTrailingNewline() {
		if (State.Rules.Count == 0) {
			if (rulesTextDraft.Length > 0 && string.IsNullOrWhiteSpace(rulesTextDraft)) {
				rulesTextDraft = string.Empty;
				RaisePropertyChanged(() => RulesText);
			}
			return;
		}

		if (!rulesTextDraft.EndsWith('\n')) {
			rulesTextDraft += Environment.NewLine;
			RaisePropertyChanged(() => RulesText);
		}
	}

	internal static string FormatRulesText(IReadOnlyList<string> rules) =>
		rules.Count == 0
			? string.Empty
			: string.Join(Environment.NewLine, rules) + Environment.NewLine;

	private void RebuildRulesList() {
		Rules.Clear();
		foreach (string rule in State.Rules) {
			Rules.Add(new BlockRuleItem(rule));
		}
	}
}

internal sealed class HighlightRuleItem : BindableBase {
	private readonly Action<bool> notifyChanged;
	private string tagsTextDraft;

	public HighlightRuleItem(HighlightGroupState group, HighlightRuleState state, Action<bool> notifyChanged) {
		Group = group;
		State = state;
		this.notifyChanged = notifyChanged;
		tagsTextDraft = string.Join(" ", state.Tags);
		TagMatcher.ValidateExpression(tagsTextDraft, out string? error);
		TagsValidationError = error;
	}

	public string? TagsValidationError {
		get => GetProperty(() => TagsValidationError);
		private set {
			if (SetProperty(() => TagsValidationError, value)) {
				RaisePropertyChanged(() => HasTagsValidationError);
			}
		}
	}

	public bool HasTagsValidationError => !string.IsNullOrEmpty(TagsValidationError);

	public HighlightGroupState Group { get; set; }
	public HighlightRuleState State { get; }
	public string Id => State.Id;
	public bool IsFollow => Group.IsFollow;

	public string Name {
		get => State.Name;
		set {
			string next = value ?? string.Empty;
			if (string.Equals(State.Name, next, StringComparison.Ordinal)) {
				return;
			}

			State.Name = next;
			RaisePropertyChanged(() => Name);
			RaisePropertyChanged(() => DisplayName);
			RaisePropertyChanged(() => HasDistinctSubtitle);
			notifyChanged(false);
		}
	}

	public string DisplayName {
		get {
			if (!string.IsNullOrWhiteSpace(State.Name)) {
				return State.Name;
			}

			string tags = string.Join(" ", State.Tags);
			return tags.Length > 0 ? tags : LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_UntitledRule);
		}
	}

	public void RefreshLocalization() {
		RaisePropertyChanged(() => DisplayName);
		TagMatcher.ValidateExpression(tagsTextDraft, out string? error);
		TagsValidationError = error;
	}

	public string TagsText {
		get => tagsTextDraft;
		set {
			string next = value ?? string.Empty;
			if (string.Equals(tagsTextDraft, next, StringComparison.Ordinal)) {
				return;
			}

			tagsTextDraft = next;
			RaisePropertyChanged(() => TagsText);

			TagMatcher.ValidateExpression(next, out string? validationError);
			TagsValidationError = validationError;

			string[] tokens = TagMatcher.NormalizeExpressionTokens(next);
			if (tokens.SequenceEqual(State.Tags, StringComparer.Ordinal)) {
				return;
			}

			string previousTags = string.Join(" ", State.Tags);
			State.Tags = [.. tokens];

			if (string.IsNullOrWhiteSpace(State.Name)
				|| string.Equals(State.Name, previousTags, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(State.Name, "New highlight", StringComparison.OrdinalIgnoreCase)) {
				State.Name = tokens.Length > 0 ? string.Join(" ", tokens) : string.Empty;
				RaisePropertyChanged(() => Name);
			}

			RaisePropertyChanged(() => DisplayName);
			RaisePropertyChanged(() => TagsSummary);
			RaisePropertyChanged(() => HasDistinctSubtitle);
			notifyChanged(IsFollow);
		}
	}

	public string TagsSummary => string.Join(" ", State.Tags);

	public bool HasDistinctSubtitle => !string.IsNullOrWhiteSpace(TagsSummary)
		&& !string.Equals(DisplayName, TagsSummary, StringComparison.OrdinalIgnoreCase);

	public string Color {
		get => State.Color;
		set {
			if (string.IsNullOrWhiteSpace(value) || string.Equals(State.Color, value, StringComparison.OrdinalIgnoreCase)) {
				return;
			}

			State.Color = value;
			RaisePropertyChanged(() => Color);
			RaisePropertyChanged(() => Brush);
			RaisePropertyChanged(() => ForegroundBrush);
			notifyChanged(false);
		}
	}

	public string Glyph {
		get => State.Glyph;
		set {
			if (string.IsNullOrWhiteSpace(value) || string.Equals(State.Glyph, value, StringComparison.Ordinal)) {
				return;
			}

			State.Glyph = value;
			RaisePropertyChanged(() => Glyph);
			RaisePropertyChanged(() => Icon);
			notifyChanged(false);
		}
	}

	public IconNameEnum Icon => FluentGlyphMap.FromGlyph(
		string.IsNullOrWhiteSpace(State.Glyph) ? TagListDefaults.DefaultGlyph : State.Glyph);

	public Brush Brush => HighlightBadge.CreateBrush(Color);

	public Brush ForegroundBrush => HighlightBadge.CreateContrastForeground(Color);
}

internal sealed class HighlightGroupItem : BindableBase {
	private readonly Action<bool> notifyChanged;

	public HighlightGroupItem(HighlightGroupState state, Action<bool> notifyChanged) {
		State = state;
		this.notifyChanged = notifyChanged;
		SyncRulesFromState();
	}

	public HighlightGroupState State { get; }
	public string Id => State.Id;
	public bool IsFollow => State.IsFollow;
	public bool CanRename => !IsFollow;
	public bool CanDelete => !IsFollow;
	public IconNameEnum Icon => IsFollow ? IconNameEnum.Heart_Regular : IconNameEnum.Highlight_Regular;

	public ObservableCollection<HighlightRuleItem> Rules { get; } = [];

	public int RuleCount => Rules.Count;
	public bool HasRules => Rules.Count > 0;

	public string Name {
		get => State.Name;
		set {
			if (IsFollow || string.Equals(State.Name, value, StringComparison.Ordinal)) {
				return;
			}

			State.Name = value;
			RaisePropertyChanged(() => Name);
			RaisePropertyChanged(() => DisplayName);
			notifyChanged(false);
		}
	}

	public string DisplayName {
		get => IsFollow ? LocalizationService.Instance.Format(LocKeys.E621_TagsManagement_FollowedCloudSuffix, Name) : Name;
		set {
			if (!IsFollow) {
				Name = value;
			}
		}
	}

	public void RefreshLocalization() {
		RaisePropertyChanged(() => DisplayName);
		foreach (HighlightRuleItem rule in Rules) {
			rule.RefreshLocalization();
		}
	}

	public bool IsEnabled {
		get => State.IsEnabled;
		set {
			if (State.IsEnabled == value) {
				return;
			}

			State.IsEnabled = value;
			RaisePropertyChanged(() => IsEnabled);
			notifyChanged(false);
		}
	}

	public void SyncRulesFromState() {
		Rules.Clear();
		foreach (HighlightRuleState rule in State.Rules) {
			Rules.Add(new HighlightRuleItem(State, rule, notifyChanged));
		}

		RaisePropertyChanged(() => RuleCount);
		RaisePropertyChanged(() => HasRules);
	}

	public void RaiseRuleCount() {
		RaisePropertyChanged(() => RuleCount);
		RaisePropertyChanged(() => HasRules);
	}
}

internal sealed class ColorSwatchItem(string hex) : BindableBase {
	public string Hex { get; } = hex;
	public Brush Brush { get; } = HighlightBadge.CreateBrush(hex);
	public Brush ForegroundBrush { get; } = HighlightBadge.CreateContrastForeground(hex);

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}
}

internal sealed class GlyphChoiceItem(HighlightGlyphOption option) : BindableBase {
	public string Glyph { get; } = option.Glyph;
	public string Name { get; } = option.Name;
	public string DisplayName => option.DisplayName;
	public IconNameEnum Icon { get; } = FluentGlyphMap.FromGlyph(option.Glyph);

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}

	public void RefreshLocalization() => RaisePropertyChanged(() => DisplayName);
}
