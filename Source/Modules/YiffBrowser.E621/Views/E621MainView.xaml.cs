using RW.Base.WPF.Extensions;
using System.ComponentModel;
using System.Windows.Controls;
using YiffBrowser.E621.Parameters;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class E621MainView : UserControl {
	public E621MainView(ViewParameter viewParameter) {
		InitializeComponent();

		E621MainViewModel viewModel = IoC.Resolve<E621MainViewModel>()!;
		viewModel.Initialize(viewParameter);
		DataContext = viewModel;
		viewModel.PropertyChanged += ViewModel_PropertyChanged;
		EnsureTabOverview(viewModel);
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
