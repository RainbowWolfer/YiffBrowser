using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Converters;

namespace YiffBrowser.E621.Controls;

public partial class SourceHyperLinkButton : UserControl {

	public string? URL {
		get => (string?)GetValue(URLProperty);
		set => SetValue(URLProperty, value);
	}

	public static readonly DependencyProperty URLProperty = DependencyProperty.Register(
		nameof(URL),
		typeof(string),
		typeof(SourceHyperLinkButton),
		new PropertyMetadata(string.Empty, OnUrlChanged)
	);

	public string? SiteIconPath {
		get => (string?)GetValue(SiteIconPathProperty);
		private set => SetValue(SiteIconPathPropertyKey, value);
	}

	private static readonly DependencyPropertyKey SiteIconPathPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(SiteIconPath),
		typeof(string),
		typeof(SourceHyperLinkButton),
		new PropertyMetadata(null)
	);

	public static readonly DependencyProperty SiteIconPathProperty = SiteIconPathPropertyKey.DependencyProperty;

	public bool HasSiteIcon {
		get => (bool)GetValue(HasSiteIconProperty);
		private set => SetValue(HasSiteIconPropertyKey, value);
	}

	private static readonly DependencyPropertyKey HasSiteIconPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(HasSiteIcon),
		typeof(bool),
		typeof(SourceHyperLinkButton),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty HasSiteIconProperty = HasSiteIconPropertyKey.DependencyProperty;

	private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is SourceHyperLinkButton control) {
			control.UpdateSiteIcon();
		}
	}

	public SourceHyperLinkButton() {
		InitializeComponent();
		UpdateSiteIcon();
	}

	private void UpdateSiteIcon() {
		string? resolved = UrlIconConverter.ResolveIconPath(URL);
		SiteIconPath = resolved;
		HasSiteIcon = !string.IsNullOrEmpty(resolved);
	}

	private void MainButton_Click(object sender, RoutedEventArgs e) {
		string? target = UrlIconConverter.NormalizeSourceUrl(URL);
		if (!string.IsNullOrEmpty(target)) {
			target.OpenInBrowser();
		}
	}

	private void CopyItem_Click(object sender, RoutedEventArgs e) => URL.CopyToClipboard();
}
