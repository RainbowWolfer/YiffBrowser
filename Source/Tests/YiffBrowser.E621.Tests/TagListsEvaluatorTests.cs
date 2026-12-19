using RW.Icons;
using Xunit;
using YiffBrowser.BaseFramework.Helpers;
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
		HighlightBadge named = new() { Name = "Favorites", TagsSummary = "wolf solo", GroupName = "Default" };
		HighlightBadge same = new() { Name = "wolf", TagsSummary = "wolf" };

		Assert.Equal("Favorites (wolf solo) · Default", named.ToolTipText);
		Assert.Equal("wolf", same.ToolTipText);
	}

	[Fact]
	public void HighlightBadge_contrast_foreground_adapts_to_swatch_luminance() {
		HighlightBadge light = new() { Color = "#ECEFF1" };
		HighlightBadge dark = new() { Color = "#3F51B5" };

		Assert.NotEqual(System.Windows.Media.Brushes.White, light.ForegroundBrush);
		Assert.Equal(System.Windows.Media.Brushes.White, dark.ForegroundBrush);
	}

	[Fact]
	public void BuildHighlightBadgesByTag_maps_only_positive_plain_tags_of_matched_rules() {
		ModuleTagListsState state = new() {
			HighlightGroups = [
				new HighlightGroupState {
					Id = "g1",
					Name = "Custom",
					IsEnabled = true,
					Rules = [
						new HighlightRuleState { Id = "r1", Name = "Combo", Tags = ["wolf", "solo", "-feral", "rating:s"] },
						new HighlightRuleState { Id = "r2", Name = "Missed", Tags = ["wolf", "missing_tag"] },
					],
				},
			],
		};

		PostTagAppearance appearance = TagListsEvaluator.Evaluate(state, Tags("wolf", "solo"), E621Rating.Safe);
		Dictionary<string, List<HighlightBadge>> map = TagListsEvaluator.BuildHighlightBadgesByTag(appearance);

		Assert.True(map.TryGetValue("wolf", out List<HighlightBadge>? wolfBadges));
		Assert.Single(wolfBadges);
		Assert.Equal("r1", wolfBadges[0].RuleId);
		Assert.Equal("g1", wolfBadges[0].GroupId);
		Assert.Equal("Custom", wolfBadges[0].GroupName);
		Assert.True(map.ContainsKey("solo"));
		Assert.False(map.ContainsKey("-feral"));
		Assert.False(map.ContainsKey("feral"));
		Assert.False(map.ContainsKey("rating:s"));
	}

	[Fact]
	public void BuildBlockLinesByTag_maps_matched_block_rules_to_positive_plain_tags() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = true,
					Rules = ["gore -mild rating:e", "scat"],
				},
			],
		};

		PostTagAppearance appearance = TagListsEvaluator.Evaluate(state, Tags("gore", "wolf"), E621Rating.Explicit);
		Dictionary<string, List<string>> map = TagListsEvaluator.BuildBlockLinesByTag(appearance);

		Assert.True(map.TryGetValue("gore", out List<string>? lines));
		Assert.Single(lines);
		Assert.Equal("gore -mild rating:e", lines[0]);
		Assert.False(map.ContainsKey("mild"));
		Assert.False(map.ContainsKey("rating:e"));
		Assert.False(map.ContainsKey("scat"));
	}

	[Fact]
	public void Boolean_Highlight_Rule_Matches_And_Maps_Positive_Tags_Only() {
		ModuleTagListsState state = new() {
			HighlightGroups = [
				new HighlightGroupState {
					Id = "g1",
					Name = "Canines",
					IsEnabled = true,
					Rules = [
						new HighlightRuleState {
							Id = "r1",
							Name = "Anthro Canine",
							Tags = ["(wolf", "|", "fox)", "anthro", "-(feral", "|", "cub)"],
						},
					],
				},
			],
		};

		PostTagAppearance hit = TagListsEvaluator.Evaluate(state, Tags("fox", "anthro"), E621Rating.Safe);
		Assert.Single(hit.Highlights);

		Dictionary<string, List<HighlightBadge>> byTag = TagListsEvaluator.BuildHighlightBadgesByTag(hit);
		Assert.True(byTag.ContainsKey("wolf"));
		Assert.True(byTag.ContainsKey("fox"));
		Assert.True(byTag.ContainsKey("anthro"));
		Assert.False(byTag.ContainsKey("feral"));
		Assert.False(byTag.ContainsKey("cub"));
		Assert.False(byTag.ContainsKey("|"));

		PostTagAppearance excluded = TagListsEvaluator.Evaluate(state, Tags("fox", "anthro", "feral"), E621Rating.Safe);
		Assert.Empty(excluded.Highlights);
	}

	[Fact]
	public void TagListDefaults_Glyphs_All_Resolve_To_Unique_Valid_Icons() {
		Assert.True(TagListDefaults.Glyphs.Length >= 40);
		HashSet<string> glyphs = new(StringComparer.OrdinalIgnoreCase);
		HashSet<IconNameEnum> icons = [];

		foreach (HighlightGlyphOption option in TagListDefaults.Glyphs) {
			Assert.False(string.IsNullOrWhiteSpace(option.Glyph));
			Assert.False(string.IsNullOrWhiteSpace(option.Name));
			Assert.True(glyphs.Add(option.Glyph), $"Duplicate glyph: {option.Glyph}");

			IconNameEnum icon = FluentGlyphMap.FromGlyph(option.Glyph);
			Assert.NotEqual(IconNameEnum.Empty, icon);
			Assert.True(icons.Add(icon), $"Duplicate resolved icon: {icon} ({option.Name})");
		}
	}

	[Fact]
	public void FluentGlyphMap_Resolves_Legacy_V1_Enum_Names_For_Profile_Compatibility() {
		Assert.Equal(IconNameEnum.Premium_Regular, FluentGlyphMap.FromGlyph("Premium"));
		Assert.Equal(IconNameEnum.AnimalCat_Regular, FluentGlyphMap.FromGlyph("AnimalCat"));
		Assert.Equal(IconNameEnum.LockClosed_Regular, FluentGlyphMap.FromGlyph("LockClosed"));
		Assert.Equal(IconNameEnum.Person_Filled, FluentGlyphMap.FromGlyph("PersonFilled"));
		Assert.Equal(IconNameEnum.Heart_Filled, FluentGlyphMap.FromGlyph("HeartFilled"));
		Assert.Equal(IconNameEnum.EyeOpen, FluentGlyphMap.FromGlyph("EyeOpen"));
	}
}
