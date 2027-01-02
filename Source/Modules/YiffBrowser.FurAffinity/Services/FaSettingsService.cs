using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Services;
using System.IO;
using YiffBrowser.BaseFramework;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

public interface IFaSettingsService : ISettingsServiceBase<FaSettingsModel> {
	event EventHandler? SettingsChanged;
	string GetEffectiveDownloadFolder();
	void NotifySettingsChanged();
}

internal sealed class FaSettingsService : JsonSettingsServiceBase<FaSettingsModel>, ISingletonDependency, IFaSettingsService {
	private readonly AppFolderConfig folderConfig;

	public event EventHandler? SettingsChanged;

	public FaSettingsService(AppFolderConfig folderConfig) {
		this.folderConfig = folderConfig;
		LoadSettings();
		Model.Normalize();
	}

	public override string FilePath => folderConfig.FurAffinitySettingsFilePath;
	public override FaSettingsModel GetDefaultModel() => new() {
		DownloadFolder = GetDefaultDownloadFolder(),
	};

	public string GetEffectiveDownloadFolder() {
		string configured = (Model.DownloadFolder ?? string.Empty).Trim();
		if (configured.Length > 0) {
			return configured;
		}
		return GetDefaultDownloadFolder();
	}

	public void NotifySettingsChanged() {
		Model.Normalize();
		SettingsChanged?.Invoke(this, EventArgs.Empty);
	}

	public override void SaveSettings() {
		Model.Normalize();
		base.SaveSettings();
		SettingsChanged?.Invoke(this, EventArgs.Empty);
	}

	private string GetDefaultDownloadFolder() =>
		Path.Combine(folderConfig.TargetFolder, "Downloads", "FurAffinity");
}
