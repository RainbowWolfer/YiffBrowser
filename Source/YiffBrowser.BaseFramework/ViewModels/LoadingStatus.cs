using DevExpress.Mvvm;
using RW.Common.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.ViewModels;

public class LoadingStatus : BindableBase {

	public bool ShowLoading {
		get => GetProperty(() => ShowLoading);
		set => SetProperty(() => ShowLoading, value);
	}

	public string DownloadInfo {
		get => GetProperty(() => DownloadInfo);
		set => SetProperty(() => DownloadInfo, value);
	}

	public string SpeedText {
		get => GetProperty(() => SpeedText);
		set => SetProperty(() => SpeedText, value);
	}

	public string EtaText {
		get => GetProperty(() => EtaText);
		set => SetProperty(() => EtaText, value);
	}

	public double BytesPerSecond {
		get => GetProperty(() => BytesPerSecond);
		set => SetProperty(() => BytesPerSecond, value);
	}

	public long BytesRemaining {
		get => GetProperty(() => BytesRemaining);
		set => SetProperty(() => BytesRemaining, value);
	}

	public string ErrorMessage {
		get => GetProperty(() => ErrorMessage);
		set => SetProperty(() => ErrorMessage, value);
	}

	public HttpFailureKind FailureKind {
		get => GetProperty(() => FailureKind);
		set {
			if (SetProperty(() => FailureKind, value)) {
				RaisePropertyChanged(() => IsMaintenance);
				RaisePropertyChanged(() => IsServerOutage);
				RaisePropertyChanged(() => IsGenericError);
			}
		}
	}

	public bool IsMaintenance => FailureKind == HttpFailureKind.Maintenance;

	public bool IsServerOutage => FailureKind is HttpFailureKind.Maintenance or HttpFailureKind.ServerOutage;

	public bool IsGenericError => !IsServerOutage;

	public string? ServerMessage {
		get => GetProperty(() => ServerMessage);
		set => SetProperty(() => ServerMessage, value);
	}

	public int? RetryAfterSeconds {
		get => GetProperty(() => RetryAfterSeconds);
		set => SetProperty(() => RetryAfterSeconds, value);
	}

	public double? Progress {
		get => GetProperty(() => Progress);
		set => SetProperty(() => Progress, value);
	}

	public string? ToolTip {
		get => GetProperty(() => ToolTip);
		set => SetProperty(() => ToolTip, value);
	}

	public DateTime StartDateTime {
		get => GetProperty(() => StartDateTime);
		set => SetProperty(() => StartDateTime, value);
	}

	public DateTime EndDateTime {
		get => GetProperty(() => EndDateTime);
		set => SetProperty(() => EndDateTime, value);
	}

	public TimeSpan ElapsedTimeSpan {
		get => GetProperty(() => ElapsedTimeSpan);
		set => SetProperty(() => ElapsedTimeSpan, value);
	}

	public void Initialize(string? downloadInfo = null) {
		string resolvedInfo = downloadInfo ?? LocalizationService.Instance.GetString(LocKeys.Download_Status_Initializing);
		ShowLoading = true;
		Progress = null;
		ErrorMessage = string.Empty;
		FailureKind = HttpFailureKind.None;
		ServerMessage = null;
		RetryAfterSeconds = null;
		DownloadInfo = resolvedInfo;
		SpeedText = "—";
		EtaText = "—";
		BytesPerSecond = 0;
		BytesRemaining = 0;
		StartDateTime = DateTime.Now;
		ToolTip = LocalizationService.Instance.FormatNamed(
			LocKeys.Download_ToolTips_StatusStart,
			("start", StartDateTime));
	}

	public void Done(string? downloadInfo = null) {
		string resolvedInfo = downloadInfo ?? LocalizationService.Instance.GetString(LocKeys.Download_Status_Downloaded);
		ShowLoading = false;
		ErrorMessage = string.Empty;
		FailureKind = HttpFailureKind.None;
		ServerMessage = null;
		RetryAfterSeconds = null;
		DownloadInfo = resolvedInfo;
		SpeedText = "—";
		EtaText = "—";
		BytesPerSecond = 0;
		BytesRemaining = 0;
		EndDateTime = DateTime.Now;
		ToolTip = LocalizationService.Instance.FormatNamed(
			LocKeys.Download_ToolTips_StatusDone,
			("info", resolvedInfo),
			("start", StartDateTime),
			("end", EndDateTime));
	}

	public void Error(string errorMessage, string? detail = null) {
		ShowLoading = true;
		ErrorMessage = errorMessage;
		SpeedText = "—";
		EtaText = "—";
		BytesPerSecond = 0;
		BytesRemaining = 0;
		EndDateTime = DateTime.Now;
		string detailText = detail.IsNotBlank()
			? detail
			: LocalizationService.Instance.GetString(LocKeys.Download_ToolTips_StatusErrorGeneric);
		ToolTip = LocalizationService.Instance.FormatNamed(
			LocKeys.Download_ToolTips_StatusError,
			("detail", detailText),
			("start", StartDateTime),
			("end", EndDateTime));
	}

	public void ErrorClose(string errorMessage, string? detail = null) {
		FailureKind = HttpFailureKind.None;
		ServerMessage = null;
		RetryAfterSeconds = null;
		Error(errorMessage, detail);
		ShowLoading = false;
	}

	public void ErrorClose(Exception ex) {
		if (ex is ApiRequestException apiEx) {
			FailureKind = apiEx.FailureKind;
			ServerMessage = apiEx.ServerMessage;
			RetryAfterSeconds = apiEx.RetryAfterSeconds;
			Error(apiEx.Message, apiEx.ServerMessage);
		} else {
			FailureKind = HttpFailureKind.None;
			ServerMessage = null;
			RetryAfterSeconds = null;
			Error(ex.Message);
		}

		ShowLoading = false;
	}

	public void SetProgress(double? progress, string downloadInfo, string speedText = "", string etaText = "", double bytesPerSecond = 0, long bytesRemaining = 0) {
		ShowLoading = true;
		Progress = progress;
		DownloadInfo = downloadInfo;
		SpeedText = speedText;
		EtaText = etaText;
		BytesPerSecond = bytesPerSecond;
		BytesRemaining = bytesRemaining;
		ElapsedTimeSpan = DateTime.Now - StartDateTime;
		ToolTip = LocalizationService.Instance.FormatNamed(
			LocKeys.Download_ToolTips_StatusProgress,
			("start", StartDateTime),
			("elapsed", ElapsedTimeSpan),
			("speed", speedText),
			("eta", etaText));
	}

	/// <summary>Browser-style remaining time, e.g. "12s left", "3m left", "1h 05m left".</summary>
	public static string FormatEtaText(long bytesRemaining, double bytesPerSecond) {
		if (bytesPerSecond < 1 || bytesRemaining <= 0) {
			return "—";
		}

		TimeSpan eta = TimeSpan.FromSeconds(bytesRemaining / bytesPerSecond);
		if (eta.TotalHours >= 1) {
			return LocalizationService.Instance.FormatNamed(
				LocKeys.Download_Eta_HoursMinutes,
				("hours", (int)eta.TotalHours),
				("minutes", eta.Minutes));
		}

		if (eta.TotalMinutes >= 1) {
			return LocalizationService.Instance.FormatNamed(
				LocKeys.Download_Eta_Minutes,
				("minutes", (int)eta.TotalMinutes));
		}

		return LocalizationService.Instance.FormatNamed(
			LocKeys.Download_Eta_Seconds,
			("seconds", Math.Max(1, (int)Math.Ceiling(eta.TotalSeconds))));
	}
}
