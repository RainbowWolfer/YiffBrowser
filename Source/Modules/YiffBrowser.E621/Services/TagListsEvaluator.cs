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
				if (!TagMatcher.MatchesAllTags(tags, rule.Tags, post, rating)) {
					continue;
				}

				string tagsSummary = string.Join(" ", rule.Tags ?? []);
				highlights.Add(new HighlightBadge {
					RuleId = rule.Id,
					GroupId = group.Id,
					GroupName = group.Name,
					IsFollow = group.IsFollow,
					Name = string.IsNullOrWhiteSpace(rule.Name) ? tagsSummary : rule.Name,
					TagsSummary = tagsSummary,
					Tags = rule.Tags?.ToArray() ?? [],
					Glyph = string.IsNullOrWhiteSpace(rule.Glyph) ? TagListDefaults.DefaultGlyph : rule.Glyph,
					Color = string.IsNullOrWhiteSpace(rule.Color) ? TagListDefaults.DefaultColor : rule.Color,
				});
			}
		}

		string[] distinctMatchedLines = [.. matchedLines.Distinct(StringComparer.OrdinalIgnoreCase)];
		return new PostTagAppearance {
			IsBlacklisted = distinctMatchedLines.Length > 0,
			Hint = distinctMatchedLines.Length == 0 ? string.Empty : string.Join(" · ", distinctMatchedLines),
			MatchedBlockLines = distinctMatchedLines,
			Highlights = highlights,
		};
	}

	public static IEnumerable<string> ExtractPositivePlainTags(IEnumerable<string> tokens) {
		foreach (string raw in tokens) {
			string token = raw.Trim();
			if (token.Length == 0 || token[0] == '-' || token.Contains(':')) {
				continue;
			}

			yield return token.ToLowerInvariant();
		}
	}

	public static Dictionary<string, List<HighlightBadge>> BuildHighlightBadgesByTag(PostTagAppearance appearance) {
		Dictionary<string, List<HighlightBadge>> map = new(StringComparer.OrdinalIgnoreCase);
		foreach (HighlightBadge badge in appearance.Highlights) {
			foreach (string tag in ExtractPositivePlainTags(badge.Tags).Distinct(StringComparer.OrdinalIgnoreCase)) {
				if (!map.TryGetValue(tag, out List<HighlightBadge>? list)) {
					list = [];
					map[tag] = list;
				}

				list.Add(badge);
			}
		}

		return map;
	}

	public static Dictionary<string, List<string>> BuildBlockLinesByTag(PostTagAppearance appearance) {
		Dictionary<string, List<string>> map = new(StringComparer.OrdinalIgnoreCase);
		foreach (string line in appearance.MatchedBlockLines) {
			string[] tokens = TagMatcher.SplitTokens(line);
			foreach (string tag in ExtractPositivePlainTags(tokens).Distinct(StringComparer.OrdinalIgnoreCase)) {
				if (!map.TryGetValue(tag, out List<string>? list)) {
					list = [];
					map[tag] = list;
				}

				if (!list.Contains(line, StringComparer.OrdinalIgnoreCase)) {
					list.Add(line);
				}
			}
		}

		return map;
	}
}
