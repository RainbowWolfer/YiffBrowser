using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Models;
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

		PostTagAppearance appearance = TagListsEvaluator.Evaluate(state, Tags("gore"), E621Rating.Explicit);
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

		PostTagAppearance appearance = TagListsEvaluator.Evaluate(state, Tags("gore", "canine"), E621Rating.Explicit);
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

		PostTagAppearance hit = TagListsEvaluator.Evaluate(state, Tags("feet", "cum"), E621Rating.Safe);
		Assert.False(hit.IsBlacklisted);
		Assert.Single(hit.Highlights);
		Assert.Equal("feet+cum", hit.Highlights[0].Name);
		Assert.Equal("#FF9800", hit.Highlights[0].Color);

		PostTagAppearance miss = TagListsEvaluator.Evaluate(state, Tags("feet"), E621Rating.Safe);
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

		PostTagAppearance appearance = TagListsEvaluator.Evaluate(state, Tags("wolf", "male"), E621Rating.Safe);
		Assert.Equal(2, appearance.Highlights.Count);
	}

	[Fact]
	public void Block_Meta_Tokens_Use_Post_Fields() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = true,
					Rules = ["score:>=10 type:png"],
				},
			],
		};

		E621Post hit = new() {
			Rating = E621Rating.Safe,
			Score = new Score { Total = 15 },
			File = new YiffBrowser.E621.Models.E621.File { Ext = "png" },
			Tags = new Tags { General = ["wolf"] },
		};
		E621Post miss = new() {
			Rating = E621Rating.Safe,
			Score = new Score { Total = 2 },
			File = new YiffBrowser.E621.Models.E621.File { Ext = "png" },
			Tags = new Tags { General = ["wolf"] },
		};

		Assert.True(TagListsEvaluator.Evaluate(state, hit).IsBlacklisted);
		Assert.False(TagListsEvaluator.Evaluate(state, miss).IsBlacklisted);
	}

	[Fact]
	public void HighlightBadge_ToolTipText_includes_tags_only_when_different_from_name() {
		HighlightBadge named = new() { Name = "Favorites", TagsSummary = "wolf solo" };
		HighlightBadge same = new() { Name = "wolf", TagsSummary = "wolf" };

		Assert.Equal("Favorites (wolf solo)", named.ToolTipText);
		Assert.Equal("wolf", same.ToolTipText);
	}

	[Fact]
	public void HighlightBadge_contrast_foreground_adapts_to_swatch_luminance() {
		HighlightBadge light = new() { Color = "#ECEFF1" };
		HighlightBadge dark = new() { Color = "#3F51B5" };

		Assert.NotEqual(System.Windows.Media.Brushes.White, light.ForegroundBrush);
		Assert.Equal(System.Windows.Media.Brushes.White, dark.ForegroundBrush);
	}
}
