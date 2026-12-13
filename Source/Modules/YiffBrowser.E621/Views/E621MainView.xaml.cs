using RW.Base.WPF.Extensions;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class E621MainView : UserControl {
	private Window? hookedWindow;

	public E621MainView(ViewParameter viewParameter) {
		InitializeComponent();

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
		Window? window = Window.GetWindow(this);
		if (window != null && !ReferenceEquals(window, hookedWindow)) {
			UnhookWindow();
			hookedWindow = window;
			hookedWindow.PreviewKeyDown += Window_PreviewKeyDown;
		}
	}

	private void E621MainView_Unloaded(object sender, RoutedEventArgs e) => UnhookWindow();

	private void UnhookWindow() {
		if (hookedWindow != null) {
			hookedWindow.PreviewKeyDown -= Window_PreviewKeyDown;
			hookedWindow = null;
		}
	}

	private void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (DataContext is not E621MainViewModel vm) {
			return;
		}

		// F9: Boss Key / Quick Blur
		if (e.Key == Key.F9 && Keyboard.Modifiers == ModifierKeys.None) {
			vm.IsPanicBlurActive = !vm.IsPanicBlurActive;
			e.Handled = true;
			return;
		}

		if (e.Key == Key.Escape && vm.IsPanicBlurActive) {
			vm.IsPanicBlurActive = false;
			e.Handled = true;
			return;
		}

		if (vm.IsPanicBlurActive) {
			return;
		}

		// Ctrl+B: toggle left side panel; Ctrl+Shift+B: toggle right side panel
		if (e.Key == Key.B) {
			if (Keyboard.Modifiers == ModifierKeys.Control) {
				if (vm.IsTabOverviewVisible) {
					vm.ShowBookmarksPanel = !vm.ShowBookmarksPanel;
					e.Handled = true;
					return;
				}
				if (FindVisiblePostDetailViewModel(MainRoot) is { } detailVm) {
					detailVm.ToggleLeftPanelCommand.Execute(null);
					e.Handled = true;
					return;
				}
			} else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) {
				if (FindVisiblePostDetailViewModel(MainRoot) is { } detailVm) {
					detailVm.ToggleRightPanelCommand.Execute(null);
					e.Handled = true;
					return;
				}
			}
		}
	}

	private static PostDetailViewModel? FindVisiblePostDetailViewModel(DependencyObject root) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is UIElement ui && !ui.IsVisible) {
				continue;
			}
			if (child is PostDetailView { DataContext: PostDetailViewModel vm }) {
				return vm;
			}
			if (FindVisiblePostDetailViewModel(child) is { } found) {
				return found;
			}
		}
		return null;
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
