using DevExpress.Mvvm;
using System.IO;
using System.Windows;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.FurAffinity.ViewModels;

internal sealed class FaSettingsDialogViewModel : DialogViewModelOkCancel<FaSettingsModel> {
	private readonly IFaSettingsService settingsService;
	private readonly IFaDownloadIndexService indexService;
	private readonly Func<Task>? clearCacheAction;

	public string DownloadFolder {
		get => GetProperty(() => DownloadFolder);
		set {
			if (SetProperty(() => DownloadFolder, value)) {
				UpdatePathPreview();
			}
		}
	}

	public FaArchiveLayout ArchiveLayout {
		get => GetProperty(() => ArchiveLayout);
		set {
			if (SetProperty(() => ArchiveLayout, value)) {
				UpdatePathPreview();
			}
		}
	}

	public FaFileNameFormat FileNameFormat {
		get => GetProperty(() => FileNameFormat);
		set {
			if (SetProperty(() => FileNameFormat, value)) {
				UpdatePathPreview();
			}
		}
	}

	public int ItemDelayMs {
		get => GetProperty(() => ItemDelayMs);
		set => SetProperty(() => ItemDelayMs, value);
	}

	public int MaxPagesPerJob {
		get => GetProperty(() => MaxPagesPerJob);
		set => SetProperty(() => MaxPagesPerJob, value);
	}

	public bool OverwriteExisting {
		get => GetProperty(() => OverwriteExisting);
		set => SetProperty(() => OverwriteExisting, value);
	}

	public bool SkipIndexedSubmissions {
		get => GetProperty(() => SkipIndexedSubmissions);
		set => SetProperty(() => SkipIndexedSubmissions, value);
	}

	public bool SyncThemeToWebPage {
		get => GetProperty(() => SyncThemeToWebPage);
		set => SetProperty(() => SyncThemeToWebPage, value);
	}

	public string PathPreview {
		get => GetProperty(() => PathPreview);
		private set => SetProperty(() => PathPreview, value);
	}

	public string DisplayPathPreview {
		get => GetProperty(() => DisplayPathPreview);
		private set => SetProperty(() => DisplayPathPreview, value);
	}

	public string IndexLocationText {
		get => GetProperty(() => IndexLocationText);
		private set => SetProperty(() => IndexLocationText, value);
	}

	public string ActionStatusText {
		get => GetProperty(() => ActionStatusText);
		private set => SetProperty(() => ActionStatusText, value);
	}

	public bool IsBusy {
		get => GetProperty(() => IsBusy);
		private set {
			if (SetProperty(() => IsBusy, value)) {
				ScanExistingCommand.RaiseCanExecuteChanged();
				ClearCacheCommand.RaiseCanExecuteChanged();
			}
		}
	}

	public FaSettingsModel? Result { get; private set; }

	public FaSettingsDialogViewModel(
		IFaSettingsService settingsService,
		IFaDownloadIndexService indexService,
		Func<Task>? clearCacheAction = null) {
		this.settingsService = settingsService;
		this.indexService = indexService;
		this.clearCacheAction = clearCacheAction;
		DialogTitle = LocalizationService.Instance.GetString(LocKeys.FurAffinity_Settings_Title);

		FaSettingsModel current = settingsService.Model.Clone();
		DownloadFolder = string.IsNullOrWhiteSpace(current.DownloadFolder)
			? settingsService.GetEffectiveDownloadFolder()
			: current.DownloadFolder;
		ArchiveLayout = current.ArchiveLayout;
		FileNameFormat = current.FileNameFormat;
		ItemDelayMs = current.ItemDelayMs;
		MaxPagesPerJob = current.MaxPagesPerJob;
		OverwriteExisting = current.OverwriteExisting;
		SkipIndexedSubmissions = current.SkipIndexedSubmissions;
		SyncThemeToWebPage = current.SyncThemeToWebPage;

		UpdatePathPreview();
	}

	public ICommand BrowseFolderCommand => field ??= new DelegateCommand(() => {
		if (PickPathHelper.PickFolder(out string? picked) && !string.IsNullOrWhiteSpace(picked)) {
			DownloadFolder = picked;
		}
	});

	public IDelegateCommand ScanExistingCommand => field ??= new AsyncCommand(ScanExistingAsync, () => !IsBusy);

	private async Task ScanExistingAsync() {
		IsBusy = true;
		ActionStatusText = LocalizationService.Instance.GetString(LocKeys.FurAffinity_Settings_Scanning);
		try {
			int added = await indexService.ScanExistingDirectoryAsync(DownloadFolder);
			ActionStatusText = LocalizationService.Instance.FormatNamed(LocKeys.FurAffinity_Settings_ScanComplete, ("count", added));
		} catch (Exception ex) {
			ActionStatusText = ex.Message;
		} finally {
			IsBusy = false;
		}
	}

	public IDelegateCommand ClearCacheCommand => field ??= new AsyncCommand(ClearCacheAsync, () => !IsBusy && clearCacheAction != null);

	private async Task ClearCacheAsync() {
		if (clearCacheAction == null) {
			return;
		}
		IsBusy = true;
		try {
			await clearCacheAction();
			ActionStatusText = LocalizationService.Instance.GetString(LocKeys.FurAffinity_Settings_CacheCleared);
		} catch (Exception ex) {
			ActionStatusText = ex.Message;
		} finally {
			IsBusy = false;
		}
	}

	protected override bool OnConfirmed() {
		FaSettingsModel model = settingsService.Model.Clone();
		model.DownloadFolder = (DownloadFolder ?? string.Empty).Trim();
		model.ArchiveLayout = ArchiveLayout;
		model.FileNameFormat = FileNameFormat;
		model.ItemDelayMs = ItemDelayMs;
		model.MaxPagesPerJob = MaxPagesPerJob;
		model.OverwriteExisting = OverwriteExisting;
		model.SkipIndexedSubmissions = SkipIndexedSubmissions;
		model.SyncThemeToWebPage = SyncThemeToWebPage;
		model.Normalize();
		Result = model;
		return true;
	}

	private void UpdatePathPreview() {
		string root = string.IsNullOrWhiteSpace(DownloadFolder)
			? settingsService.GetEffectiveDownloadFolder()
			: DownloadFolder.Trim();

		FaSettingsModel previewSettings = new() {
			ArchiveLayout = ArchiveLayout,
			FileNameFormat = FileNameFormat,
		};
		string rel = FaPathBuilder.BuildRelativePath(previewSettings, "58104811", "kenket", "Gallery", "night_watch", "png");
		string fullPreview = Path.Combine(root, rel);
		PathPreview = fullPreview;
		DisplayPathPreview = fullPreview.Length > 64 ? $"...\\{rel}" : fullPreview;
		IndexLocationText = Path.Combine(root, FaDownloadIndexService.IndexFolderName, FaDownloadIndexService.IndexFileName);
	}
}
