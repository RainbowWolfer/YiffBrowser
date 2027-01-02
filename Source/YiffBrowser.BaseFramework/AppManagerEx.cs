using RW.Base.WPF.ViewModels;

namespace YiffBrowser.BaseFramework;

public class AppManagerEx : AppManager {
	public static AppManagerEx Instance { get => field!; private set; }

	public AppManagerEx() => Instance = this;

	public override string AppName => AppConfig.AppName;
	public override string BuildMode => AppConfig.IsRelease ? "Release" : "Debug";
	public override bool IsRelease => AppConfig.IsRelease;

	public TimeSpan AppStartupTimeSpan {
		get => GetProperty(() => AppStartupTimeSpan);
		set {
			if (SetProperty(() => AppStartupTimeSpan, value)) {
				RaisePropertyChanged(() => FormattedStartupTime);
			}
		}
	}

	public string FormattedStartupTime => FormatDuration(AppStartupTimeSpan);

	public static string FormatDuration(TimeSpan duration) {
		if (duration.TotalMilliseconds < 1000) {
			return $"{Math.Round(duration.TotalMilliseconds):F0} ms";
		}

		return $"{duration.TotalSeconds:F2} s";
	}
}
