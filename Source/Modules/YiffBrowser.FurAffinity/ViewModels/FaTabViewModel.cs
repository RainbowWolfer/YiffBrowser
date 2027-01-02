using DevExpress.Mvvm;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;

namespace YiffBrowser.FurAffinity.ViewModels;

public sealed class FaTabViewModel : BindableBase {
	public const string DefaultHomeUrl = "https://www.furaffinity.net/";

	public string Id { get; } = Guid.NewGuid().ToString("N");

	public string Url {
		get => GetProperty(() => Url);
		set {
			if (SetProperty(() => Url, value)) {
				SectionInfo = FaPathBuilder.ParseSectionFromUrl(value);
				SubmissionId = FaPathBuilder.ExtractSubmissionIdFromUrl(value);
				RaisePropertyChanged(() => CanScrapeCurrentSection);
				RaisePropertyChanged(() => IsSubmissionPage);
			}
		}
	}

	public string SubmissionId {
		get => GetProperty(() => SubmissionId);
		private set => SetProperty(() => SubmissionId, value);
	}

	public bool IsSubmissionPage => !string.IsNullOrEmpty(SubmissionId);

	public string Title {
		get => GetProperty(() => Title);
		set => SetProperty(() => Title, value);
	}

	public bool IsLoading {
		get => GetProperty(() => IsLoading);
		set => SetProperty(() => IsLoading, value);
	}

	public bool CanGoBack {
		get => GetProperty(() => CanGoBack);
		set => SetProperty(() => CanGoBack, value);
	}

	public bool CanGoForward {
		get => GetProperty(() => CanGoForward);
		set => SetProperty(() => CanGoForward, value);
	}

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}

	public bool IsVerificationPage {
		get => GetProperty(() => IsVerificationPage);
		set => SetProperty(() => IsVerificationPage, value);
	}

	public FaParsedSectionInfo SectionInfo {
		get => GetProperty(() => SectionInfo);
		private set => SetProperty(() => SectionInfo, value);
	}

	public bool CanScrapeCurrentSection => SectionInfo.Kind != FaSectionKind.Unknown;

	public List<FaPageLinkDto> ParsedPageLinks { get; set; } = [];

	public int PageTotalCount {
		get => GetProperty(() => PageTotalCount);
		set => SetProperty(() => PageTotalCount, value);
	}

	public int PageDownloadedCount {
		get => GetProperty(() => PageDownloadedCount);
		set => SetProperty(() => PageDownloadedCount, value);
	}

	public int PagePendingCount {
		get => GetProperty(() => PagePendingCount);
		set => SetProperty(() => PagePendingCount, value);
	}

	public FaTabViewModel(string initialUrl = DefaultHomeUrl, string title = "FurAffinity") {
		Url = string.IsNullOrWhiteSpace(initialUrl) ? DefaultHomeUrl : initialUrl;
		Title = string.IsNullOrWhiteSpace(title) ? "FurAffinity" : title;
		SectionInfo = FaPathBuilder.ParseSectionFromUrl(Url);
		SubmissionId = FaPathBuilder.ExtractSubmissionIdFromUrl(Url);
	}
}
