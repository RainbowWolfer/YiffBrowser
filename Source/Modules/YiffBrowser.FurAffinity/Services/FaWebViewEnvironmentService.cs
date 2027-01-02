using Microsoft.Web.WebView2.Core;
using RW.Base.WPF.DependencyInjections;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.FurAffinity.Services;

public interface IFaWebViewEnvironmentService {
	string UserDataFolder { get; }
	Task<CoreWebView2Environment> GetEnvironmentAsync();
	void ResetCachedEnvironment();
}

internal sealed class FaWebViewEnvironmentService(
	AppFolderConfig folderConfig,
	IAppSettingsService appSettingsService
) : IFaWebViewEnvironmentService, ISingletonDependency {
	private readonly SemaphoreSlim gate = new(1, 1);
	private CoreWebView2Environment? cachedEnvironment;
	private string? cachedProxyArgs;

	public string UserDataFolder => folderConfig.FurAffinityWebView2DataFolder;

	public async Task<CoreWebView2Environment> GetEnvironmentAsync() {
		string proxyArgs = BuildProxyBrowserArgs(appSettingsService.Model);
		if (cachedEnvironment != null && string.Equals(cachedProxyArgs, proxyArgs, StringComparison.Ordinal)) {
			return cachedEnvironment;
		}

		await gate.WaitAsync();
		try {
			if (cachedEnvironment != null && string.Equals(cachedProxyArgs, proxyArgs, StringComparison.Ordinal)) {
				return cachedEnvironment;
			}

			CoreWebView2EnvironmentOptions options = new() {
				AdditionalBrowserArguments = string.IsNullOrEmpty(proxyArgs) ? null : proxyArgs,
			};

			cachedEnvironment = await CoreWebView2Environment.CreateAsync(
				browserExecutableFolder: null,
				userDataFolder: UserDataFolder,
				options: options);
			cachedProxyArgs = proxyArgs;
			return cachedEnvironment;
		} finally {
			gate.Release();
		}
	}

	public void ResetCachedEnvironment() {
		cachedEnvironment = null;
		cachedProxyArgs = null;
	}

	internal static string BuildProxyBrowserArgs(AppSettingsModel settings) {
		switch (settings.ProxyMode) {
			case ProxyMode.None:
				return "--no-proxy-server";

			case ProxyMode.Custom:
				string host = (settings.ProxyHost ?? string.Empty).Trim();
				if (host.Length == 0 || settings.ProxyPort is <= 0 or > 65535) {
					return string.Empty;
				}
				return $"--proxy-server={host}:{settings.ProxyPort}";

			case ProxyMode.System:
			default:
				return string.Empty;
		}
	}
}
