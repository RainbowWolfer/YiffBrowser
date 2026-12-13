using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.Subs;

public partial class UserView : UserControl {
	public UserView() {
		InitializeComponent();
		IsVisibleChanged += UserView_IsVisibleChanged;
	}

	private void UserView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (e.NewValue is true && DataContext is UserViewModel vm) {
			vm.RefreshGreeting();
		}
	}
}

internal class UserViewModel : E621ViewModelBase, IDisposable {

	private E621MainViewModel? parentViewModel;

	public void Dispose() {
		if (UserService != null) {
			UserService.LoginChanged -= UserService_LoginChanged;
		}
	}

	public E621User? User {
		get => GetProperty(() => User);
		set => SetProperty(() => User, value);
	}

	public E621Post? AvatarPost {
		get => GetProperty(() => AvatarPost);
		set {
			SetProperty(() => AvatarPost, value);
			RaisePropertyChanged(() => AvatarUrl);
		}
	}

	public string? AvatarUrl => AvatarPost?.Preview?.URL.NotBlankCheck() ?? AvatarPost?.Sample?.URL.NotBlankCheck();

	public WelcomeGreeting Greeting {
		get => GetProperty(() => Greeting);
		private set {
			SetProperty(() => Greeting, value);
			RaisePropertyChanged(() => GreetingText);
			RaisePropertyChanged(() => GreetingToolTip);
		}
	}

	public string GreetingText => Greeting.Text;

	public string GreetingToolTip => $"This is \"Hello\" in {Greeting.Language}\nClick to switch";

	public E621UserService UserService {
		get => GetProperty(() => UserService);
		private set => SetProperty(() => UserService, value);
	}

	protected override void OnInitialize() {
		RefreshGreeting();
		UserService = E621UserService.GetUserService(ViewParameter.ModuleType);
		UserService.LoginChanged += UserService_LoginChanged;
		ApplyUser(UserService.LoggedInUser, UserService.AvatarPost);
	}

	private DelegateCommand? refreshGreetingCommand;
	public ICommand RefreshGreetingCommand => refreshGreetingCommand ??= new DelegateCommand(RefreshGreeting);
	public void RefreshGreeting() {
		Greeting = WelcomeInLanguages.GetRandom(Greeting.Text.IsNotBlank() ? Greeting : null);
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);
		this.parentViewModel = parentViewModel as E621MainViewModel;
	}

	private void UserService_LoginChanged(E621User? sender, E621Post? args) => ApplyUser(sender, args);

	private void ApplyUser(E621User? user, E621Post? avatar) {
		User = user;
		AvatarPost = avatar;
		openFavoritesCommand?.RaiseCanExecuteChanged();
		openUploadsCommand?.RaiseCanExecuteChanged();
		openVotedCommand?.RaiseCanExecuteChanged();
	}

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
