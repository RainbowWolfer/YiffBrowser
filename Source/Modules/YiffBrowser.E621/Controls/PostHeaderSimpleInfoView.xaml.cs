using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Converters;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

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

	private E621Post? subscribedPost;

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		PostHeaderSimpleInfoView view = (PostHeaderSimpleInfoView)d;
		view.HookPost(e.NewValue as E621Post);
		view.Update();
	}

	public PostHeaderSimpleInfoView() {
		InitializeComponent();
		Loaded += (_, _) => {
			HookPost(Post);
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
			Update();
		};
		Unloaded += (_, _) => {
			HookPost(null);
			WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
				LocalizationService.Instance,
				nameof(ILocalizationService.LanguageChanged),
				OnLanguageChanged);
		};
		Update();
	}

	private void HookPost(E621Post? post) {
		if (ReferenceEquals(subscribedPost, post)) {
			return;
		}
		if (subscribedPost != null) {
			subscribedPost.PropertyChanged -= OnSubscribedPostPropertyChanged;
		}
		subscribedPost = post;
		if (subscribedPost != null) {
			subscribedPost.PropertyChanged += OnSubscribedPostPropertyChanged;
		}
	}

	private void OnSubscribedPostPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(E621Post.Rating)
			or nameof(E621Post.UpdatedAt)
			or nameof(E621Post.File)
			or nameof(E621Post.Tags)
			or nameof(E621Post.Flags)
			or nameof(E621Post.ApproverId)
			or nameof(E621Post.UploaderName)
			or nameof(E621Post.Duration)) {
			Update();
		}
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => Update();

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
		PopupRatingText.Text = LocalizationService.Instance.GetEnumDisplay(post.Rating);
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
		LocalizationService loc = LocalizationService.Instance;
		switch (soundType) {
			case SoundWarningType.NoSound:
				SoundStatusIcon.Icon = IconNameEnum.SpeakerOff_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "SecondaryTextBrush");
				SoundStatusIcon.ToolTip = loc.GetString(LocKeys.E621_Header_NoSoundTag);
				SoundStatusIcon.Visibility = Visibility.Visible;
				break;
			case SoundWarningType.Sound:
				SoundStatusIcon.Icon = IconNameEnum.Speaker2_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "WarningBrush");
				SoundStatusIcon.ToolTip = loc.GetString(LocKeys.E621_Header_SoundTag);
				SoundStatusIcon.Visibility = Visibility.Visible;
				break;
			case SoundWarningType.SoundWarning:
				SoundStatusIcon.Icon = IconNameEnum.Speaker2_Regular;
				SoundStatusIcon.SetResourceReference(ForegroundProperty, "DangerBrush");
				SoundStatusIcon.ToolTip = loc.GetString(LocKeys.E621_Header_SoundWarningTag);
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
				? loc.Format(LocKeys.E621_Header_ClickToSearchRightCopy, uploaderTag)
				: loc.GetString(LocKeys.E621_Header_Uploader);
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
				? loc.Format(LocKeys.E621_Header_ClickToSearchRightCopy, approverTag)
				: loc.GetString(LocKeys.E621_Header_Approver);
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
		LocalizationService loc = LocalizationService.Instance;
		string mediaPart = extBadge.Length > 0 ? extBadge : loc.GetEnumDisplay(post.GetFileType());
		string soundPart = soundType switch {
			SoundWarningType.SoundWarning => loc.GetString(LocKeys.E621_Header_SoundWarningPart),
			SoundWarningType.Sound => loc.GetString(LocKeys.E621_Header_HasSoundPart),
			SoundWarningType.NoSound => loc.GetString(LocKeys.E621_Header_NoSoundPart),
			_ => string.Empty,
		};
		return loc.Format(LocKeys.E621_Header_ToolbarToolTip, post.ID, loc.GetEnumDisplay(post.Rating), mediaPart, soundPart);
	}

	private E621MainViewModel? ResolveMainViewModel() => DTextLinkNavigator.ResolveMainViewModel(this);

	private void ShowToast(string message) => ResolveMainViewModel()?.ShowToast(message);

	private Point? headerDragOrigin;

	private void PostIDButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (e.StylusDevice != null || e.ClickCount > 1 || Post == null) {
			headerDragOrigin = null;
			return;
		}
		headerDragOrigin = e.GetPosition(this);
	}

	private void PostIDButton_PreviewMouseMove(object sender, MouseEventArgs e) {
		if (headerDragOrigin is not { } origin) {
			return;
		}

		if (e.LeftButton != MouseButtonState.Pressed || e.StylusDevice != null || Post is not { } post) {
			headerDragOrigin = null;
			return;
		}

		if ((e.GetPosition(this) - origin).Length <= PostFileDragHelper.HeaderDragThresholdDip) {
			return;
		}

		headerDragOrigin = null;
		if (PostIDButton.IsMouseCaptured) {
			PostIDButton.ReleaseMouseCapture();
		}
		DetailPopup.IsOpen = false;
		PostFileDragHelper.TryBeginDrag(PostIDButton, [post], ModuleType, ShowToast);
	}

	private void PostIDButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
		headerDragOrigin = null;

	private void PostIDButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.ID.ToString(CultureInfo.InvariantCulture).CopyToClipboard();
		ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedPostIdToast, post.ID));
		e.Handled = true;
	}

	private void CopyIdButton_Click(object sender, RoutedEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.ID.ToString(CultureInfo.InvariantCulture).CopyToClipboard();
		ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedPostIdToast, post.ID));
	}

	private void CopyMd5Button_Click(object sender, RoutedEventArgs e) {
		if (Post?.File?.Md5 is not { } md5 || md5.IsBlank()) {
			return;
		}

		md5.Trim().CopyToClipboard();
		ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Header_CopiedMd5Toast));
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
		ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedUploaderToast, display));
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
		ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Header_CopiedApproverToast, raw));
		e.Handled = true;
	}

	private void CopyUrlButton_Click(object sender, RoutedEventArgs e) {
		if (Post is not { } post) {
			return;
		}

		post.GetPostLink(ModuleType).CopyToClipboard();
		ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Header_CopiedPostUrlToast));
	}

	private void CopyFileUrlButton_Click(object sender, RoutedEventArgs e) {
		string? url = Post?.File?.URL;
		if (url.IsBlank()) {
			return;
		}

		url!.CopyToClipboard();
		ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Header_CopiedFileUrlToast));
	}

	private void OpenBrowserButton_Click(object sender, RoutedEventArgs e) =>
		Post?.GetPostLink(ModuleType).OpenInBrowser();
}
