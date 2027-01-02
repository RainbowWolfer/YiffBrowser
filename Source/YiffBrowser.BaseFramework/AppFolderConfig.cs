using RW.Base.WPF.Configs;
using RW.Base.WPF.Interfaces;
using System.Diagnostics;
using System.IO;

namespace YiffBrowser.BaseFramework;

public class AppFolderConfig : FolderConfig, IFolderConfig {
	public const string PortableMarkerFileName = ".portable";
	public const string PortableDataDirectoryName = "UserData";
	public const string UninstallerExeFileName = "unins000.exe";
	public const string PortableMarkerContent = "Yiff Browser portable mode marker. Delete this file to store data in Windows LocalAppData.\r\n";

	public static AppFolderConfig Instance { get => field!; private set; }

	private readonly string effectiveAppFolder;
	private readonly string effectiveLocalFolder;
	private readonly string baseStandardTargetFolder;
	private readonly string standardTargetFolder;

	private PendingStorageModeSwitch? pendingSwitch;

	public AppFolderConfig(IAppManager appManager)
		: this(appManager, appFolderOverride: null, localFolderOverride: null, setGlobalInstance: true) {
	}

	internal AppFolderConfig(
		IAppManager appManager,
		string? appFolderOverride,
		string? localFolderOverride,
		bool setGlobalInstance = false
	) : base(appManager) {
		effectiveAppFolder = NormalizeDirectoryPath(appFolderOverride ?? base.AppFolder);
		effectiveLocalFolder = NormalizeDirectoryPath(localFolderOverride ?? base.LocalFolder);
		baseStandardTargetFolder = Path.Combine(NormalizeDirectoryPath(base.LocalFolder), $"{appManager.Author}", $"{appManager.AppName}");
		standardTargetFolder = Path.Combine(effectiveLocalFolder, $"{appManager.Author}", $"{appManager.AppName}");
		IsPortableMode = ResolvePortableModeAtStartup();

		if (setGlobalInstance) {
			Instance = this;
		}
	}

	public new string AppFolder => effectiveAppFolder;
	public new string LocalFolder => effectiveLocalFolder;
	public new string LocalAppFolder => EnsureDirectory(standardTargetFolder);

	public string StandardTargetFolder => standardTargetFolder;
	public string PortableTargetFolder => Path.Combine(effectiveAppFolder, PortableDataDirectoryName);
	public string PortableMarkerFilePath => Path.Combine(effectiveAppFolder, PortableMarkerFileName);

	public bool IsPortableMode { get; }
	public bool HasPendingStorageModeSwitch => pendingSwitch != null;

	public new string TargetFolder => IsPortableMode ? PortableTargetFolder : standardTargetFolder;
	public new string LoggingFolder => EnsureDirectory(Path.Combine(TargetFolder, "Logs"));
	public new string DataFolder => EnsureDirectory(Path.Combine(TargetFolder, "Data"));
	public new string DebugFolder => EnsureDirectory(Path.Combine(TargetFolder, "Debug"));

	public string AppSettingsFilePath => Path.Combine(DataFolder, "AppSettings.json");
	public string AppProfileFilePath => Path.Combine(DataFolder, "AppProfile.json");
	public string DownloadsFilePath => Path.Combine(DataFolder, "Downloads.json");
	public string TrafficStatsFilePath => Path.Combine(DataFolder, "TrafficStats.json");
	public string E621ProfileFilePath => Path.Combine(DataFolder, "E621Profile.json");
	public string FurAffinityProfileFilePath => Path.Combine(DataFolder, "FurAffinityProfile.json");
	public string FurAffinitySettingsFilePath => Path.Combine(DataFolder, "FurAffinitySettings.json");
	public string FurAffinityWebView2DataFolder => EnsureDirectory(Path.Combine(DataFolder, "WebView2", "FurAffinity"));
	public string AppDatabaseFilePath => Path.Combine(DataFolder, "AppData.db");

	public override void Initialize() {
		_ = EnsureDirectory(TargetFolder);
		_ = LoggingFolder;
		_ = DataFolder;
		_ = DebugFolder;

		DebugConfig.Print?.Invoke(AppFolder);
		DebugConfig.Print?.Invoke(TargetFolder);
	}

	public bool CanSwitchStorageMode(out string unavailableReason) {
		if (IsPortableMode) {
			if (!TryProbeDirectoryWriteAccess(effectiveAppFolder)) {
				unavailableReason = "Executable folder is read-only; cannot remove the .portable marker file.";
				return false;
			}

			unavailableReason = string.Empty;
			return true;
		}

		return CanEnablePortableMode(out unavailableReason);
	}

	public bool CanEnablePortableMode(out string unavailableReason) {
		if (File.Exists(Path.Combine(effectiveAppFolder, UninstallerExeFileName))) {
			unavailableReason = "Installed via the Windows installer; uses AppData\\Local so upgrades and uninstallation manage user data cleanly.";
			return false;
		}

		if (IsUnderProtectedSystemDirectory(effectiveAppFolder)) {
			unavailableReason = "Executable is located inside a protected Windows system directory without write access.";
			return false;
		}

		if (!TryProbeDirectoryWriteAccess(effectiveAppFolder)) {
			unavailableReason = "Executable folder is read-only or requires administrator privileges.";
			return false;
		}

		unavailableReason = string.Empty;
		return true;
	}

	public void ScheduleStorageModeSwitch(bool targetPortable, bool copyCurrentData, string? restartExecutablePath) {
		pendingSwitch = new PendingStorageModeSwitch(targetPortable, copyCurrentData, restartExecutablePath);
	}

