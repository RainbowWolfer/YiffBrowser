using Newtonsoft.Json;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Services;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

public interface IFaProfileService : ISettingsServiceBase<FaProfileModel> {
	void ScheduleSave();
	void FlushSave();
}

internal sealed class FaProfileService : JsonSettingsServiceBase<FaProfileModel>, ISingletonDependency, IFaProfileService {
	private readonly AppFolderConfig folderConfig;
	private readonly DebouncedAction debouncedSave;

	public FaProfileService(AppFolderConfig folderConfig) {
		this.folderConfig = folderConfig;
		debouncedSave = new DebouncedAction(TimeSpan.FromMilliseconds(500), EnqueueBackgroundSave);
		LoadSettings();
		SessionFlushRegistry.Register(FlushSave);
	}

	public override string FilePath => folderConfig.FurAffinityProfileFilePath;
	public override FaProfileModel GetDefaultModel() => new();

	public void ScheduleSave() => debouncedSave.Schedule();

	public void FlushSave() {
		try {
			debouncedSave.Cancel();
			WriteSnapshotSynchronously();
		} catch {
			// Best-effort profile persistence.
		}
	}

	public override void SaveSettings() {
		debouncedSave.Cancel();
		WriteSnapshotSynchronously();
	}

	private void EnqueueBackgroundSave() {
		try {
			string json = JsonConvert.SerializeObject(Model, Formatting.Indented);
			BackgroundJsonFileWriter.EnqueueWrite(FilePath, json);
		} catch {
			// Best-effort persistence.
		}
	}

	private void WriteSnapshotSynchronously() {
		string json = JsonConvert.SerializeObject(Model, Formatting.Indented);
		BackgroundJsonFileWriter.WriteSynchronously(FilePath, json);
	}
}
