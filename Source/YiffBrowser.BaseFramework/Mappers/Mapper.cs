using Mapster;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.BaseFramework.Mappers;

internal class Mapper : IRegister {
	public void Register(TypeAdapterConfig config) {
		config.NewConfig<ShortcutSettingsModel, ShortcutSettingsModel>()
			.MapWith(src => src == null ? new ShortcutSettingsModel() : src.Clone());
		config.NewConfig<AppSettingsModel, AppSettingsModel>();
		config.NewConfig<AppProfileModel, AppProfileModel>();
	}
}
