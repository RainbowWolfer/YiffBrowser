using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.Strings;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class CollectionsPanel : UserControl {
	public CollectionsPanel() => InitializeComponent();

	private void NewCollectionNameBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Enter && DataContext is CollectionsPanelViewModel vm && vm.CreateCollectionCommand.CanExecute(null)) {
			vm.CreateCollectionCommand.Execute(null);
			e.Handled = true;
		}
	}

	private void CollectionsDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		if (CollectionsDataGrid.SelectedItem is LocalCollectionRow row
			&& DataContext is CollectionsPanelViewModel vm
			&& vm.OpenCollectionCommand.CanExecute(row)) {
			vm.OpenCollectionCommand.Execute(row);
			e.Handled = true;
		}
	}
}

[DockPanelID(nameof(CollectionsPanelItem), remainInstance: true)]
internal class CollectionsPanelItem : DockPanelItemBase<CollectionsPanel> {
	public CollectionsPanelItem() {
		SetLocalizedName(LocKeys.E621_Dock_Panels_Collections);
		Icon = IconNameEnum.Bookmark_Regular;
	}

	public override void Focus() {
		base.Focus();
		if (Content.DataContext is CollectionsPanelViewModel vm) {
			vm.RefreshCommand.Execute(null);
		}
	}
}

internal sealed class LocalCollectionRow(LocalCollection collection) {
	public LocalCollection Collection { get; } = collection;
	public string Id => Collection.Id;
	public string Name => Collection.Name;
	public int PostCount => Collection.PostCount;
	public string CountLabel => PostCount == 1 ? "1 post" : $"{PostCount} posts";
	public DateTime UpdatedAt => Collection.UpdatedAt;
}

internal class CollectionsPanelViewModel : DockPanelViewModelBase<CollectionsPanelItem> {
	public ObservableCollection<LocalCollectionRow> Collections { get; } = [];

	public string NewCollectionName {
		get => GetProperty(() => NewCollectionName);
		set {
			SetProperty(() => NewCollectionName, value);
			createCollectionCommand?.RaiseCanExecuteChanged();
		}
	}

	public bool HasCollections => Collections.Count > 0;

	public string SummaryText => Collections.Count switch {
		0 => "0 collections",
		1 => "1 collection",
		_ => $"{Collections.Count} collections",
	};

	private LocalCollectionService? service;
	private bool isListening;

	protected override void OnInitialized() {
		base.OnInitialized();
		EnsureListening();
		Refresh();
	}

	public override void Dispose() {
		if (isListening && service != null) {
			service.Changed -= OnCollectionsChanged;
			isListening = false;
		}
		base.Dispose();
	}

	private void EnsureListening() {
		if (isListening || ViewParameter == null) {
			return;
		}

		service = LocalCollectionService.Get(ViewParameter.ModuleType);
		service.EnsureLoaded();
		service.Changed += OnCollectionsChanged;
		isListening = true;
	}

	private void OnCollectionsChanged(object? sender, EventArgs e) {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Refresh();
		} else {
			dispatcher.BeginInvoke(Refresh);
		}
	}

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(Refresh);
	private void Refresh() {
		EnsureListening();
		Collections.Clear();
		if (service != null) {
			foreach (LocalCollection col in service.GetAll().OrderByDescending(c => c.UpdatedAt)) {
				Collections.Add(new LocalCollectionRow(col));
			}
		}

		RaisePropertyChanged(() => HasCollections);
		RaisePropertyChanged(() => SummaryText);
	}

	private DelegateCommand? createCollectionCommand;
	public IDelegateCommand CreateCollectionCommand => createCollectionCommand ??= new(CreateCollection);
	private void CreateCollection() {
		EnsureListening();
		if (service == null) {
			return;
		}

		LocalCollection created = service.Create(NewCollectionName);
		NewCollectionName = string.Empty;
		MainViewModel.ShowToast($"Created collection \"{created.Name}\"");
	}

	private DelegateCommand<LocalCollectionRow?>? openCollectionCommand;
	public IDelegateCommand OpenCollectionCommand => openCollectionCommand ??= new(row => OpenCollection(row, activate: true), CanUseRow);

	private DelegateCommand<LocalCollectionRow?>? openCollectionInBackgroundCommand;
	public IDelegateCommand OpenCollectionInBackgroundCommand => openCollectionInBackgroundCommand ??= new(row => OpenCollection(row, activate: false), CanUseRow);

	private void OpenCollection(LocalCollectionRow? row, bool activate) {
		if (row?.Collection != null) {
			MainViewModel.OpenLocalCollectionTab(row.Collection, activate);
		}
	}

	private DelegateCommand<LocalCollectionRow?>? renameCollectionCommand;
	public IDelegateCommand RenameCollectionCommand => renameCollectionCommand ??= new(PromptAndRenameCollection, CanUseRow);

	private void PromptAndRenameCollection(LocalCollectionRow? row) {
		if (row == null) {
			return;
		}

		Window? owner = MainViewModel.UserControl?.Object is { } uc ? Window.GetWindow(uc) : Application.Current?.MainWindow;
		string? updated = LocalCollectionDialogs.PromptName(owner, "Rename Collection", row.Name);
		if (!string.IsNullOrWhiteSpace(updated)) {
			RenameCollection(row, updated);
		}
	}

	internal void RenameCollection(LocalCollectionRow row, string newName) {
		EnsureListening();
		if (service != null && service.Rename(row.Id, newName)) {
			MainViewModel.ShowToast($"Renamed collection to \"{newName.Trim()}\"");
		}
	}

	private DelegateCommand<LocalCollectionRow?>? deleteCollectionCommand;
	public IDelegateCommand DeleteCollectionCommand => deleteCollectionCommand ??= new(DeleteCollection, CanUseRow);
	private void DeleteCollection(LocalCollectionRow? row) {
		EnsureListening();
		if (row != null && service != null && service.Delete(row.Id)) {
			MainViewModel.ShowToast($"Deleted collection \"{row.Name}\"");
		}
	}

	private static bool CanUseRow(LocalCollectionRow? row) => row?.Collection != null;
}
