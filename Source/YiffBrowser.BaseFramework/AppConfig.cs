using YiffBrowser.BaseFramework.Enums;

namespace YiffBrowser.BaseFramework;

public static class AppConfig {

	public const string AppName = "YiffBrowser";
	public const string DisplayAppName = "Yiff Browser";

	public const string NotifyIconToken = "RainbowWolfer.YiffBrowser.WPF";

	public const string ProjectRepositoryURL = @"https://github.com/RainbowWolfer/YiffBrowser";
	public const string ProjectReleasesURL = @"https://github.com/RainbowWolfer/YiffBrowser/releases";
	public const string GithubURL = @"https://github.com/RainbowWolfer";

	public static bool IsRelease =>
#if RELEASE
			true;
#else
			false;
#endif

	/// <summary>开发用：为 true 时页面不显示帖子图片/预览/视频（不影响加载与逻辑）。</summary>
	public static bool SafeMode { get; } = !IsRelease && false;

	/// <summary>开发用：为 true 时强制触发 e621 Day（6月21日）特殊问候彩蛋。</summary>
	public static bool ForceE621Day { get; } = !IsRelease && false;

	/// <summary>开发用：为 true 时强制触发账号注册周年纪念彩蛋与徽章。</summary>
	public static bool ForceAccountAnniversary { get; } = !IsRelease && false;

	/// <summary>开发用：为 true 时强制触发新年问候彩蛋。</summary>
	public static bool ForceNewYear { get; } = !IsRelease && false;

	/// <summary>开发用：为 true 时强制触发万圣节问候彩蛋。</summary>
	public static bool ForceHalloween { get; } = !IsRelease && false;

	/// <summary>开发用：为 true 时强制触发圣诞节问候彩蛋。</summary>
	public static bool ForceChristmas { get; } = !IsRelease && false;

	private static HolidayOverrideMode holidayOverride = HolidayOverrideMode.Auto;

	/// <summary>Runtime holiday preview mode controlled from the hidden Playground section in Settings → About.</summary>
	public static HolidayOverrideMode HolidayOverride {
		get => holidayOverride;
		set {
			if (holidayOverride != value) {
				holidayOverride = value;
				HolidayOverrideChanged?.Invoke();
			}
		}
	}

	/// <summary>Session-scoped flag remembering whether the user unlocked the hidden Playground section.</summary>
	public static bool IsPlaygroundUnlocked { get; set; }

	public static event Action? HolidayOverrideChanged;
	public static event Action? ConfettiRequested;

	public static void RequestConfetti() => ConfettiRequested?.Invoke();

}
