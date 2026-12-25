using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.BaseFramework.Controls;

public partial class ShortcutCheatSheetOverlay : UserControl {
	public event EventHandler? CloseRequested;
	public event EventHandler? OpenSettingsRequested;

	public ShortcutCheatSheetOverlay() {
		InitializeComponent();
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				SearchBox.Text = string.Empty;
				RebuildGroups();
			}
		};
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		if (ShortcutService.Instance is { } svc) {
			svc.ShortcutsChanged += OnShortcutsChanged;
		}
		LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
		RebuildGroups();
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) {
		if (ShortcutService.Instance is { } svc) {
			svc.ShortcutsChanged -= OnShortcutsChanged;
		}
		LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		if (!Dispatcher.CheckAccess()) {
			_ = Dispatcher.BeginInvoke(RebuildGroups);
			return;
		}
		if (IsVisible) {
			RebuildGroups();
		}
	}

	private void OnShortcutsChanged(object? sender, EventArgs e) {
		if (!Dispatcher.CheckAccess()) {
			_ = Dispatcher.BeginInvoke(RebuildGroups);
			return;
		}
		if (IsVisible) {
			RebuildGroups();
		}
	}

	public void RebuildGroups() {
		string query = (SearchBox.Text ?? string.Empty).Trim();
		ShortcutScope[] order = [
			ShortcutScope.Navigation,
			ShortcutScope.Global,
			ShortcutScope.PostsGrid,
			ShortcutScope.PostDetail,
			ShortcutScope.ImageViewer,
			ShortcutScope.VideoPlayer,
			ShortcutScope.RelationsGraph,
		];

		List<CheatSheetGroup> groups = [];
		foreach (ShortcutScope scope in order) {
			string localizedScope = ShortcutRegistry.GetLocalizedScopeDisplayName(scope);
			string englishScope = ShortcutRegistry.GetScopeDisplayName(scope);
			List<CheatSheetEntry> entries = [];
			foreach (ShortcutActionDefinition def in ShortcutRegistry.All.Where(d => d.Scope == scope)) {
				ShortcutBindingPair pair = ShortcutService.Instance?.GetBinding(def.Id) ?? def.CreateDefaultPair();
				string primary = pair.Primary is { IsEmpty: false } ? pair.Primary.ToDisplayString() : string.Empty;
				string secondary = pair.Secondary is { IsEmpty: false } ? pair.Secondary.ToDisplayString() : string.Empty;
				string localizedTitle = def.GetLocalizedTitle();
				string localizedDescription = def.GetLocalizedDescription();

				if (query.Length > 0) {
					bool match = localizedTitle.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| def.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| localizedDescription.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| def.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| localizedScope.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| englishScope.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| primary.Contains(query, StringComparison.OrdinalIgnoreCase)
						|| secondary.Contains(query, StringComparison.OrdinalIgnoreCase);
					if (!match) {
						continue;
					}
				}

				entries.Add(new CheatSheetEntry(localizedTitle, localizedDescription, primary, secondary));
			}

			if (entries.Count > 0) {
				groups.Add(new CheatSheetGroup(localizedScope.ToUpper(LocalizationService.Instance.CurrentUiCulture), entries));
			}
		}

		GroupsItemsControl.ItemsSource = groups;
	}

	private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RebuildGroups();

	private void Backdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		CloseRequested?.Invoke(this, EventArgs.Empty);
		e.Handled = true;
	}

	private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		e.Handled = true;
	}

	private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

	private void OpenSettings_Click(object sender, RoutedEventArgs e) {
		CloseRequested?.Invoke(this, EventArgs.Empty);
		OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
	}

	private sealed record CheatSheetGroup(string ScopeTitle, List<CheatSheetEntry> Entries);

	private sealed record CheatSheetEntry(string Title, string Description, string PrimaryText, string SecondaryText) {
		public bool HasPrimary => PrimaryText.Length > 0;
		public bool HasSecondary => SecondaryText.Length > 0;
		public bool IsUnbound => !HasPrimary && !HasSecondary;
	}
}
