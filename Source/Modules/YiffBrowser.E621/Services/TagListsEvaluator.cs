using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public static class TagListsEvaluator {
	public static PostTagAppearance Evaluate(ModuleTagListsState? state, E621Post? post) {
		if (state == null || post == null) {
			return PostTagAppearance.Empty;
		}

		HashSet<string> tags = post.Tags?.GetAllTags() ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		return Evaluate(state, tags, post.Rating, post);
	}

	public static PostTagAppearance Evaluate(ModuleTagListsState state, ISet<string> tags, E621Rating rating, E621Post? post = null) {
		List<string> matchedLines = [];
		foreach (TagBlockGroupState group in state.BlockGroups ?? []) {
			if (!group.IsEnabled) {
				continue;
			}

			foreach (string line in group.Rules ?? []) {
				if (TagMatcher.MatchesBlacklistLine(tags, rating, line, post)) {
					matchedLines.Add(line.Trim());
				}
			}
		}

		List<HighlightBadge> highlights = [];
		foreach (HighlightGroupState group in state.HighlightGroups ?? []) {
			if (!group.IsEnabled) {
				continue;
			}

			foreach (HighlightRuleState rule in group.Rules ?? []) {
				if (!TagMatcher.MatchesAllTags(tags, rule.Tags, post)) {
					continue;
				}

				string tagsSummary = string.Join(" ", rule.Tags ?? []);
				highlights.Add(new HighlightBadge {
					Name = string.IsNullOrWhiteSpace(rule.Name) ? tagsSummary : rule.Name,
					TagsSummary = tagsSummary,
					Glyph = string.IsNullOrWhiteSpace(rule.Glyph) ? TagListDefaults.DefaultGlyph : rule.Glyph,
					Color = string.IsNullOrWhiteSpace(rule.Color) ? TagListDefaults.DefaultColor : rule.Color,
				});
			}
		}

		return new PostTagAppearance {
			IsBlacklisted = matchedLines.Count > 0,
			Hint = matchedLines.Count == 0 ? string.Empty : string.Join(" · ", matchedLines.Distinct(StringComparer.OrdinalIgnoreCase)),
			Highlights = highlights,
		};
	}
}
