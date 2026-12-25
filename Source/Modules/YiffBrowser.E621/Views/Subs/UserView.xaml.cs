using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.Subs;

public partial class UserView : UserControl {
	public UserView() {
		InitializeComponent();
		IsVisibleChanged += UserView_IsVisibleChanged;
	}

	private void UserView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (e.NewValue is true && DataContext is UserViewModel vm) {
			vm.RefreshGreeting(preferSpecial: true);
		}
	}
}

internal class UserViewModel : E621ViewModelBase, IDisposable {

	private E621MainViewModel? parentViewModel;
	private DispatcherTimer? copyResetTimer;
	private bool holidaySubscribed;
	private bool languageSubscribed;

	public void Dispose() {
		if (UserService != null) {
			UserService.LoginChanged -= UserService_LoginChanged;
		}
		if (holidaySubscribed) {
			holidaySubscribed = false;
			AppConfig.HolidayOverrideChanged -= OnHolidayOverrideChanged;
		}
		if (languageSubscribed) {
			languageSubscribed = false;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
		}
		copyResetTimer?.Stop();
	}

	public E621User? User {
		get => GetProperty(() => User);
		set {
			SetProperty(() => User, value);
			RaiseUserStatsChanged();
		}
	}

	public E621Post? AvatarPost {
		get => GetProperty(() => AvatarPost);
		set {
			SetProperty(() => AvatarPost, value);
			RaisePropertyChanged(() => AvatarUrl);
			RaisePropertyChanged(() => HasAvatarPost);
			RaisePropertyChanged(() => AvatarIdLabel);
			RaisePropertyChanged(() => AvatarToolTip);
			openAvatarPostCommand?.RaiseCanExecuteChanged();
		}
	}

	public string? AvatarUrl => AvatarPost?.Preview?.URL.NotBlankCheck() ?? AvatarPost?.Sample?.URL.NotBlankCheck();

	private int? ResolvedAvatarId => AvatarPost?.ID is > 0 ? AvatarPost.ID : (User?.AvatarId is > 0 ? User.AvatarId : null);

	public bool HasAvatarPost => ResolvedAvatarId is > 0;

	public string AvatarIdLabel => ResolvedAvatarId is int id ? $"#{id}" : string.Empty;

	public string? AvatarToolTip => ResolvedAvatarId is int id
		? LocalizationService.Instance.Format(LocKeys.E621_Account_AvatarToolTip, id)
		: null;

	public string? UserLevelText => User?.LevelString.NotBlankCheck() is string level
		? E621CommentViewModel.LocalizeUserLevel(level)
		: null;

	public bool IsAnniversaryToday => User != null && WelcomeInLanguages.IsAccountAnniversary(DateTime.Now, User.CreatedAt, out _);

	public string? JoinedDaysText {
		get {
			if (User == null || User.CreatedAt.Year < 2000) {
				return null;
			}

			DateTime created = User.CreatedAt.Kind == DateTimeKind.Utc ? User.CreatedAt.ToLocalTime() : User.CreatedAt;
			if (WelcomeInLanguages.IsAccountAnniversary(DateTime.Now, created, out int years)) {
				return LocalizationService.Instance.Format(LocKeys.E621_Account_AnniversaryBadge, years);
			}

			int days = Math.Max(0, (int)(DateTime.Now.Date - created.Date).TotalDays);
			return days == 0
				? LocalizationService.Instance.GetString(LocKeys.E621_Account_JoinedToday)
				: LocalizationService.Instance.Format(LocKeys.E621_Account_JoinedDaysAgo, days.ToString("N0", CultureInfo.InvariantCulture));
		}
	}

	public string? JoinedDateToolTip {
		get {
			if (User == null || User.CreatedAt.Year < 2000) {
				return null;
			}
			DateTime created = User.CreatedAt.Kind == DateTimeKind.Utc ? User.CreatedAt.ToLocalTime() : User.CreatedAt;
			int days = Math.Max(0, (int)(DateTime.Now.Date - created.Date).TotalDays);
			return LocalizationService.Instance.Format(
				LocKeys.E621_Account_JoinedDateToolTip,
				created.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
				days);
		}
	}

	public string? FavoriteCountText => User != null ? User.FavoriteCount.ToString("N0", CultureInfo.InvariantCulture) : null;

	public string? UploadCountText => User != null ? User.PostUploadCount.ToString("N0", CultureInfo.InvariantCulture) : null;

