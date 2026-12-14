using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;

namespace YiffBrowser.BaseFramework.Views.Dialogs;

public partial class SettingsPackageDialog : WindowBase {
	private readonly bool isImport;
	private readonly SettingsPackageSections availableSections;

	public SettingsPackageSections SelectedSections { get; private set; }
	public ListImportMode SelectedListMode => RbReplace.IsChecked == true ? ListImportMode.Replace : ListImportMode.MergeDeduplicate;

	public SettingsPackageDialog(bool isImport, SettingsPackageSections availableSections, SettingsPackageSections initialSelection, string? sourceFileName = null) {
		InitializeComponent();

		this.isImport = isImport;
		this.availableSections = availableSections;
		CaptionButtons = DialogCaptionButtons.HideMinimizeAndMaximize;

		Title = isImport ? "Import Settings Package" : "Export Settings Package";
		HeaderTitle.Text = isImport ? "Import Settings Package" : "Export Settings Package";
		HeaderSubtitle.Text = isImport
			? $"Choose which sections to import{(string.IsNullOrWhiteSpace(sourceFileName) ? string.Empty : $" from {sourceFileName}")}. Changes are saved immediately."
			: "Choose which settings and data sections to bundle into a portable JSON file.";
		ConfirmButton.Content = isImport ? "Import" : "Export...";

		ConfigureCheckBox(CbGeneral, SettingsPackageSections.GeneralSettings, initialSelection);
		ConfigureCheckBox(CbShortcuts, SettingsPackageSections.Shortcuts, initialSelection);
		ConfigureCheckBox(CbVideo, SettingsPackageSections.VideoControls, initialSelection);
		ConfigureCheckBox(CbBookmarks, SettingsPackageSections.Bookmarks, initialSelection);
		ConfigureCheckBox(CbTagLists, SettingsPackageSections.TagLists, initialSelection);
		ConfigureCheckBox(CbQuickPresets, SettingsPackageSections.QuickSearchPresets, initialSelection);

		UpdateUiState();
	}

	private void ConfigureCheckBox(CheckBox cb, SettingsPackageSections flag, SettingsPackageSections initialSelection) {
		bool available = availableSections.HasFlag(flag);
		cb.IsEnabled = available;
		cb.Opacity = available ? 1.0 : 0.42;
		cb.IsChecked = available && initialSelection.HasFlag(flag);
	}

	private SettingsPackageSections CollectSelection() {
		SettingsPackageSections result = SettingsPackageSections.None;
		if (CbGeneral.IsEnabled && CbGeneral.IsChecked == true) result |= SettingsPackageSections.GeneralSettings;
		if (CbShortcuts.IsEnabled && CbShortcuts.IsChecked == true) result |= SettingsPackageSections.Shortcuts;
		if (CbVideo.IsEnabled && CbVideo.IsChecked == true) result |= SettingsPackageSections.VideoControls;
		if (CbBookmarks.IsEnabled && CbBookmarks.IsChecked == true) result |= SettingsPackageSections.Bookmarks;
		if (CbTagLists.IsEnabled && CbTagLists.IsChecked == true) result |= SettingsPackageSections.TagLists;
		if (CbQuickPresets.IsEnabled && CbQuickPresets.IsChecked == true) result |= SettingsPackageSections.QuickSearchPresets;
		return result;
	}

	private void UpdateUiState() {
		SettingsPackageSections selected = CollectSelection();
		ConfirmButton.IsEnabled = selected != SettingsPackageSections.None;

		bool anyListSelected = selected.HasFlag(SettingsPackageSections.Bookmarks)
			|| selected.HasFlag(SettingsPackageSections.TagLists)
			|| selected.HasFlag(SettingsPackageSections.QuickSearchPresets);
		ListModePanel.Visibility = isImport && anyListSelected ? Visibility.Visible : Visibility.Collapsed;
	}

	private void SectionCheckChanged(object sender, RoutedEventArgs e) => UpdateUiState();

	private void SelectAll_Click(object sender, RoutedEventArgs e) {
		SetAll(true);
		UpdateUiState();
	}

	private void SelectShortcutsOnly_Click(object sender, RoutedEventArgs e) {
		SetAll(false);
		if (CbShortcuts.IsEnabled) {
			CbShortcuts.IsChecked = true;
		}
		UpdateUiState();
	}

	private void ClearAll_Click(object sender, RoutedEventArgs e) {
		SetAll(false);
		UpdateUiState();
	}

	private void SetAll(bool value) {
		foreach (CheckBox cb in new[] { CbGeneral, CbShortcuts, CbVideo, CbBookmarks, CbTagLists, CbQuickPresets }) {
			if (cb.IsEnabled) {
				cb.IsChecked = value;
			}
		}
	}

	private void ConfirmButton_Click(object sender, RoutedEventArgs e) {
		SelectedSections = CollectSelection();
		if (SelectedSections == SettingsPackageSections.None) {
			return;
		}
		DialogResult = true;
	}

	protected override void OnPreviewKeyDown(KeyEventArgs e) {
		if (e.Key == Key.Escape) {
			DialogResult = false;
			e.Handled = true;
			return;
		}
		base.OnPreviewKeyDown(e);
	}
}
