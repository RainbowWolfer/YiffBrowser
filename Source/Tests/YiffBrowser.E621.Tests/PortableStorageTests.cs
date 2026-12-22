using RW.Base.WPF.Configs;
using System.IO;
using Xunit;
using YiffBrowser.BaseFramework;

namespace YiffBrowser.E621.Tests;

public sealed class PortableStorageTests : IDisposable {
	private readonly string tempRoot;
	private readonly string appDir;
	private readonly string localAppDataDir;

	public PortableStorageTests() {
		tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_PortableTests_{Guid.NewGuid():N}");
		appDir = Path.Combine(tempRoot, "App");
		localAppDataDir = Path.Combine(tempRoot, "LocalAppData");
		Directory.CreateDirectory(appDir);
		Directory.CreateDirectory(localAppDataDir);
	}

	public void Dispose() {
		try {
			if (Directory.Exists(tempRoot)) {
				Directory.Delete(tempRoot, recursive: true);
			}
		} catch (IOException) {
		}
	}

	[Fact]
	public void StandardMode_WithoutMarker_UsesLocalAppDataAndDoesNotCreateUserData() {
		AppFolderConfig config = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);
		config.Initialize();

		string expectedTarget = Path.Combine(localAppDataDir, "RainbowWolfer", "YiffBrowser");
		Assert.False(config.IsPortableMode);
		Assert.Equal(expectedTarget, config.TargetFolder);
		Assert.Equal(Path.Combine(expectedTarget, "Data"), config.DataFolder);
		Assert.Equal(Path.Combine(expectedTarget, "Logs"), config.LoggingFolder);
		Assert.Equal(Path.Combine(expectedTarget, "Debug"), config.DebugFolder);
		Assert.False(Directory.Exists(Path.Combine(appDir, AppFolderConfig.PortableDataDirectoryName)));

		FolderConfig baseView = config;
		Assert.Equal(expectedTarget, baseView.TargetFolder);
		Assert.Equal(Path.Combine(expectedTarget, "Data"), baseView.DataFolder);
	}

	[Fact]
	public void PortableMode_WithMarker_UsesUserDataAndNeverCreatesLocalAppDataFolder() {
		File.WriteAllText(Path.Combine(appDir, AppFolderConfig.PortableMarkerFileName), AppFolderConfig.PortableMarkerContent);

		AppFolderConfig config = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);
		config.Initialize();

		string expectedPortableRoot = Path.Combine(appDir, AppFolderConfig.PortableDataDirectoryName);
		string untouchedStandardRoot = Path.Combine(localAppDataDir, "RainbowWolfer", "YiffBrowser");

		Assert.True(config.IsPortableMode);
		Assert.Equal(expectedPortableRoot, config.TargetFolder);
		Assert.Equal(Path.Combine(expectedPortableRoot, "Data"), config.DataFolder);
		Assert.Equal(Path.Combine(expectedPortableRoot, "Logs"), config.LoggingFolder);
		Assert.Equal(Path.Combine(expectedPortableRoot, "Debug"), config.DebugFolder);
		Assert.True(Directory.Exists(Path.Combine(expectedPortableRoot, "Data")));
		Assert.False(Directory.Exists(untouchedStandardRoot));

		FolderConfig baseView = config;
		Assert.Equal(expectedPortableRoot, baseView.TargetFolder);
		Assert.Equal(Path.Combine(expectedPortableRoot, "Debug"), baseView.DebugFolder);
		Assert.False(Directory.Exists(untouchedStandardRoot));
	}

	[Fact]
	public void CanEnablePortableMode_WhenUninstallerExeExists_ReturnsFalse() {
		File.WriteAllText(Path.Combine(appDir, AppFolderConfig.UninstallerExeFileName), string.Empty);

		AppFolderConfig config = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);

		bool allowed = config.CanEnablePortableMode(out string reason);
		Assert.False(allowed);
		Assert.False(string.IsNullOrWhiteSpace(reason));
		Assert.False(config.CanSwitchStorageMode(out _));
	}

	[Fact]
	public void ExecutePendingSwitchAfterShutdown_RoundTripsStandardAndPortableWithDataCopy() {
		AppFolderConfig standardConfig = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);
		standardConfig.Initialize();
		File.WriteAllText(standardConfig.AppSettingsFilePath, "{\"theme\":\"dark\"}");
		File.WriteAllText(standardConfig.AppProfileFilePath, "{\"tabs\":3}");

		standardConfig.ScheduleStorageModeSwitch(targetPortable: true, copyCurrentData: true, restartExecutablePath: null);
		standardConfig.ExecutePendingSwitchAfterShutdown();

		Assert.True(File.Exists(Path.Combine(appDir, AppFolderConfig.PortableMarkerFileName)));

		AppFolderConfig portableConfig = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);
		Assert.True(portableConfig.IsPortableMode);
		Assert.Equal("{\"theme\":\"dark\"}", File.ReadAllText(portableConfig.AppSettingsFilePath));
		Assert.Equal("{\"tabs\":3}", File.ReadAllText(portableConfig.AppProfileFilePath));

		// Simulate open log leftover in UserData\Logs while switching back to Standard AppData
		Directory.CreateDirectory(portableConfig.LoggingFolder);
		File.WriteAllText(Path.Combine(portableConfig.LoggingFolder, "app.log"), "active log");
		File.WriteAllText(portableConfig.AppProfileFilePath, "{\"tabs\":5}");

		portableConfig.ScheduleStorageModeSwitch(targetPortable: false, copyCurrentData: true, restartExecutablePath: null);
		portableConfig.ExecutePendingSwitchAfterShutdown();

		Assert.False(File.Exists(Path.Combine(appDir, AppFolderConfig.PortableMarkerFileName)));

		AppFolderConfig reloadedStandard = new(new AppManagerEx(), appDir, localAppDataDir, setGlobalInstance: false);
		Assert.False(reloadedStandard.IsPortableMode);
		Assert.Equal("{\"tabs\":5}", File.ReadAllText(reloadedStandard.AppProfileFilePath));
	}
}
