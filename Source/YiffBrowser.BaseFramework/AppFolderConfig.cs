using RW.Base.WPF.Configs;
using RW.Base.WPF.Interfaces;
using System.IO;

namespace YiffBrowser.BaseFramework;

public class AppFolderConfig : FolderConfig {
	public static AppFolderConfig Instance { get => field!; private set; }

	public AppFolderConfig(IAppManager appManager) : base(appManager) => Instance = this;

	public string AppSettingsFilePath => Path.Combine(DataFolder, "AppSettings.json");
	public string AppProfileFilePath => Path.Combine(DataFolder, "AppProfile.json");
	public string DownloadsFilePath => Path.Combine(DataFolder, "Downloads.json");
	public string TrafficStatsFilePath => Path.Combine(DataFolder, "TrafficStats.json");

	public string E621ProfileFilePath => Path.Combine(DataFolder, "E621Profile.json");

	public string AppDatabaseFilePath => Path.Combine(DataFolder, "AppData.db");

}
