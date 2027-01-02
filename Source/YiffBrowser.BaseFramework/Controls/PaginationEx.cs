using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Self-owned paginator control supporting numbered page buttons, ellipsis gaps, optional jump box,
/// right-click/middle-click open-in-new-tab, and PageUpdated routed event.
/// </summary>
[TemplatePart(Name = ElementButtonLeft, Type = typeof(Button))]
[TemplatePart(Name = ElementButtonRight, Type = typeof(Button))]
[TemplatePart(Name = ElementPanelMain, Type = typeof(Panel))]
[TemplatePart(Name = ElementJump, Type = typeof(NumericUpDown))]
[TemplatePart(Name = ElementJumpButton, Type = typeof(Button))]
public class PaginationEx : Control {
	private const string ElementButtonLeft = "PART_ButtonLeft";
	private const string ElementButtonRight = "PART_ButtonRight";
	private const string ElementPanelMain = "PART_PanelMain";
	private const string ElementJump = "PART_Jump";
	private const string ElementJumpButton = "PART_JumpButton";

	private Button? buttonLeft;
	private Button? buttonRight;
	private Panel? panelMain;
	private NumericUpDown? jumpInput;
	private Button? jumpButton;

	static PaginationEx() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(PaginationEx),
			new FrameworkPropertyMetadata(typeof(PaginationEx)));
	}

	public PaginationEx() {
		PreviewMouseDown += PaginationEx_PreviewMouseDown;
		PreviewMouseUp += PaginationEx_PreviewMouseUp;
		PreviewMouseRightButtonUp += PaginationEx_PreviewMouseRightButtonUp;
	}

	public static readonly RoutedEvent PageUpdatedEvent = EventManager.RegisterRoutedEvent(
		nameof(PageUpdated),
		RoutingStrategy.Bubble,
		typeof(EventHandler<ValueEventArgs<int>>),
		typeof(PaginationEx));

	public event EventHandler<ValueEventArgs<int>> PageUpdated {
		add => AddHandler(PageUpdatedEvent, value);
		remove => RemoveHandler(PageUpdatedEvent, value);
	}

	public static readonly DependencyProperty MaxPageCountProperty = DependencyProperty.Register(
		nameof(MaxPageCount),
		typeof(int),
		typeof(PaginationEx),
		new FrameworkPropertyMetadata(1, OnPaginationPropertyChanged, CoerceMinOne));

	public int MaxPageCount {
		get => (int)GetValue(MaxPageCountProperty);
		set => SetValue(MaxPageCountProperty, value);
	}

	public static readonly DependencyProperty PageIndexProperty = DependencyProperty.Register(
		nameof(PageIndex),
		typeof(int),
		typeof(PaginationEx),
		new FrameworkPropertyMetadata(
			1,
			FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			OnPaginationPropertyChanged,
			CoerceMinOne));

	public int PageIndex {
		get => (int)GetValue(PageIndexProperty);
		set => SetValue(PageIndexProperty, value);
	}

	public static readonly DependencyProperty MaxPageIntervalProperty = DependencyProperty.Register(
		nameof(MaxPageInterval),
		typeof(int),
		typeof(PaginationEx),
		new PropertyMetadata(2, OnPaginationPropertyChanged));

	public int MaxPageInterval {
		get => (int)GetValue(MaxPageIntervalProperty);
		set => SetValue(MaxPageIntervalProperty, value);
	}

	public static readonly DependencyProperty IsJumpEnabledProperty = DependencyProperty.Register(
		nameof(IsJumpEnabled),
		typeof(bool),
		typeof(PaginationEx),
		new PropertyMetadata(false));

	public bool IsJumpEnabled {
		get => (bool)GetValue(IsJumpEnabledProperty);
		set => SetValue(IsJumpEnabledProperty, value);
	}

	public static readonly DependencyProperty AllowOpenInNewTabProperty = DependencyProperty.Register(
		nameof(AllowOpenInNewTab),
		typeof(bool),
		typeof(PaginationEx),
		new PropertyMetadata(true));

	public bool AllowOpenInNewTab {
		get => (bool)GetValue(AllowOpenInNewTabProperty);
		set => SetValue(AllowOpenInNewTabProperty, value);
	}

	public static readonly DependencyProperty PaginationButtonStyleProperty = DependencyProperty.Register(
		nameof(PaginationButtonStyle),
		typeof(Style),
		typeof(PaginationEx),
		new PropertyMetadata(null, OnPaginationPropertyChanged));

	public Style? PaginationButtonStyle {
		get => (Style?)GetValue(PaginationButtonStyleProperty);
		set => SetValue(PaginationButtonStyleProperty, value);
	}

	/// <summary>
	/// Raised when the user requests opening a specific page in a new tab via right-click context menu
	/// or middle-click on any page button. Arguments: (pageNumber, activateTab).
	/// </summary>
	public event Action<int, bool>? OpenPageInNewTabRequested;

	private static object CoerceMinOne(DependencyObject d, object baseValue) {
		int value = baseValue is int i ? i : 1;
		return Math.Max(1, value);
	}

	private static void OnPaginationPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PaginationEx paginator) {
			paginator.RebuildPageButtons();
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (buttonLeft is not null) {
			buttonLeft.Click -= ButtonLeft_Click;
		}
		if (buttonRight is not null) {
			buttonRight.Click -= ButtonRight_Click;
		}
		if (jumpButton is not null) {
			jumpButton.Click -= JumpButton_Click;
		}
		if (jumpInput is not null) {
			jumpInput.PreviewKeyDown -= JumpInput_PreviewKeyDown;
		}

		buttonLeft = GetTemplateChild(ElementButtonLeft) as Button;
		buttonRight = GetTemplateChild(ElementButtonRight) as Button;
		panelMain = GetTemplateChild(ElementPanelMain) as Panel;
		jumpInput = GetTemplateChild(ElementJump) as NumericUpDown;
		jumpButton = GetTemplateChild(ElementJumpButton) as Button;

		if (buttonLeft is not null) {
			buttonLeft.Click += ButtonLeft_Click;
		}
		if (buttonRight is not null) {
			buttonRight.Click += ButtonRight_Click;
		}
		if (jumpButton is not null) {
			jumpButton.Click += JumpButton_Click;
		}
		if (jumpInput is not null) {
			jumpInput.MinWidth = 60;
			jumpInput.PreviewKeyDown += JumpInput_PreviewKeyDown;
		}

		RebuildPageButtons();
	}

	private void ButtonLeft_Click(object sender, RoutedEventArgs e) {
		if (PageIndex > 1) {
			SelectPage(PageIndex - 1);
		}
	}

	private void ButtonRight_Click(object sender, RoutedEventArgs e) {
		int effectiveMax = Math.Max(MaxPageCount, 1);
		if (PageIndex < effectiveMax) {
			SelectPage(PageIndex + 1);
		}
	}

	private void JumpButton_Click(object sender, RoutedEventArgs e) => CommitJump();

	private void JumpInput_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Enter) {
			CommitJump();
			e.Handled = true;
		}
	}

	private void CommitJump() {
		if (jumpInput is null) {
			return;
		}
		int target = Math.Clamp((int)Math.Round(jumpInput.Value), 1, Math.Max(1, MaxPageCount));
		SelectPage(target);
	}

	public void SelectPage(int page) {
		int clamped = Math.Clamp(page, 1, Math.Max(1, MaxPageCount));
		SetCurrentValue(PageIndexProperty, clamped);
		RaiseEvent(new ValueEventArgs<int>(PageUpdatedEvent, this, clamped));
	}

	internal static IReadOnlyList<int?> BuildVisiblePages(int currentPage, int maxPage, int interval) {
		int safeMax = Math.Max(1, maxPage);
		int safeCurrent = Math.Clamp(currentPage, 1, safeMax);
		int safeInterval = Math.Max(1, interval);

		if (safeMax <= safeInterval * 2 + 3) {
			List<int?> all = new(safeMax);
			for (int i = 1; i <= safeMax; i++) {
				all.Add(i);
			}
			return all;
		}

		List<int?> result = [1];
		int start = Math.Max(2, safeCurrent - safeInterval);
		int end = Math.Min(safeMax - 1, safeCurrent + safeInterval);

		if (start > 2) {
			result.Add(null);
		}
		for (int i = start; i <= end; i++) {
			result.Add(i);
		}
		if (end < safeMax - 1) {
			result.Add(null);
		}
		result.Add(safeMax);
		return result;
	}

	private void RebuildPageButtons() {
		int effectiveMax = Math.Max(1, MaxPageCount);
		int effectiveCurrent = Math.Clamp(PageIndex, 1, effectiveMax);

		if (buttonLeft is not null) {
			buttonLeft.IsEnabled = effectiveCurrent > 1;
		}
		if (buttonRight is not null) {
			buttonRight.IsEnabled = effectiveCurrent < effectiveMax;
		}
		if (jumpInput is not null) {
			jumpInput.Maximum = effectiveMax;
			jumpInput.Value = effectiveCurrent;
		}

		if (panelMain is null) {
			return;
		}

		panelMain.Children.Clear();
		IReadOnlyList<int?> tokens = BuildVisiblePages(effectiveCurrent, effectiveMax, MaxPageInterval);
		foreach (int? token in tokens) {
			if (token is int pageNum) {
				RadioButton pageButton = new() {
					Content = pageNum.ToString(),
					Tag = pageNum,
					GroupName = $"Pagination_{GetHashCode()}",
					IsChecked = pageNum == effectiveCurrent,
				};
				if (PaginationButtonStyle is not null) {
					pageButton.Style = PaginationButtonStyle;
				}
				pageButton.Click += (_, _) => {
					if (pageNum != PageIndex) {
						SelectPage(pageNum);
					}
				};
				panelMain.Children.Add(pageButton);
			} else {
				Border ellipsis = new() {
					Margin = new Thickness(-1, 0, 0, 0),
					Padding = new Thickness(8, 0, 8, 0),
					BorderThickness = new Thickness(1),
					MinWidth = 28,
					Height = 28,
					IsHitTestVisible = false,
					Child = new TextBlock {
						Text = "…",
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center,
						FontWeight = FontWeights.SemiBold,
						FontSize = 12,
					},
				};
				ellipsis.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
				ellipsis.SetResourceReference(Border.BackgroundProperty, "SecondaryRegionBrush");
				ellipsis.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
				panelMain.Children.Add(ellipsis);
			}
		}
	}

	private void PaginationEx_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (!AllowOpenInNewTab) {
			return;
		}
		if (e.ChangedButton == MouseButton.Middle && TryResolvePageButton(e.OriginalSource as DependencyObject, out _, out _)) {
			e.Handled = true;
		}
	}

	private void PaginationEx_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (!AllowOpenInNewTab) {
			return;
		}
		if (e.ChangedButton == MouseButton.Middle && TryResolvePageButton(e.OriginalSource as DependencyObject, out int page, out _)) {
			e.Handled = true;
			OpenPageInNewTabRequested?.Invoke(page, false);
		}
	}

	private void PaginationEx_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (!AllowOpenInNewTab) {
			return;
		}
		if (!TryResolvePageButton(e.OriginalSource as DependencyObject, out int page, out ButtonBase? button) || button is null) {
			return;
		}

		e.Handled = true;

		ContextMenu menu = new();
		if (Application.Current?.TryFindResource("ContextMenu.Custom") is Style customStyle) {
			menu.Style = customStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		MenuItem openForeground = new() {
			Header = loc.Format(LocKeys.E621_Posts_OpenPageInNewTab, page),
		};
		IconExtension.SetIcon(openForeground, IconNameEnum.Open_Regular);
		openForeground.Click += (_, _) => OpenPageInNewTabRequested?.Invoke(page, true);

		MenuItem openBackground = new() {
			Header = loc.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, page),
		};
		IconExtension.SetIcon(openBackground, IconNameEnum.TabAdd_Regular);
		openBackground.Click += (_, _) => OpenPageInNewTabRequested?.Invoke(page, false);

		menu.Items.Add(openForeground);
		menu.Items.Add(openBackground);
		menu.Placement = PlacementMode.MousePoint;
		menu.IsOpen = true;
	}

	private bool TryResolvePageButton(DependencyObject? source, out int page, out ButtonBase? button) {
		page = 0;
		button = FindAncestorButton(source);
		if (button is null || !button.IsEnabled) {
			return false;
		}

		if (button.Name == ElementButtonLeft) {
			if (PageIndex > 1) {
				page = PageIndex - 1;
				return true;
			}
			return false;
		}

		if (button.Name == ElementButtonRight) {
			if (PageIndex < MaxPageCount) {
				page = PageIndex + 1;
				return true;
			}
			return false;
		}

		if (button.Tag is int taggedPage && taggedPage >= 1 && taggedPage <= MaxPageCount) {
			page = taggedPage;
			return true;
		}

		if (button.Content is not null && int.TryParse(button.Content.ToString(), out int parsed) && parsed >= 1 && parsed <= MaxPageCount) {
			page = parsed;
			return true;
		}

		return false;
	}

	private static ButtonBase? FindAncestorButton(DependencyObject? start) {
		DependencyObject? current = start;
		while (current is not null) {
			if (current is ButtonBase b) {
				return b;
			}
			current = current is Visual or System.Windows.Media.Media3D.Visual3D
				? VisualTreeHelper.GetParent(current)
				: LogicalTreeHelper.GetParent(current);
		}
		return null;
	}
}
