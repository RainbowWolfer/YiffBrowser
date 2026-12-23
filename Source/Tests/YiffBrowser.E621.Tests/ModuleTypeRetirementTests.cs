using Xunit;
using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.Tests;

public class ModuleTypeRetirementTests {
	[Fact]
	public void E6AI_IsRetired_AndExcludedFromActiveModules() {
		Assert.True(ModuleType.E6AI.IsRetired());
		Assert.DoesNotContain(ModuleType.E6AI, ModuleTypeExtensions.ActiveModules);
	}

	[Theory]
	[InlineData(ModuleType.E621)]
	[InlineData(ModuleType.E926)]
	[InlineData(ModuleType.Floofgens)]
	[InlineData(ModuleType.BlepArt)]
	public void LiveSites_AreActive(ModuleType type) {
		Assert.False(type.IsRetired());
		Assert.Contains(type, ModuleTypeExtensions.ActiveModules);
	}

	[Fact]
	public void ActiveModules_KeepsEnumOrder() {
		Assert.Equal([ModuleType.E621, ModuleType.E926, ModuleType.Floofgens, ModuleType.BlepArt], ModuleTypeExtensions.ActiveModules);
	}

	[Fact]
	public void E6AI_EnumValue_StaysStable_ForSavedSessions() {
		// Saved profiles store module names and numeric values; the retired value must keep deserializing.
		Assert.Equal(1, (int)ModuleType.E6AI);
		Assert.True(Enum.TryParse("E6AI", ignoreCase: true, out ModuleType parsed));
		Assert.Equal(ModuleType.E6AI, parsed);
	}
}
