using Newtonsoft.Json;
using Xunit;
using YiffBrowser.E621.Models;

namespace YiffBrowser.E621.Tests;

public class E621ProfileModelTests {

	[Fact]
	public void Json_roundtrip_keeps_login_fields() {
		E621ProfileModel model = new() {
			E621_Username = "rainbow",
			E621_ApiKey = "secret-key",
			E6AI_Username = "ai-user",
			E6AI_ApiKey = "ai-key",
			E926_Username = "safe-user",
			E926_ApiKey = "safe-key",
			ModuleCredentials = new(StringComparer.OrdinalIgnoreCase) {
				["Floofgens"] = new ModuleCredentialModel { Username = "floof-user", ApiKey = "floof-key" },
				["BlepArt"] = new ModuleCredentialModel { Username = "blep-user", ApiKey = "blep-key" },
			},
			LastCustomDownloadPath = @"D:\dl",
		};

		string json = JsonConvert.SerializeObject(model, Formatting.Indented);
		E621ProfileModel? loaded = JsonConvert.DeserializeObject<E621ProfileModel>(json);

		Assert.NotNull(loaded);
		Assert.Equal("rainbow", loaded.E621_Username);
		Assert.Equal("secret-key", loaded.E621_ApiKey);
		Assert.Equal("ai-user", loaded.E6AI_Username);
		Assert.Equal("ai-key", loaded.E6AI_ApiKey);
		Assert.Equal("safe-user", loaded.E926_Username);
		Assert.Equal("safe-key", loaded.E926_ApiKey);
		Assert.Equal("floof-user", loaded.ModuleCredentials["Floofgens"].Username);
		Assert.Equal("floof-key", loaded.ModuleCredentials["Floofgens"].ApiKey);
		Assert.Equal("blep-user", loaded.ModuleCredentials["BlepArt"].Username);
		Assert.Equal("blep-key", loaded.ModuleCredentials["BlepArt"].ApiKey);
		Assert.Equal(@"D:\dl", loaded.LastCustomDownloadPath);
	}

	[Fact]
	public void Default_model_has_no_login() {
		E621ProfileModel model = new();
		Assert.Null(model.E621_Username);
		Assert.Null(model.E621_ApiKey);
	}
}