	public WelcomeGreeting Greeting {
		get => GetProperty(() => Greeting);
		private set {
			SetProperty(() => Greeting, value);
			RaisePropertyChanged(() => GreetingText);
			RaisePropertyChanged(() => GreetingSubtitle);
			RaisePropertyChanged(() => GreetingToolTip);
			RaisePropertyChanged(() => IsSpecialGreeting);
			RaisePropertyChanged(() => ActiveHolidayKind);
			RaisePropertyChanged(() => HolidayTheme);
		}
	}

	public string GreetingText => Greeting.Text;

	public string? GreetingSubtitle => Greeting.IsSpecial ? Greeting.Subtitle : null;

	public bool IsSpecialGreeting => Greeting.IsSpecial && Greeting.Holiday != HolidayKind.None;

	public HolidayKind ActiveHolidayKind => Greeting.Holiday;

	public HolidayTheme? HolidayTheme => HolidayTheme.ForKind(Greeting.Holiday);

	public string GreetingToolTip => Greeting.IsSpecial
		? LocalizationService.Instance.Format(LocKeys.E621_Account_SpecialGreetingToolTip, Greeting.Subtitle ?? Greeting.Language)
		: LocalizationService.Instance.Format(LocKeys.E621_Account_HelloInLanguageToolTip, Greeting.Language);

	private DelegateCommand? celebrateCommand;
	public ICommand CelebrateCommand => celebrateCommand ??= new DelegateCommand(() => {
		if (Greeting.Holiday != HolidayKind.None) {
			parentViewModel?.FireHolidayConfetti(Greeting.Holiday);
		}
	});

	public bool IsCopiedId {
		get => GetProperty(() => IsCopiedId);
		private set => SetProperty(() => IsCopiedId, value);
	}

	public bool IsCopiedUsername {
		get => GetProperty(() => IsCopiedUsername);
		private set => SetProperty(() => IsCopiedUsername, value);
	}

	public bool IsCopiedEmail {
		get => GetProperty(() => IsCopiedEmail);
		private set => SetProperty(() => IsCopiedEmail, value);
	}

	public E621UserService UserService {
		get => GetProperty(() => UserService);
		private set => SetProperty(() => UserService, value);
	}

	protected override void OnInitialize() {
		UserService = E621UserService.GetUserService(ViewParameter.ModuleType);
		UserService.LoginChanged += UserService_LoginChanged;
		if (!holidaySubscribed) {
			holidaySubscribed = true;
			AppConfig.HolidayOverrideChanged += OnHolidayOverrideChanged;
		}
		if (!languageSubscribed) {
			languageSubscribed = true;
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
		}
		ApplyUser(UserService.LoggedInUser, UserService.AvatarPost);
		RefreshGreeting(preferSpecial: true);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RaiseUserStatsChanged();
		if (IsSpecialGreeting) {
			RefreshGreeting(preferSpecial: true);
		} else {
			RaisePropertyChanged(() => GreetingToolTip);
		}
	}

	private void OnHolidayOverrideChanged() {
		Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
		void Update() {
			RaiseUserStatsChanged();
			RefreshGreeting(preferSpecial: true);
		}
		if (dispatcher.CheckAccess()) {
			Update();
		} else {
			dispatcher.BeginInvoke(Update);
		}
	}

	private DelegateCommand? refreshGreetingCommand;
	public ICommand RefreshGreetingCommand => refreshGreetingCommand ??= new DelegateCommand(() => RefreshGreeting(preferSpecial: false));