	public void ExecutePendingSwitchAfterShutdown() {
		PendingStorageModeSwitch? scheduled = pendingSwitch;
		if (scheduled == null) {
			return;
		}

		pendingSwitch = null;

		string sourceDataFolder = Path.Combine(TargetFolder, "Data");
		string destinationRootFolder = scheduled.TargetPortable ? PortableTargetFolder : StandardTargetFolder;
		string destinationDataFolder = Path.Combine(destinationRootFolder, "Data");

		Directory.CreateDirectory(destinationDataFolder);

		if (scheduled.CopyCurrentData && Directory.Exists(sourceDataFolder)) {
			CopyDirectoryContents(sourceDataFolder, destinationDataFolder);
		}

		if (scheduled.TargetPortable) {
			File.WriteAllText(PortableMarkerFilePath, PortableMarkerContent);
		} else if (File.Exists(PortableMarkerFilePath)) {
			File.Delete(PortableMarkerFilePath);
		}

		if (!string.IsNullOrWhiteSpace(scheduled.RestartExecutablePath) && File.Exists(scheduled.RestartExecutablePath)) {
			ProcessStartInfo startInfo = new() {
				FileName = scheduled.RestartExecutablePath,
				WorkingDirectory = effectiveAppFolder,
				UseShellExecute = true,
			};
			_ = Process.Start(startInfo);
		}
	}

	internal static void CopyDirectoryContents(string sourceDir, string destinationDir) {
		string normalizedSource = NormalizeDirectoryPath(sourceDir);
		string normalizedDest = NormalizeDirectoryPath(destinationDir);
		if (string.Equals(normalizedSource, normalizedDest, StringComparison.OrdinalIgnoreCase)) {
			return;
		}

		Directory.CreateDirectory(normalizedDest);

		foreach (string filePath in Directory.GetFiles(normalizedSource)) {
			string destFilePath = Path.Combine(normalizedDest, Path.GetFileName(filePath));
			File.Copy(filePath, destFilePath, overwrite: true);
		}

		foreach (string subDir in Directory.GetDirectories(normalizedSource)) {
			string destSubDir = Path.Combine(normalizedDest, Path.GetFileName(subDir));
			CopyDirectoryContents(subDir, destSubDir);
		}
	}

	private bool ResolvePortableModeAtStartup() {
		if (!File.Exists(PortableMarkerFilePath)) {
			return false;
		}

		try {
			_ = Directory.CreateDirectory(PortableTargetFolder);
			return TryProbeDirectoryWriteAccess(PortableTargetFolder);
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			DebugConfig.Print?.Invoke(ex.ToString());
			return false;
		}
	}

	protected override string GetFolderPath(string path) {
		if (!string.IsNullOrEmpty(path)) {
			string normalizedPath = NormalizeDirectoryPath(path);
			string activeTarget = TargetFolder;

			if (!string.IsNullOrEmpty(baseStandardTargetFolder)) {
				if (string.Equals(normalizedPath, baseStandardTargetFolder, StringComparison.OrdinalIgnoreCase)) {
					normalizedPath = activeTarget;
				} else if (normalizedPath.StartsWith(baseStandardTargetFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
					string relativeSuffix = normalizedPath[(baseStandardTargetFolder.Length + 1)..];
					normalizedPath = Path.Combine(activeTarget, relativeSuffix);
				}
			}

			if (IsPortableMode && !string.IsNullOrEmpty(standardTargetFolder)) {
				if (string.Equals(normalizedPath, standardTargetFolder, StringComparison.OrdinalIgnoreCase)) {
					normalizedPath = PortableTargetFolder;
				} else if (normalizedPath.StartsWith(standardTargetFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
					string relativeSuffix = normalizedPath[(standardTargetFolder.Length + 1)..];
					normalizedPath = Path.Combine(PortableTargetFolder, relativeSuffix);
				}
			}

			path = normalizedPath;
		}

		return base.GetFolderPath(path);
	}

	private string EnsureDirectory(string path) => base.GetFolderPath(path);

	private static string NormalizeDirectoryPath(string path) =>
		Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

	private static bool IsUnderProtectedSystemDirectory(string folderPath) {
		Environment.SpecialFolder[] protectedRoots = [
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86,
			Environment.SpecialFolder.Windows,
			Environment.SpecialFolder.System,
			Environment.SpecialFolder.SystemX86,
		];

		foreach (Environment.SpecialFolder specialFolder in protectedRoots) {
			string root = Environment.GetFolderPath(specialFolder);
			if (string.IsNullOrWhiteSpace(root)) {
				continue;
			}

			string normalizedRoot = NormalizeDirectoryPath(root);
			if (string.Equals(folderPath, normalizedRoot, StringComparison.OrdinalIgnoreCase)
				|| folderPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}

		return false;
	}

	private static bool TryProbeDirectoryWriteAccess(string directoryPath) {
		try {
			if (!Directory.Exists(directoryPath)) {
				return false;
			}

			string probeFile = Path.Combine(directoryPath, $".yb-write-probe-{Guid.NewGuid():N}.tmp");
			using FileStream stream = new(
				probeFile,
				FileMode.CreateNew,
				FileAccess.Write,
				FileShare.None,
				bufferSize: 1,
				FileOptions.DeleteOnClose);
			return true;
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	private sealed record PendingStorageModeSwitch(
		bool TargetPortable,
		bool CopyCurrentData,
		string? RestartExecutablePath
	);
}
