using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Controls;

internal class TypeHintControl : Control, INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	private bool settingsSubscribed;

	public TypeHintControl() {
		Loaded += TypeHintControl_Loaded;
		Unloaded += TypeHintControl_Unloaded;
	}

	private void TypeHintControl_Loaded(object sender, RoutedEventArgs e) {
		if (!settingsSubscribed) {
			settingsSubscribed = true;
			AppSettingsChangedEvent.GlobalChanged += OnGlobalSettingsChanged;
		}
		RefreshBadgePresentation();
	}

	private void TypeHintControl_Unloaded(object sender, RoutedEventArgs e) {
		if (settingsSubscribed) {
			settingsSubscribed = false;
			AppSettingsChangedEvent.GlobalChanged -= OnGlobalSettingsChanged;
		}
	}

	private void OnGlobalSettingsChanged(object? sender, AppSettingsChangedEventArgs e) {
		if (Dispatcher.CheckAccess()) {
			RefreshBadgePresentation();
		} else {
			_ = Dispatcher.BeginInvoke(RefreshBadgePresentation);
		}
	}

	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(TypeHintControl),
		new PropertyMetadata(null, OnPostChanged)
	);

	public E621FileType FileType {
		get => (E621FileType)GetValue(FileTypeProperty);
		private set => SetValue(FileTypePropertyKey, value);
	}

	private static readonly DependencyPropertyKey FileTypePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(FileType),
		typeof(E621FileType),
		typeof(TypeHintControl),
		new PropertyMetadata(E621FileType.Unknown)
	);

	public static readonly DependencyProperty FileTypeProperty = FileTypePropertyKey.DependencyProperty;

	public SoundWarningType SoundWarningType {
		get => (SoundWarningType)GetValue(SoundWarningTypeProperty);
		private set => SetValue(SoundWarningTypePropertyKey, value);
	}

	private static readonly DependencyPropertyKey SoundWarningTypePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(SoundWarningType),
		typeof(SoundWarningType),
		typeof(TypeHintControl),
		new PropertyMetadata(SoundWarningType.None)
	);

	public static readonly DependencyProperty SoundWarningTypeProperty = SoundWarningTypePropertyKey.DependencyProperty;

	public bool ShowTypeBadge { get; private set; }
	public bool ShowVideoIcon { get; private set; }
	public string FileTypeHint { get; private set; } = string.Empty;

	private void RefreshBadgePresentation() {
		PostCardTypeBadgeMode mode = AppSettingsService.Instance?.Model.PostCardTypeBadgeMode ?? PostCardTypeBadgeMode.AnimatedOnly;
		string hint = E621TypeHintConverter.FormatCardTypeBadge(Post, FileType, mode, out bool visible, out bool showVideoIcon);

		if (ShowTypeBadge != visible) {
			ShowTypeBadge = visible;
			Raise(nameof(ShowTypeBadge));
		}
		if (ShowVideoIcon != showVideoIcon) {
			ShowVideoIcon = showVideoIcon;
			Raise(nameof(ShowVideoIcon));
		}
		if (!string.Equals(FileTypeHint, hint, StringComparison.Ordinal)) {
			FileTypeHint = hint;
			Raise(nameof(FileTypeHint));
		}
	}

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is TypeHintControl self) {
			if (e.NewValue is E621Post post) {
				self.FileType = post.GetFileType();
				self.SoundWarningType = post.GetSoundWarningType();
			} else {
				self.FileType = E621FileType.Unknown;
				self.SoundWarningType = SoundWarningType.None;
			}

			self.RefreshBadgePresentation();
		}
	}
}
