using RW.Base.WPF.Extensions;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class E621MainView : UserControl {
	private readonly E621ShortcutDispatcher shortcutDispatcher;

	public E621MainView(ViewParameter viewParameter) {
		InitializeComponent();

		shortcutDispatcher = new E621ShortcutDispatcher(this);

		E621MainViewModel viewModel = IoC.Resolve<E621MainViewModel>()!;
		viewModel.Initialize(viewParameter);
		DataContext = viewModel;
		HandyControl.Controls.ConfettiCannon.SetToken(ConfettiContainer, viewModel.ConfettiToken);
		viewModel.PropertyChanged += ViewModel_PropertyChanged;
		EnsureTabOverview(viewModel);

		Loaded += E621MainView_Loaded;
		Unloaded += E621MainView_Unloaded;
	}

	private void E621MainView_Loaded(object sender, RoutedEventArgs e) {
		if (Window.GetWindow(this) is { } window) {
			shortcutDispatcher.Attach(window);
		}
	}

	private void E621MainView_Unloaded(object sender, RoutedEventArgs e) => shortcutDispatcher.Detach();

	private void ShortcutCheatSheetOverlay_CloseRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.IsShortcutCheatSheetVisible = false;
		}
	}

	private void ShortcutCheatSheetOverlay_OpenSettingsRequested(object? sender, EventArgs e) {
		if (DataContext is E621MainViewModel vm) {
			vm.OpenShortcutsSettings();
		}
	}

	private void PanicOverlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		if (DataContext is E621MainViewModel vm && vm.IsPanicBlurActive) {
			vm.IsPanicBlurActive = false;
			e.Handled = true;
		}
	}

	private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(E621MainViewModel.IsTabOverviewVisible)
			&& DataContext is E621MainViewModel viewModel) {
			EnsureTabOverview(viewModel);
		}
	}

	private void EnsureTabOverview(E621MainViewModel viewModel) {
		if (!viewModel.IsTabOverviewVisible || TabOverviewHost.Content != null) {
			return;
		}

		TabOverviewHost.Content = new TabOverviewView();
	}
}
