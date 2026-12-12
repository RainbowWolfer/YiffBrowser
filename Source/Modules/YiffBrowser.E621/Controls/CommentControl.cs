using System.Windows;
using System.Windows.Controls;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Controls;

internal class CommentControl : Control {

	public E621CommentViewModel Comment {
		get => (E621CommentViewModel)GetValue(CommentProperty);
		set => SetValue(CommentProperty, value);
	}

	public static readonly DependencyProperty CommentProperty = DependencyProperty.Register(
		nameof(Comment),
		typeof(E621CommentViewModel),
		typeof(CommentControl),
		new PropertyMetadata(null, OnCommentChanged)
	);

	private static void OnCommentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is CommentControl control && control.IsLoaded) {
			control.RequestCommentLoad();
		}
	}

	public CommentControl() {
		Loaded += (_, _) => RequestCommentLoad();
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				RequestCommentLoad();
			}
		};
	}

	private void RequestCommentLoad() {
		if (IsVisible) {
			Comment?.RequestLoad();
		}
	}
}
