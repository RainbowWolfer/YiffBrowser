using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Controls;

public partial class PostDisplayerContextMenu : ContextMenu {

	/// <summary>The <see cref="Views.Subs.IPostDisplayer"/> owning this menu. Its DataContext carries the post commands.</summary>
	public object? Displayer {
		get => GetValue(DisplayerProperty);
		set => SetValue(DisplayerProperty, value);
	}

	public static readonly DependencyProperty DisplayerProperty = DependencyProperty.Register(
		nameof(Displayer),
		typeof(object),
		typeof(PostDisplayerContextMenu),
		new PropertyMetadata(null)
	);

	public bool IsVideo {
		get => (bool)GetValue(IsVideoProperty);
		set => SetValue(IsVideoProperty, value);
	}

	public static readonly DependencyProperty IsVideoProperty = DependencyProperty.Register(
		nameof(IsVideo),
		typeof(bool),
		typeof(PostDisplayerContextMenu),
		new PropertyMetadata(false)
	);

	/// <summary>Set by the image displayer only, so the image specific items do not bind against a video displayer.</summary>
	public object? ImageDisplayer {
		get => GetValue(ImageDisplayerProperty);
		set => SetValue(ImageDisplayerProperty, value);
	}

	public static readonly DependencyProperty ImageDisplayerProperty = DependencyProperty.Register(
		nameof(ImageDisplayer),
		typeof(object),
		typeof(PostDisplayerContextMenu),
		new PropertyMetadata(null)
	);

	/// <summary>Set by the video displayer only, so video-specific commands do not bind against an image displayer.</summary>
	public object? VideoDisplayer {
		get => GetValue(VideoDisplayerProperty);
		set => SetValue(VideoDisplayerProperty, value);
	}

	public static readonly DependencyProperty VideoDisplayerProperty = DependencyProperty.Register(
		nameof(VideoDisplayer),
		typeof(object),
		typeof(PostDisplayerContextMenu),
		new PropertyMetadata(null)
	);

	public VideoControlsParameters? VideoControlsParameters {
		get => (VideoControlsParameters?)GetValue(VideoControlsParametersProperty);
		set => SetValue(VideoControlsParametersProperty, value);
	}

	public static readonly DependencyProperty VideoControlsParametersProperty = DependencyProperty.Register(
		nameof(VideoControlsParameters),
		typeof(VideoControlsParameters),
		typeof(PostDisplayerContextMenu),
		new PropertyMetadata(null)
	);

	public PostDisplayerContextMenu() => InitializeComponent();

	protected override void OnOpened(RoutedEventArgs e) {
		base.OnOpened(e);
		if ((Displayer as FrameworkElement)?.DataContext is not PostDetailViewModel { Post: { ID: > 0 } post, ParentViewModel: { } postsVm }) {
			return;
		}

		E621Post[] targets = [post];
		Window? ownerWindow = PlacementTarget != null ? Window.GetWindow(PlacementTarget) : Application.Current?.MainWindow;
		void ShowToast(string msg) => postsVm.TabItem?.ParentViewModel.ShowToast(msg);

		PostCurationMenuBuilder.PopulateAddToCollectionSubmenu(
			DetailAddToCollectionMenu,
			targets,
			postsVm.ModuleType,
			ownerWindow,
			ShowToast);

		if (postsVm.IsUserLoggedIn) {
			PostCurationMenuBuilder.PopulateAddToMySetSubmenu(
				DetailAddToMySetMenu,
				targets,
				postsVm.ModuleType,
				ShowToast,
				openMySetsPanel: () => postsVm.TabItem?.ParentViewModel.ShowPoolsPanel(catalogIndex: 1, onlyMySets: true));
		}
	}
}
