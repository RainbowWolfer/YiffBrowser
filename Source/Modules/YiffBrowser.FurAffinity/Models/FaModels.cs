using DevExpress.Mvvm;
using LiteDB;
using Newtonsoft.Json;
using System.IO;

namespace YiffBrowser.FurAffinity.Models;

[JsonObject]
public sealed class FaSettingsModel {
	public const int DefaultItemDelayMs = 1800;
	public const int MinItemDelayMs = 300;
	public const int MaxItemDelayMs = 60000;

	public const int DefaultMaxPages = 200;
	public const int MinMaxPages = 1;
	public const int MaxMaxPages = 5000;

	public string DownloadFolder { get; set; } = string.Empty;
	public FaArchiveLayout ArchiveLayout { get; set; } = FaArchiveLayout.ArtistAndSection;
	public FaFileNameFormat FileNameFormat { get; set; } = FaFileNameFormat.IdAndOriginal;
	public int ItemDelayMs { get; set; } = DefaultItemDelayMs;
	public int MaxPagesPerJob { get; set; } = DefaultMaxPages;
	public bool OverwriteExisting { get; set; }
	public bool IncludeScrapsOnFullScrape { get; set; }
	public bool FollowNextPages { get; set; } = true;
	public bool SkipIndexedSubmissions { get; set; } = true;
	public bool SyncThemeToWebPage { get; set; } = true;

	public void Normalize() {
		ItemDelayMs = Math.Clamp(ItemDelayMs, MinItemDelayMs, MaxItemDelayMs);
		MaxPagesPerJob = Math.Clamp(MaxPagesPerJob, MinMaxPages, MaxMaxPages);
		DownloadFolder = (DownloadFolder ?? string.Empty).Trim();
	}

	public FaSettingsModel Clone() => new() {
		DownloadFolder = DownloadFolder,
		ArchiveLayout = ArchiveLayout,
		FileNameFormat = FileNameFormat,
		ItemDelayMs = ItemDelayMs,
		MaxPagesPerJob = MaxPagesPerJob,
		OverwriteExisting = OverwriteExisting,
		IncludeScrapsOnFullScrape = IncludeScrapsOnFullScrape,
		FollowNextPages = FollowNextPages,
		SkipIndexedSubmissions = SkipIndexedSubmissions,
		SyncThemeToWebPage = SyncThemeToWebPage,
	};
}

[JsonObject]
public sealed class FaProfileModel {
	public int SelectedTabIndex { get; set; }
	public bool IsQueuePanelExpanded { get; set; } = true;
	public double QueuePanelWidth { get; set; } = 264;
	public List<FaTabSessionState> Tabs { get; set; } = [];
}

[JsonObject]
public sealed class FaTabSessionState {
	public string Url { get; set; } = "https://www.furaffinity.net/";
	public string Title { get; set; } = "FurAffinity";
}

public sealed class FaDownloadRecord {
	[BsonId]
	public string SubmissionId { get; set; } = string.Empty;

	public string MediaUrl { get; set; } = string.Empty;
	public string PageUrl { get; set; } = string.Empty;
	public string Artist { get; set; } = string.Empty;
	public string Section { get; set; } = "Gallery";
	public string Title { get; set; } = string.Empty;
	public string FileName { get; set; } = string.Empty;
	public string RelativePath { get; set; } = string.Empty;
	public long FileSize { get; set; }
	public DateTime DownloadedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed record FaParsedSectionInfo(
	FaSectionKind Kind,
	string Artist,
	string SectionFolderName,
	string? FolderId,
	int PageNumber
);

public sealed class FaPageLinkDto {
	[JsonProperty("url")]
	public string Url { get; set; } = string.Empty;

	[JsonProperty("submissionId")]
	public string SubmissionId { get; set; } = string.Empty;

	[JsonProperty("title")]
	public string Title { get; set; } = string.Empty;

	[JsonProperty("thumbUrl")]
	public string ThumbUrl { get; set; } = string.Empty;

	[JsonProperty("hasContentWarning")]
	public bool HasContentWarning { get; set; }
}

public sealed class FaPageParseResult {
	[JsonProperty("list")]
	public List<FaPageLinkDto> List { get; set; } = [];

	[JsonProperty("nextPageUrl")]
	public string? NextPageUrl { get; set; }

	[JsonProperty("currentUser")]
	public string? CurrentUser { get; set; }

	[JsonProperty("isVerificationPage")]
	public bool IsVerificationPage { get; set; }

	[JsonProperty("pageUrl")]
	public string PageUrl { get; set; } = string.Empty;
}

public sealed class FaMediaParseResult {
	[JsonProperty("url")]
	public string Url { get; set; } = string.Empty;

	[JsonProperty("previewUrl")]
	public string? PreviewUrl { get; set; }

	[JsonProperty("submissionId")]
	public string SubmissionId { get; set; } = string.Empty;

	[JsonProperty("author")]
	public string Author { get; set; } = string.Empty;

	[JsonProperty("filename")]
	public string Filename { get; set; } = string.Empty;

	[JsonProperty("extension")]
	public string Extension { get; set; } = string.Empty;

	[JsonProperty("title")]
	public string Title { get; set; } = string.Empty;

	[JsonProperty("hasContentWarning")]
	public bool HasContentWarning { get; set; }

	[JsonProperty("isVerificationPage")]
	public bool IsVerificationPage { get; set; }
}

public sealed class FaWebMessageDto {
	[JsonProperty("type")]
	public string Type { get; set; } = string.Empty;

	[JsonProperty("submissionId")]
	public string SubmissionId { get; set; } = string.Empty;

	[JsonProperty("pageUrl")]
	public string PageUrl { get; set; } = string.Empty;

	[JsonProperty("title")]
	public string Title { get; set; } = string.Empty;

	[JsonProperty("artist")]
	public string Artist { get; set; } = string.Empty;

	[JsonProperty("thumbUrl")]
	public string ThumbUrl { get; set; } = string.Empty;
}

public sealed class FaQueueItem : BindableBase {
	public string SubmissionId { get; init; } = string.Empty;
	public string PageUrl { get; init; } = string.Empty;
	public string Artist { get; set; } = string.Empty;
	public string SectionFolderName { get; set; } = "Gallery";
	public string Title { get; set; } = string.Empty;

	public string DisplayPath {
		get => GetProperty(() => DisplayPath);
		set {
			if (SetProperty(() => DisplayPath, value)) {
				RaisePropertyChanged(() => DisplayName);
			}
		}
	}

	public string DisplayName => string.IsNullOrWhiteSpace(DisplayPath) ? SubmissionId : Path.GetFileName(DisplayPath);

	public FaQueueItemState State {
		get => GetProperty(() => State);
		set => SetProperty(() => State, value);
	}

	public string StatusText {
		get => GetProperty(() => StatusText);
		set => SetProperty(() => StatusText, value);
	}

	public string ErrorMessage {
		get => GetProperty(() => ErrorMessage);
		set => SetProperty(() => ErrorMessage, value);
	}

	public string SavedFilePath {
		get => GetProperty(() => SavedFilePath);
		set => SetProperty(() => SavedFilePath, value);
	}
}

public sealed class FaLightboxRequest {
	public string SubmissionId { get; init; } = string.Empty;
	public string PageUrl { get; init; } = string.Empty;
	public string Artist { get; init; } = string.Empty;
	public string SectionFolderName { get; init; } = "Gallery";
	public string Title { get; init; } = string.Empty;
	public string? PreviewUrl { get; init; }
	public string? MediaUrl { get; init; }
}
