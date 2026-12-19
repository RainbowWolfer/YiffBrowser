using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Converters;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Controls;

public partial class PostHeaderSimpleInfoView : UserControl {
	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(PostHeaderSimpleInfoView),
		new PropertyMetadata(null, OnPostChanged)
	);

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(PostHeaderSimpleInfoView),
		new PropertyMetadata(ModuleType.E621)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
		((PostHeaderSimpleInfoView)d).Update();

	public PostHeaderSimpleInfoView() {
		InitializeComponent();
		Update();
	}

	private void Update() {
		E621Post? post = Post;
		if (post == null) {
			PostIDButton.IsEnabled = false;
			PostIDText.Text = "#—";
			PopupPostIdText.Text = "#—";
			ExtBadgeText.Visibility = Visibility.Collapsed;
			DurationText.Visibility = Visibility.Collapsed;
			SoundStatusIcon.Visibility = Visibility.Collapsed;
			UpdatedRow.Visibility = Visibility.Collapsed;
			UploaderRow.Visibility = Visibility.Collapsed;
			ApproverRow.Visibility = Visibility.Collapsed;
			Md5Row.Visibility = Visibility.Collapsed;
			CopyFileUrlButton.IsEnabled = false;
			return;
		}

		PostIDButton.IsEnabled = true;
		string idLabel = $"#{post.ID}";
		PostIDText.Text = idLabel;
		PopupPostIdText.Text = idLabel;

		// Rating badge (toolbar + popup)
		Color ratingColor = post.Rating.GetRatingColor();
		IconNameEnum ratingIcon = post.Rating.GetRatingIcon();
		SolidColorBrush ratingFg = new(ratingColor);
		SolidColorBrush ratingBg = new(Color.FromArgb(0x22, ratingColor.R, ratingColor.G, ratingColor.B));
		SolidColorBrush ratingBorder = new(Color.FromArgb(0x66, ratingColor.R, ratingColor.G, ratingColor.B));
		ratingFg.Freeze();
		ratingBg.Freeze();
		ratingBorder.Freeze();

		ToolbarRatingBadge.Background = ratingBg;
		ToolbarRatingBadge.BorderBrush = ratingBorder;
		ToolbarRatingIcon.Icon = ratingIcon;
		ToolbarRatingIcon.Foreground = ratingFg;
		ToolbarRatingText.Text = post.Rating.ToString()[..1];
		ToolbarRatingText.Foreground = ratingFg;

		PopupRatingBadge.Background = ratingBg;
		PopupRatingBadge.BorderBrush = ratingBorder;
		PopupRatingIcon.Icon = ratingIcon;
		PopupRatingIcon.Foreground = ratingFg;
		PopupRatingText.Text = post.Rating.ToString();
		PopupRatingText.Foreground = ratingFg;

		// Media type, extension, duration & sound warning
		E621FileType type = post.GetFileType();
		IconNameEnum typeIcon = type.GetIcon();
		TypeIcon.Icon = typeIcon;
		FileRowLabel.IconName = typeIcon;

		string extBadge = PostHeaderInfoFormatter.FormatExtensionBadge(post);
		ExtBadgeText.Text = extBadge;
		ExtBadgeText.Visibility = extBadge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
		PopupExtText.Text = extBadge.Length > 0 ? extBadge : type.ToString().ToUpperInvariant();
		PopupExtBadge.Visibility = PopupExtText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

		bool hasDuration = post.Duration.IsNotBlank();
		DurationText.Text = TimeDurationConverter.Convert(post.Duration);
		DurationText.Visibility = hasDuration.ToVisibility();

		SoundWarningType soundType = post.GetSoundWarningType();
		switch (soundType) {
			case SoundWarningType.NoSound:
				SoundStatusIcon.Icon = IconNameEnum.SpeakerOff_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "SecondaryTextBrush");
				SoundStatusIcon.ToolTip = "This post has 'no_sound' tag";
				SoundStatusIcon.Visibility = Visibility.Visible;
				break;
			case SoundWarningType.Sound:
				SoundStatusIcon.Icon = IconNameEnum.Speaker2_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "WarningBrush");
				SoundStatusIcon.ToolTip = "This post has 'sound' tag";
				SoundStatusIcon.Visibility = Visibility.Visible;
				break;
			case SoundWarningType.SoundWarning:
				SoundStatusIcon.Icon = IconNameEnum.Speaker2_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "DangerBrush");
				SoundStatusIcon.ToolTip = "This post has 'sound_warning' tag";
				SoundStatusIcon.Visibility = Visibility.Visible;
				break;
			default:
				SoundStatusIcon.Visibility = Visibility.Collapsed;
				break;
		}

		PostIDButton.ToolTip = BuildToolbarToolTip(post, extBadge, soundType);

		// Flag pills in popup header
		ApplyStatusBadge(FlagDeletedBadge, post.Flags?.deleted == true, "DangerBrush");
		ApplyStatusBadge(FlagFlaggedBadge, post.Flags?.flagged == true, "DangerBrush");
		ApplyStatusBadge(FlagPendingBadge, post.Flags?.pending == true, "WarningBrush");

		// File summary row
		SizeInfoText.Text = PostHeaderInfoFormatter.FormatFileSummary(post);
		FileRow.ToolTip = PostHeaderInfoFormatter.FormatFileToolTip(post);

		// Timestamps
		DateTime nowLocal = DateTime.Now;
		CreatedDateText.Text = PostHeaderInfoFormatter.FormatTimestamp(post.CreatedAt);
		CreatedRow.ToolTip = PostHeaderInfoFormatter.FormatTimestampToolTip(post.CreatedAt, nowLocal);

		bool showUpdated = PostHeaderInfoFormatter.ShouldShowUpdatedAt(post.CreatedAt, post.UpdatedAt);
		UpdatedRow.Visibility = showUpdated.ToVisibility();
		if (showUpdated) {
			UpdatedAtText.Text = PostHeaderInfoFormatter.FormatTimestamp(post.UpdatedAt);
			UpdatedRow.ToolTip = PostHeaderInfoFormatter.FormatTimestampToolTip(post.UpdatedAt, nowLocal);
		}

		// Uploader row
		string uploaderDisplay = PostHeaderInfoFormatter.FormatUploaderDisplay(post);
		string? uploaderTag = PostHeaderInfoFormatter.BuildUploaderSearchTag(post);
		UploaderRow.Visibility = uploaderDisplay.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
		if (uploaderDisplay.Length > 0) {
			UploaderText.Text = uploaderDisplay;
			UploaderSearchButton.ToolTip = uploaderTag != null
				? $"Click to search {uploaderTag} · Right-click to copy"
				: "Uploader";
		}

		// Approver row (collapsed when unapproved)
		string? approverRaw = post.ApproverId?.Trim();
		bool hasApprover = !string.IsNullOrEmpty(approverRaw);
		ApproverRow.Visibility = hasApprover.ToVisibility();
		if (hasApprover) {
			string approverDisplay = int.TryParse(approverRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int approverId) && approverId > 0
				? $"#{approverId}"
				: approverRaw!;
			string? approverTag = PostHeaderInfoFormatter.BuildApproverSearchTag(approverRaw);
			ApproverIdText.Text = approverDisplay;
			ApproverSearchButton.ToolTip = approverTag != null
				? $"Click to search {approverTag} · Right-click to copy"
				: "Approver";
		}

		// MD5 row
		string md5Display = PostHeaderInfoFormatter.TruncateMd5(post.File?.Md5);
		Md5Row.Visibility = md5Display.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
		if (md5Display.Length > 0) {
			Md5Text.Text = md5Display;
			Md5Row.ToolTip = post.File?.Md5;
		}

		// Direct file URL action availability
		CopyFileUrlButton.IsEnabled = post.File?.URL.IsNotBlank() == true;
	}

	private static void ApplyStatusBadge(Border badge, bool visible, string brushKey) {
		badge.Visibility = visible.ToVisibility();
		if (!visible) {
			return;
		}

		if (badge.TryFindResource(brushKey) is SolidColorBrush brush) {
			Color c = brush.Color;
			SolidColorBrush bg = new(Color.FromArgb(0x22, c.R, c.G, c.B));
			SolidColorBrush border = new(Color.FromArgb(0x66, c.R, c.G, c.B));
			bg.Freeze();
			border.Freeze();
			badge.Background = bg;
			badge.BorderBrush = border;
		}
	}

	private static string BuildToolbarToolTip(E621Post post, string extBadge, SoundWarningType soundType) {
		string mediaPart = extBadge.Length > 0 ? extBadge : post.GetFileType().ToString();
		string soundPart = soundType switch {
			SoundWarningType.SoundWarning => " · Sound warning",
			SoundWarningType.Sound => " · Has sound",
			SoundWarningType.NoSound => " · No sound",
			_ => string.Empty,
		};
		return $"Post #{post.ID} · {post.Rating} · {mediaPart}{soundPart}\nClick for details · Right-click to copy ID";
	}

	private E621MainViewModel? ResolveMainViewModel() => DTextLinkNavigator.ResolveMainViewModel(this);

	private void ShowToast(string message) => ResolveMainViewModel()?.ShowToast(message);

	private void PostIDButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.ID.ToString(CultureInfo.InvariantCulture).CopyToClipboard();
		ShowToast($"Copied Post ID #{post.ID}");
		e.Handled = true;
	}

	private void CopyIdButton_Click(object sender, RoutedEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.ID.ToString(CultureInfo.InvariantCulture).CopyToClipboard();
		ShowToast($"Copied Post ID #{post.ID}");
	}

	private void CopyMd5Button_Click(object sender, RoutedEventArgs e) {
		if (Post?.File?.Md5 is not { } md5 || md5.IsBlank()) {
			return;
		}

		md5.Trim().CopyToClipboard();
		ShowToast("Copied MD5");
	}

	private void UploaderSearchButton_Click(object sender, RoutedEventArgs e) {
		string? tag = PostHeaderInfoFormatter.BuildUploaderSearchTag(Post);
		if (tag != null) {
			ResolveMainViewModel()?.OpenSearchTab([tag]);
		}
	}

	private void UploaderSearchButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		string display = PostHeaderInfoFormatter.FormatUploaderDisplay(Post);
		if (display.Length == 0) {
			return;
		}

		string toCopy = Post?.UploaderName.IsNotBlank() == true
			? Post.UploaderName!.Trim()
			: Post!.UploaderId.ToString(CultureInfo.InvariantCulture);
		toCopy.CopyToClipboard();
		ShowToast($"Copied uploader {display}");
		e.Handled = true;
	}

	private void ApproverSearchButton_Click(object sender, RoutedEventArgs e) {
		string? tag = PostHeaderInfoFormatter.BuildApproverSearchTag(Post?.ApproverId);
		if (tag != null) {
			ResolveMainViewModel()?.OpenSearchTab([tag]);
		}
	}

	private void ApproverSearchButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		string? raw = Post?.ApproverId?.Trim();
		if (string.IsNullOrEmpty(raw)) {
			return;
		}

		raw.CopyToClipboard();
		ShowToast($"Copied approver #{raw}");
		e.Handled = true;
	}

	private void CopyUrlButton_Click(object sender, RoutedEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.GetPostLink(ModuleType).CopyToClipboard();
		ShowToast("Copied post URL");
	}

	private void CopyFileUrlButton_Click(object sender, RoutedEventArgs e) {
		string? url = Post?.File?.URL;
		if (url.IsBlank()) {
			return;
		}

		url!.CopyToClipboard();
		ShowToast("Copied direct file URL");
	}

	private void OpenBrowserButton_Click(object sender, RoutedEventArgs e) =>
		Post?.GetPostLink(ModuleType).OpenInBrowser();
}
