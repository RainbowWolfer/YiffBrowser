using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Controls;

internal class PostItemWidthOptionSelector : Control {
	public PostItemWidthOptionSelector() {
		Loaded += (_, _) => UpdateSelection();
		IsVisibleChanged += (_, _) => {
			if (IsVisible) {
				UpdateSelection();
			}
		};
	}

	public IReadOnlyList<PostItemWidthOption> PostItemWidthOptions {
		get => (IReadOnlyList<PostItemWidthOption>)GetValue(PostItemWidthOptionsProperty);
		set => SetValue(PostItemWidthOptionsProperty, value);
	}

	public static readonly DependencyProperty PostItemWidthOptionsProperty = DependencyProperty.Register(
		nameof(PostItemWidthOptions),
		typeof(IReadOnlyList<PostItemWidthOption>),
		typeof(PostItemWidthOptionSelector),
		new PropertyMetadata(null, OnPostItemWidthOptionsChanged)
	);

	private static void OnPostItemWidthOptionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostItemWidthOptionSelector self) {
			self.UpdateItemsSource();
		}
	}

	public PostItemWidthOption SelectedPostItemWidthOption {
		get => (PostItemWidthOption)GetValue(SelectedPostItemWidthOptionProperty);
		set => SetValue(SelectedPostItemWidthOptionProperty, value);
	}

	public static readonly DependencyProperty SelectedPostItemWidthOptionProperty = DependencyProperty.Register(
		nameof(SelectedPostItemWidthOption),
		typeof(PostItemWidthOption),
		typeof(PostItemWidthOptionSelector),
		new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedPostItemWidthOptionChanged)
	);

	private static void OnSelectedPostItemWidthOptionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostItemWidthOptionSelector self) {
			self.UpdateSelection();
		}
	}

	private ButtonGroup? buttonGroup;

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		buttonGroup = (ButtonGroup?)GetTemplateChild("PART_ButtonGroup");
		UpdateItemsSource();
	}

	private void UpdateItemsSource() {
		if (buttonGroup is null) {
			return;
		}

		foreach (RadioButton existing in buttonGroup.Items.OfType<RadioButton>()) {
			existing.Click -= Button_Click;
		}
		buttonGroup.Items.Clear();

		if (PostItemWidthOptions != null) {
			foreach (PostItemWidthOption item in PostItemWidthOptions) {
				RadioButton button = new() {
					Tag = item,
				};
				if (!string.IsNullOrEmpty(item.NameKey)) {
					button.SetBinding(ContentControl.ContentProperty, new Binding($"[{item.NameKey}]") {
						Source = TranslationSource.Instance,
						Mode = BindingMode.OneWay,
					});
				} else {
					button.Content = item.Name;
				}
				button.Click += Button_Click;
				buttonGroup.Items.Add(button);
			}
		}

		UpdateSelection();
	}

	private void UpdateSelection() {
		if (buttonGroup is null) {
			return;
		}

		PostItemWidthOption? selected = SelectedPostItemWidthOption;
		foreach (RadioButton button in buttonGroup.Items.OfType<RadioButton>()) {
			if (button.Tag is not PostItemWidthOption item) {
				continue;
			}

			bool isSelected = selected is not null && item.Equals(selected);
			if (button.IsChecked != isSelected) {
				button.IsChecked = isSelected;
			}
		}
	}

	private void Button_Click(object sender, RoutedEventArgs e) {
		if (sender is RadioButton radioButton && radioButton.Tag is PostItemWidthOption item) {
			SelectedPostItemWidthOption = item;
		}
	}
}
