using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser.E621.Views.Subs;

public partial class ImageNoteControl : UserControl {
	public ImageNoteControl() => InitializeComponent();

	private ImageNoteOverlay? Note => DataContext as ImageNoteOverlay;

	private ImageDisplayer? Owner => VisualHelper.GetParent<ImageDisplayer>(this);

	private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => Owner?.ActivateNote(Note, read: false);

	private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e) {
		Owner?.ActivateNote(Note, read: true);
		e.Handled = true;
	}

	private void ReadText_Click(object sender, RoutedEventArgs e) => Owner?.ActivateNote(Note, read: true);

	private void CloseReader_Click(object sender, RoutedEventArgs e) {
		if (Note != null) {
			Note.IsReading = false;
		}
	}

	private void Copy_Click(object sender, RoutedEventArgs e) {
		if (Note?.Body is { Length: > 0 } body) {
			Clipboard.SetText(body);
		}
	}

	internal void FocusReader() {
		if (Reader.Visibility == Visibility.Visible) {
			Reader.Focus();
		}
	}
}
