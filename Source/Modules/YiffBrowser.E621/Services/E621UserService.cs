using YiffBrowser.BaseFramework.Services;
using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common;
using RW.Common.Helpers;
using System.Diagnostics;
using System.Net;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.Services;

public class E621UserService(ModuleType moduleType) : BindableBase {
	private static IAppLog? log;
	private static IAppLog Log => log ??= AppLogService.Instance.For<E621UserService>();

	private static E621UserService User_E621 { get; } = new(ModuleType.E621);
	private static E621UserService User_E6AI { get; } = new(ModuleType.E6AI);
	private static E621UserService User_E926 { get; } = new(ModuleType.E926);

	public static E621UserService GetUserService(ModuleType moduleType) {
		return moduleType switch {
			ModuleType.E621 => User_E621,
			ModuleType.E6AI => User_E6AI,
			ModuleType.E926 => User_E926,
			_ => throw new NotImplementedException(),
		};
	}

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

	private Task? initializeTask;

	private UserModel CurrentUser {
		get => GetProperty(() => CurrentUser);
		set {
			SetProperty(() => CurrentUser, value);
			LoginChanged?.Invoke(CurrentUser.User, CurrentUser.AvatarPost);
		}
	}

	public Task Initialize() => initializeTask ??= InitializeCore();

	private async Task InitializeCore() {
		(string? username, string? apiKey) = profileService.GetUser(ModuleType);
		if (username.IsNotBlank() && apiKey.IsNotBlank()) {
			await TryLogin(username, apiKey);
		}
	}

	private readonly record struct UserModel(E621User User, E621Post? AvatarPost);

	public async ValueTask<Exception?> TryLogin(string username, string apiKey) {
		IsUserLoading = true;
		LastLoginError = null;
		try {
			if (username.IsBlank() || apiKey.IsBlank()) {
				return Fail("Username or ApiKey is empty");
			}

			HttpResult<string> result;
			E621User? user;
			using (NetCode.UseHighPriority()) {
				result = await NetCode.ReadURLAsync(
					$"https://{Api.GetHost()}/favorites.json?limit=1",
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
				avatarPost = await Api.GetPostAsync(user.AvatarId);
			} catch (Exception ex) {
				Log.Warn(ex, "Failed to load avatar for {Module} user {User}", ModuleType, username);
				Debug.WriteLine(ex);
			}

			CurrentUser = new UserModel(user, avatarPost);
			profileService.SetUser(ModuleType, username, apiKey);
			profileService.SaveSettings();
			LastLoginError = null;
			Log.Info("Logged in to {Module} as {User}", ModuleType, username);
			return null;
		} catch (Exception ex) {
			Log.Error(ex, "Login threw for {Module} user {User}", ModuleType, username);
			return Fail(ex.Message);
		} finally {
			IsUserLoading = false;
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

	private static string FormatLoginFailure(HttpResult<string> result) {
		return result.StatusCode switch {
			HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Invalid username or API key",
			HttpStatusCode.TooManyRequests => "Rate limited. Try again in a moment.",
			HttpStatusCode.ServiceUnavailable => "e621 is unavailable. Try again in a moment.",
			_ when result.Result == HttpResultType.Canceled => "Login canceled",
			_ => result.Helper.IsNotBlank() ? $"Login failed ({result.Helper})" : "Login failed",
		};
	}

}