	public void RefreshGreeting(bool preferSpecial = false) {
		if (preferSpecial) {
			WelcomeGreeting? special = WelcomeInLanguages.GetSpecialGreeting(DateTime.Now, User?.CreatedAt);
			if (special.HasValue) {
				Greeting = special.Value;
				return;
			}
		}

		Greeting = WelcomeInLanguages.GetRandom(Greeting.Text.IsNotBlank() ? Greeting : null);
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);
		this.parentViewModel = parentViewModel as E621MainViewModel;
	}

	private void UserService_LoginChanged(E621User? sender, E621Post? args) {
		ApplyUser(sender, args);
		RefreshGreeting(preferSpecial: true);
	}

	private void ApplyUser(E621User? user, E621Post? avatar) {
		User = user;
		AvatarPost = avatar;
		openFavoritesCommand?.RaiseCanExecuteChanged();
		openUploadsCommand?.RaiseCanExecuteChanged();
		openVotedCommand?.RaiseCanExecuteChanged();
		openAvatarPostCommand?.RaiseCanExecuteChanged();
		copyFieldCommand?.RaiseCanExecuteChanged();
	}

	private void RaiseUserStatsChanged() {
		RaisePropertyChanged(() => UserLevelText);
		RaisePropertyChanged(() => IsAnniversaryToday);
		RaisePropertyChanged(() => JoinedDaysText);
		RaisePropertyChanged(() => JoinedDateToolTip);
		RaisePropertyChanged(() => FavoriteCountText);
		RaisePropertyChanged(() => UploadCountText);
		RaisePropertyChanged(() => HasAvatarPost);
		RaisePropertyChanged(() => AvatarIdLabel);
		RaisePropertyChanged(() => AvatarToolTip);
	}

	private DelegateCommand? openAvatarPostCommand;
	public IDelegateCommand OpenAvatarPostCommand => openAvatarPostCommand ??= new(OpenAvatarPost, () => HasAvatarPost);
	private void OpenAvatarPost() {
		if (ResolvedAvatarId is int id) {
			parentViewModel?.OpenPostByIdTab(id);
		}
	}

	private DelegateCommand<string?>? copyFieldCommand;
	public IDelegateCommand CopyFieldCommand => copyFieldCommand ??= new(CopyField, CanCopyField);
	private bool CanCopyField(string? field) => GetFieldText(field).IsNotBlank();
	private void CopyField(string? field) {
		string? text = GetFieldText(field);
		if (text.IsBlank()) {
			return;
		}

		text.CopyToClipboard();
		IsCopiedId = field == "Id";
		IsCopiedUsername = field == "Username";
		IsCopiedEmail = field == "Email";

		LocalizationService loc = LocalizationService.Instance;
		string label = field switch {
			"Id" => loc.GetString(LocKeys.E621_Account_UserId),
			"Username" => loc.GetString(LocKeys.E621_Account_Username),
			"Email" => loc.GetString(LocKeys.E621_Account_Email),
			_ => loc.GetString(LocKeys.E621_Account_ValueFallback),
		};
		parentViewModel?.ShowToast(loc.Format(LocKeys.E621_Account_CopiedFieldToast, label));

		copyResetTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
		copyResetTimer.Tick -= OnCopyResetTick;
		copyResetTimer.Tick += OnCopyResetTick;
		copyResetTimer.Stop();
		copyResetTimer.Start();
	}

	private void OnCopyResetTick(object? sender, EventArgs e) {
		copyResetTimer?.Stop();
		IsCopiedId = false;
		IsCopiedUsername = false;
		IsCopiedEmail = false;
	}

	private string? GetFieldText(string? field) => field switch {
		"Id" => User?.Id > 0 ? User.Id.ToString(CultureInfo.InvariantCulture) : null,
		"Username" => User?.Name,
		"Email" => User?.Email,
		_ => null,
	};

	private DelegateCommand? logoutCommand;
	public ICommand LogoutCommand => logoutCommand ??= new DelegateCommand(Logout);
	private void Logout() => UserService.Logout();

	private DelegateCommand? openFavoritesCommand;
	public IDelegateCommand OpenFavoritesCommand => openFavoritesCommand ??= new(OpenFavorites, CanOpenUserSearch);
	private void OpenFavorites() {
		if (User?.Name.IsNotBlank() == true) {
			parentViewModel?.SearchSubmit(["fav:" + User.Name]);
		}
	}

	private DelegateCommand? openUploadsCommand;
	public IDelegateCommand OpenUploadsCommand => openUploadsCommand ??= new(OpenUploads, CanOpenUserSearch);
	private void OpenUploads() {
		if (User?.Name.IsNotBlank() == true) {
			parentViewModel?.SearchSubmit(["user:" + User.Name]);
		}
	}

	private DelegateCommand? openVotedCommand;
	public IDelegateCommand OpenVotedCommand => openVotedCommand ??= new(OpenVoted, CanOpenUserSearch);
	private void OpenVoted() {
		if (User?.Name.IsNotBlank() == true) {
			parentViewModel?.SearchSubmit(["voted:" + User.Name]);
		}
	}

	private bool CanOpenUserSearch() => User?.Name.IsNotBlank() == true;
}
