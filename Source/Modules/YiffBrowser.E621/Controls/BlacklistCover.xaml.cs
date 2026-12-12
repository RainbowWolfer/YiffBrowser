using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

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

	/// <summary>
	/// Live <c>BlurEffect</c> is only cheap on a single detail image. Grid cards, slide thumbs,
	/// and the relations graph leave this false and use the opaque overlay instead.
	/// </summary>
	public bool UseLiveBlur {
		get => (bool)GetValue(UseLiveBlurProperty);
		set => SetValue(UseLiveBlurProperty, value);
	}

	public static readonly DependencyProperty UseLiveBlurProperty = DependencyProperty.Register(
		nameof(UseLiveBlur),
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
		if (ViewHelper.IsInDesignerMode) {
			return;
		}

		HookEvents();
		Refresh();
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) => UnhookEvents();

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
		base.OnMouseLeftButtonDown(e);
		if (!RevealOnClick || Post == null || (!ShowOverlay && !IsBlurActive)) {
			return;
		}

		TagListsService.Get(ModuleType).Reveal(Post.ID);
		e.Handled = true;
	}

	private void HookEvents() {
		if (eventsHooked) {
			return;
		}

		eventsHooked = true;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);
		SubscribeService();
	}

	private void UnhookEvents() {
		if (!eventsHooked) {
			return;
		}

		eventsHooked = false;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);
		subscribedService?.Changed -= OnTagListsChanged;
		subscribedService = null;
	}

	private void SubscribeService() {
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
		if (ViewHelper.IsInDesignerMode) {
			return;
		}

		SubscribeService();
		if (Post == null) {
			ShowOverlay = false;
			ShowBlurCaption = false;
			IsBlurActive = false;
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
		string caption = hint.Length > 0 ? $"Blacklisted · {hint}" : "Blacklisted";
		bool liveBlur = UseLiveBlur && mode == BlacklistDisplayMode.Blur;
		bool overlay = covered && !liveBlur;
		bool blur = covered && liveBlur;
		Visibility visibility = covered ? Visibility.Visible : Visibility.Collapsed;
		bool hitTest = covered && RevealOnClick;
		Cursor cursor = hitTest ? Cursors.Hand : Cursors.Arrow;

		if (ShowOverlay == overlay
			&& ShowBlurCaption == blur
			&& IsBlurActive == blur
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
		Visibility = visibility;
		IsHitTestVisible = hitTest;
	}
}
