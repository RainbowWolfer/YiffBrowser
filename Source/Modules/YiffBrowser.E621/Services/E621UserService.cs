using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common;
using RW.Common.Helpers;
using System.Diagnostics;
using System.Net;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public class E621UserService(ModuleType moduleType) : BindableBase {
	private static IAppLog Log => field ??= AppLogService.Instance.For<E621UserService>();

	private static readonly System.Collections.Concurrent.ConcurrentDictionary<ModuleType, E621UserService> Services = new();

	public static E621UserService GetUserService(ModuleType moduleType) => Services.GetOrAdd(moduleType, static type => new E621UserService(type));

	private readonly IE621ProfileService profileService = IoC.GetService<IE621ProfileService>();

	public event TypedEventHandler<E621User?, E621Post?>? LoginChanged;

	public E621API Api { get; } = E621API.GetAPI(moduleType);

	public ModuleType ModuleType { get; } = moduleType;

	public bool IsUserLoading {
		get => GetProperty(() => IsUserLoading);
		set => SetProperty(() => IsUserLoading, value);
	}

	public string? LastLoginError {
		get => GetProperty(() => LastLoginError);
		private set => SetProperty(() => LastLoginError, value);
	}

	public E621User? LoggedInUser => CurrentUser.User;
	public E621Post? AvatarPost => CurrentUser.AvatarPost;

	private readonly SemaphoreSlim loginGate = new(1, 1);
	private Task? initializeTask;

	private UserModel CurrentUser {
		get => GetProperty(() => CurrentUser);
		set {
			SetProperty(() => CurrentUser, value);
			RaisePropertyChanged(() => LoggedInUser);
			RaisePropertyChanged(() => AvatarPost);
			LoginChanged?.Invoke(CurrentUser.User, CurrentUser.AvatarPost);
		}
	}

	public Task Initialize() {
		Task? existing = initializeTask;
		if (existing != null && !existing.IsFaulted && !existing.IsCanceled && LastLoginError == null) {
			return existing;
		}
		return initializeTask = InitializeCore();
	}

	private async Task InitializeCore() {
		(string? username, string? apiKey) = profileService.GetUser(ModuleType);
		if (username.IsNotBlank() && apiKey.IsNotBlank()) {
			Exception? error = await TryLogin(username, apiKey);
			if (error != null) {
				initializeTask = null;
			}
		}
	}

	private readonly record struct UserModel(E621User User, E621Post? AvatarPost);

	public async ValueTask<Exception?> TryLogin(string username, string apiKey) {
		await loginGate.WaitAsync();
		IsUserLoading = true;
		LastLoginError = null;
		try {
			if (username.IsBlank() || apiKey.IsBlank()) {
				return Fail("Username or ApiKey is empty");
			}

			HttpResult<string> result;
			E621User? user;
			using (NetCode.UseHighPriority(Api.GetApiHost())) {
				result = await NetCode.ReadURLAsync(
					$"https://{Api.GetApiHost()}/favorites.json?limit=1",
					username,
					apiKey,
					null);

				if (result.Result != HttpResultType.Success) {
					return Fail(FormatLoginFailure(result));
				}

				user = await Api.GetUserAsync(username, apiKey);
			}

			if (user is null) {
				return Fail($"Unable to find user ({username})");
			}

			E621Post? avatarPost = null;
			try {
				avatarPost = await Api.GetPostAsync(user.AvatarId, username: username, apiKey: apiKey);
			} catch (Exception ex) {
				Log.Warn(ex, "Failed to load avatar for {Module} user {User}", ModuleType, username);
				Debug.WriteLine(ex);
			}

			profileService.SetUser(ModuleType, username, apiKey);
			profileService.SaveSettings();
			CurrentUser = new UserModel(user, avatarPost);
			LastLoginError = null;
			Log.Info("Logged in to {Module} as {User}", ModuleType, username);
			return null;
		} catch (Exception ex) {
			Log.Error(ex, "Login threw for {Module} user {User}", ModuleType, username);
			return Fail(ex.Message);
		} finally {
			IsUserLoading = false;
			loginGate.Release();
		}
	}

	public void Logout() {
		initializeTask = null;
		LastLoginError = null;
		Log.Info("Logged out of {Module}", ModuleType);
		profileService.SetUser(ModuleType, string.Empty, string.Empty);
		profileService.SaveSettings();
		CurrentUser = default;
	}

	private Exception Fail(string message) {
		LastLoginError = message;
		Log.Warn("Login failed for {Module}: {Reason}", ModuleType, message);
		return new Exception(message);
	}

	internal static string FormatLoginFailure(HttpResult<string> result) => result.FailureKind switch {
		HttpFailureKind.Maintenance => "Server is down for maintenance (your account & network are fine). Try again shortly.",
		HttpFailureKind.ServerOutage => "Server is temporarily unavailable (origin outage). Try again shortly.",
		HttpFailureKind.CloudflareChallenge => "Blocked by Cloudflare anti-bot challenge.",
		_ => result.StatusCode switch {
			HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Invalid username or API key",
			HttpStatusCode.TooManyRequests => "Rate limited. Try again in a moment.",
			HttpStatusCode.ServiceUnavailable => "Server is temporarily unavailable. Try again in a moment.",
			_ when result.Result == HttpResultType.Canceled => "Login canceled",
			_ => result.Helper.IsNotBlank() ? $"Login failed ({result.Helper})" : "Login failed",
		},
	};

}
