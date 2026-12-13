using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.Subs;

public partial class UserView : UserControl {
	public UserView() => InitializeComponent();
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

	public E621UserService UserService {
		get => GetProperty(() => UserService);
		private set => SetProperty(() => UserService, value);
	}

	protected override void OnInitialize() {
		UserService = E621UserService.GetUserService(ViewParameter.ModuleType);
		UserService.LoginChanged += UserService_LoginChanged;
		ApplyUser(UserService.LoggedInUser, UserService.AvatarPost);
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
