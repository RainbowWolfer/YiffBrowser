using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

public partial class BlacklistCover : UserControl {
	public BlacklistCover() {
		InitializeComponent();
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
	}

	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(BlacklistCover),
		new PropertyMetadata(null, OnAppearanceSourceChanged)
	);

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(BlacklistCover),
		new PropertyMetadata(ModuleType.E621, OnAppearanceSourceChanged)
	);

	public bool RevealOnClick {
		get => (bool)GetValue(RevealOnClickProperty);
		set => SetValue(RevealOnClickProperty, value);
	}

	public static readonly DependencyProperty RevealOnClickProperty = DependencyProperty.Register(
		nameof(RevealOnClick),
		typeof(bool),
		typeof(BlacklistCover),
		new PropertyMetadata(false, OnAppearanceSourceChanged)
	);

	public bool ShowOverlay {
		get => (bool)GetValue(ShowOverlayProperty);
		private set => SetValue(ShowOverlayPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ShowOverlayPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ShowOverlay),
		typeof(bool),
		typeof(BlacklistCover),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty ShowOverlayProperty = ShowOverlayPropertyKey.DependencyProperty;

	public bool ShowBlurCaption {
		get => (bool)GetValue(ShowBlurCaptionProperty);
		private set => SetValue(ShowBlurCaptionPropertyKey, value);
	}

	private static readonly DependencyPropertyKey ShowBlurCaptionPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(ShowBlurCaption),
		typeof(bool),
		typeof(BlacklistCover),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty ShowBlurCaptionProperty = ShowBlurCaptionPropertyKey.DependencyProperty;

	public bool IsBlurActive {
		get => (bool)GetValue(IsBlurActiveProperty);
		private set => SetValue(IsBlurActivePropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsBlurActivePropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsBlurActive),
		typeof(bool),
		typeof(BlacklistCover),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsBlurActiveProperty = IsBlurActivePropertyKey.DependencyProperty;

	public bool IsCovered {
		get => (bool)GetValue(IsCoveredProperty);
		private set => SetValue(IsCoveredPropertyKey, value);
	}

	private static readonly DependencyPropertyKey IsCoveredPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsCovered),
		typeof(bool),
		typeof(BlacklistCover),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsCoveredProperty = IsCoveredPropertyKey.DependencyProperty;

	public string Hint {
		get => (string)GetValue(HintProperty);
		private set => SetValue(HintPropertyKey, value);
	}

	private static readonly DependencyPropertyKey HintPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(Hint),
		typeof(string),
		typeof(BlacklistCover),
		new PropertyMetadata(string.Empty)
	);

	public static readonly DependencyProperty HintProperty = HintPropertyKey.DependencyProperty;

	public string Caption {
		get => (string)GetValue(CaptionProperty);
		private set => SetValue(CaptionPropertyKey, value);
	}

	private static readonly DependencyPropertyKey CaptionPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(Caption),
		typeof(string),
		typeof(BlacklistCover),
		new PropertyMetadata("Blacklisted")
	);

	public static readonly DependencyProperty CaptionProperty = CaptionPropertyKey.DependencyProperty;

	public Cursor RevealCursor {
		get => (Cursor)GetValue(RevealCursorProperty);
		private set => SetValue(RevealCursorPropertyKey, value);
	}

	private static readonly DependencyPropertyKey RevealCursorPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(RevealCursor),
		typeof(Cursor),
		typeof(BlacklistCover),
		new PropertyMetadata(Cursors.Arrow)
	);

	public static readonly DependencyProperty RevealCursorProperty = RevealCursorPropertyKey.DependencyProperty;

	private TagListsService? subscribedService;
	private bool eventsHooked;

	private static void OnAppearanceSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((BlacklistCover)d).Refresh();

	private void OnLoaded(object sender, RoutedEventArgs e) {
		if (ViewHelper.IsInDesignerMode || IoC.Container == null) {
			return;
		}

		HookEvents();
		Refresh();
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) => UnhookEvents();

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
		base.OnMouseLeftButtonDown(e);
		if (e.Handled || IsInsideButton(e.OriginalSource as DependencyObject)) {
			return;
		}
		if (!RevealOnClick || Post == null || (!ShowOverlay && !IsBlurActive)) {
			return;
		}

		TagListsService.Get(ModuleType).Reveal(Post.ID);
		e.Handled = true;
	}

	private void ExemptButton_Click(object sender, RoutedEventArgs e) {
		e.Handled = true;
		if (Post is not { ID: > 0 } post || IoC.Container == null) {
			return;
		}

		if (ExemptPostsService.Get(ModuleType).Exempt(post)) {
			ViewModels.E621MainViewModel? mainVm = ResolveMainViewModel();
			mainVm?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_ExemptedSingleToast, post.ID));
		}
	}

	private ViewModels.E621MainViewModel? ResolveMainViewModel() {
		for (DependencyObject? current = this; current != null; current = ViewHelper.GetParent(current)) {
			if (current is FrameworkElement { DataContext: ViewModels.E621MainViewModel mainVm }) {
				return mainVm;
			}
			if (current is FrameworkElement { DataContext: Views.PostDetailViewModel detailVm }) {
				return detailVm.ParentViewModel?.TabItem.ParentViewModel;
			}
		}
		return null;
	}

	private static bool IsInsideButton(DependencyObject? source) {
		for (DependencyObject? current = source; current != null; current = ViewHelper.GetParent(current)) {
			if (current is ButtonBase) {
				return true;
			}
		}
		return false;
	}

	private void HookEvents() {
		if (eventsHooked || IoC.Container == null) {
			return;
		}

		eventsHooked = true;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		SubscribeService();
	}

	private void UnhookEvents() {
		if (!eventsHooked) {
			return;
		}

		eventsHooked = false;
		if (IoC.Container != null) {
			IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		}
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		subscribedService?.Changed -= OnTagListsChanged;
		subscribedService = null;
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => Refresh();

	private void SubscribeService() {
		if (!eventsHooked) {
			return;
		}
		TagListsService service = TagListsService.Get(ModuleType);
		if (ReferenceEquals(subscribedService, service)) {
			return;
		}

		subscribedService?.Changed -= OnTagListsChanged;

		subscribedService = service;
		subscribedService.Changed += OnTagListsChanged;
	}

	private void OnTagListsChanged(object? sender, EventArgs e) => Refresh();

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) => Refresh();

	private void Refresh() {
		if (ViewHelper.IsInDesignerMode || IoC.Container == null) {
			return;
		}

		if (eventsHooked) {
			SubscribeService();
		}
		if (Post == null) {
			ShowOverlay = false;
			ShowBlurCaption = false;
			IsBlurActive = false;
			IsCovered = false;
			Hint = string.Empty;
			Visibility = Visibility.Collapsed;
			IsHitTestVisible = false;
			return;
		}

		TagListsService service = TagListsService.Get(ModuleType);
		PostTagAppearance appearance = service.Evaluate(Post);
		BlacklistDisplayMode mode = AppSettingsService.Instance.Model.BlacklistDisplayMode;
		bool revealed = RevealOnClick && service.IsRevealed(Post.ID);
		bool covered = appearance.IsBlacklisted && !revealed;
		string hint = appearance.Hint;
		LocalizationService loc = LocalizationService.Instance;
		string caption = hint.Length > 0
			? loc.Format(LocKeys.E621_Blacklist_CaptionWithHint, hint)
			: loc.GetString(LocKeys.E621_Blacklist_Title);
		bool overlay = covered && mode != BlacklistDisplayMode.Blur;
		bool blur = covered && mode == BlacklistDisplayMode.Blur;
		Visibility visibility = covered ? Visibility.Visible : Visibility.Collapsed;
		bool hitTest = covered && RevealOnClick;
		Cursor cursor = hitTest ? Cursors.Hand : Cursors.Arrow;

		if (ShowOverlay == overlay
			&& ShowBlurCaption == blur
			&& IsBlurActive == blur
			&& IsCovered == covered
			&& Hint == hint
			&& Caption == caption
			&& Visibility == visibility
			&& IsHitTestVisible == hitTest
			&& RevealCursor == cursor) {
			return;
		}

		Hint = hint;
		Caption = caption;
		RevealCursor = cursor;
		ShowOverlay = overlay;
		ShowBlurCaption = blur;
		IsBlurActive = blur;
		IsCovered = covered;
		Visibility = visibility;
		IsHitTestVisible = hitTest;
	}
}
