using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class TagListsEvaluatorTests {
	private static HashSet<string> Tags(params string[] tags) => new(tags, StringComparer.OrdinalIgnoreCase);

	[Fact]
	public void Disabled_Block_Group_Does_Not_Match() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = false,
					Rules = ["gore"],
				},
			],
		};

		var appearance = TagListsEvaluator.Evaluate(state, Tags("gore"), E621Rating.Explicit);
		Assert.False(appearance.IsBlacklisted);
	}

	[Fact]
	public void Enabled_Block_Group_Matches_And_Hints() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = true,
					Rules = ["gore", "scat"],
				},
			],
		};

		var appearance = TagListsEvaluator.Evaluate(state, Tags("gore", "canine"), E621Rating.Explicit);
		Assert.True(appearance.IsBlacklisted);
		Assert.Equal("gore", appearance.Hint);
	}

	[Fact]
	public void Highlight_Only_From_Enabled_Groups() {
		ModuleTagListsState state = new() {
			HighlightGroups = [
				new HighlightGroupState {
					IsEnabled = false,
					Rules = [
						new HighlightRuleState {
							Name = "off",
							Tags = ["feet", "cum"],
							Color = "#FF0000",
							Glyph = "A",
						},
					],
				},
				new HighlightGroupState {
					IsEnabled = true,
					Rules = [
						new HighlightRuleState {
							Name = "feet+cum",
							Tags = ["feet", "cum"],
							Color = "#FF9800",
							Glyph = "C",
						},
					],
				},
			],
		};

		var hit = TagListsEvaluator.Evaluate(state, Tags("feet", "cum"), E621Rating.Safe);
		Assert.False(hit.IsBlacklisted);
		Assert.Single(hit.Highlights);
		Assert.Equal("feet+cum", hit.Highlights[0].Name);
		Assert.Equal("#FF9800", hit.Highlights[0].Color);

		var miss = TagListsEvaluator.Evaluate(state, Tags("feet"), E621Rating.Safe);
		Assert.Empty(miss.Highlights);
	}

	[Fact]
	public void Multiple_Highlight_Rules_Can_Hit_The_Same_Post() {
		ModuleTagListsState state = new() {
			HighlightGroups = [
				new HighlightGroupState {
					IsEnabled = true,
					Rules = [
						new HighlightRuleState { Name = "a", Tags = ["wolf"] },
						new HighlightRuleState { Name = "b", Tags = ["male"] },
					],
				},
			],
		};

		var appearance = TagListsEvaluator.Evaluate(state, Tags("wolf", "male"), E621Rating.Safe);
		Assert.Equal(2, appearance.Highlights.Count);
	}
}
