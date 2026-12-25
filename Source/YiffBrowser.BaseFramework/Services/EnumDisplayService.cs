using RW.Base.WPF.Interfaces;
using RW.Common.Interfaces;
using RW.Common.Utilities;
using RW.Common.WPF.Converters;
using System.Reflection;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Services;

public class EnumDisplayService : IAppInitializeAsync {
	string IAppInitializeAsync.Description => "Loading Enum Display Service";

	int IPriority.Priority => IntPriority.High;

	public static EnumDisplayManagerBase EnumDisplayManager { get; } = new LocalizedEnumDisplayManager();

	async Task IAppInitializeAsync.AppInitializeAsync(IStatusReport splashScreenViewModel) {
		EnumDisplayConverter.EnumDisplayManager = EnumDisplayManager;
		await Task.CompletedTask;
	}

	private sealed class LocalizedEnumDisplayManager() : EnumDisplayManagerBase(typeof(AppStrings)) {
		public override string GetDisplayText(Enum? @enum) =>
			@enum == null ? string.Empty : LocalizationService.Instance.GetEnumDisplay(@enum);

		protected override string HandleFieldInfo(FieldInfo fieldInfo) {
			if (fieldInfo.DeclaringType is { IsEnum: true } enumType) {
				object? raw = fieldInfo.GetRawConstantValue();
				if (raw != null) {
					return LocalizationService.Instance.GetEnumDisplay(enumType, raw);
				}
			}
			return base.HandleFieldInfo(fieldInfo);
		}
	}
}

public static class EnumDisplayExtensions {
	public static string GetEnumDisplay(this Enum @enum) => LocalizationService.Instance.GetEnumDisplay(@enum);
}