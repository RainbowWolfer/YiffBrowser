using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

[TemplatePart(Name = PartBlocksHost, Type = typeof(StackPanel))]
[TemplatePart(Name = PartRawTextBox, Type = typeof(TextBoxExtend))]
[TemplatePart(Name = PartEmptyText, Type = typeof(TextBlock))]
public class DTextView : Control {
	private const string PartBlocksHost = "PART_BlocksHost";
	private const string PartRawTextBox = "PART_RawTextBox";
	private const string PartEmptyText = "PART_EmptyText";

	static DTextView() => DefaultStyleKeyProperty.OverrideMetadata(
		typeof(DTextView),
		new FrameworkPropertyMetadata(typeof(DTextView)));

	private StackPanel? blocksHost;
	private TextBoxExtend? rawTextBox;
	private TextBlock? emptyText;
	private SubscriptionToken? themeToken;
	private bool suppressRawReset;
	private readonly List<DTextFlowViewer> activeFlowViewers = [];

	public event EventHandler<DTextLinkTarget>? LinkNavigated;

	public string? DText {
		get => (string?)GetValue(DTextProperty);
		set => SetValue(DTextProperty, value);
	}

	public static readonly DependencyProperty DTextProperty = DependencyProperty.Register(
		nameof(DText),
		typeof(string),
		typeof(DTextView),
		new PropertyMetadata(null, OnDTextChanged));

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(DTextView),
		new PropertyMetadata(ModuleType.E621, OnRenderSourceChanged));

	public bool IsRawMode {
		get => (bool)GetValue(IsRawModeProperty);
		set => SetValue(IsRawModeProperty, value);
	}

	public static readonly DependencyProperty IsRawModeProperty = DependencyProperty.Register(
		nameof(IsRawMode),
		typeof(bool),
		typeof(DTextView),
		new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnRenderSourceChanged));

	public bool ResetRawOnTextChange {
		get => (bool)GetValue(ResetRawOnTextChangeProperty);
		set => SetValue(ResetRawOnTextChangeProperty, value);
	}

	public static readonly DependencyProperty ResetRawOnTextChangeProperty = DependencyProperty.Register(
		nameof(ResetRawOnTextChange),
		typeof(bool),
		typeof(DTextView),
		new PropertyMetadata(true));

	public bool ShowRawToggle {
		get => (bool)GetValue(ShowRawToggleProperty);
		set => SetValue(ShowRawToggleProperty, value);
	}

	public static readonly DependencyProperty ShowRawToggleProperty = DependencyProperty.Register(
		nameof(ShowRawToggle),
		typeof(bool),
		typeof(DTextView),
		new PropertyMetadata(false));

	public string? EmptyPlaceholder {
		get => (string?)GetValue(EmptyPlaceholderProperty);
		set => SetValue(EmptyPlaceholderProperty, value);
	}

	public static readonly DependencyProperty EmptyPlaceholderProperty = DependencyProperty.Register(
		nameof(EmptyPlaceholder),
		typeof(string),
		typeof(DTextView),
		new PropertyMetadata(null, OnRenderSourceChanged));

	public bool HasText {
		get => (bool)GetValue(HasTextProperty);
		private set => SetValue(HasTextPropertyKey, value);
	}

	private static readonly DependencyPropertyKey HasTextPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(HasText),
		typeof(bool),
		typeof(DTextView),
		new PropertyMetadata(false));

	public static readonly DependencyProperty HasTextProperty = HasTextPropertyKey.DependencyProperty;

	internal E621MainViewModel? MainViewModel { get; set; }

	public DTextView() {
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
		ContextMenuOpening += OnContextMenuOpeningHandler;
	}

	private static void OnDTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is DTextView view) {
			view.HasText = !string.IsNullOrWhiteSpace(view.DText);
			if (view.ResetRawOnTextChange && !view.suppressRawReset && !Equals(e.OldValue, e.NewValue) && view.IsRawMode) {
				view.suppressRawReset = true;
				try {
					view.IsRawMode = false;
				} finally {
					view.suppressRawReset = false;
				}
			}
			view.RebuildContent();
		}
	}

	private static void OnRenderSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is DTextView view) {
			view.RebuildContent();
		}
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		if (themeToken == null && IoC.Container != null) {
			themeToken = IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Subscribe(_ => RebuildContent());
		}
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (blocksHost != null && blocksHost.Children.Count == 0 && !string.IsNullOrWhiteSpace(DText) && !IsRawMode) {
			RebuildContent();
		}
	}

	private void OnUnloaded(object sender, RoutedEventArgs e) {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (themeToken != null && IoC.Container != null) {
			IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Unsubscribe(themeToken);
			themeToken = null;
		}
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => RebuildContent();

	public override void OnApplyTemplate() {
		if (rawTextBox != null) {
			rawTextBox.PreviewMouseWheel -= OnRawTextBoxPreviewMouseWheel;
		}
		base.OnApplyTemplate();
		blocksHost = GetTemplateChild(PartBlocksHost) as StackPanel;
		rawTextBox = GetTemplateChild(PartRawTextBox) as TextBoxExtend;
		emptyText = GetTemplateChild(PartEmptyText) as TextBlock;

		if (rawTextBox != null) {
			InputMethod.SetIsInputMethodEnabled(rawTextBox, false);
			rawTextBox.PreviewMouseWheel += OnRawTextBoxPreviewMouseWheel;
		}

		RebuildContent();
	}

	private void OnRawTextBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		e.Handled = true;
		if (ViewHelper.GetParent(this) is UIElement parent) {
			MouseWheelEventArgs forwarded = new(e.MouseDevice, e.Timestamp, e.Delta) {
				RoutedEvent = MouseWheelEvent,
				Source = this,
			};
			parent.RaiseEvent(forwarded);
		}
	}

	private void RebuildContent() {
		activeFlowViewers.Clear();
		if (blocksHost == null || rawTextBox == null || emptyText == null) {
			return;
		}

		string raw = DText ?? string.Empty;
		if (string.IsNullOrWhiteSpace(raw)) {
			blocksHost.Children.Clear();
			blocksHost.Visibility = Visibility.Collapsed;
			rawTextBox.Visibility = Visibility.Collapsed;
			if (!string.IsNullOrWhiteSpace(EmptyPlaceholder)) {
				emptyText.Text = EmptyPlaceholder;
				emptyText.Visibility = Visibility.Visible;
			} else {
				emptyText.Visibility = Visibility.Collapsed;
			}
			return;
		}

		emptyText.Visibility = Visibility.Collapsed;

		if (IsRawMode) {
			blocksHost.Children.Clear();
			blocksHost.Visibility = Visibility.Collapsed;
			rawTextBox.Text = raw;
			rawTextBox.Visibility = Visibility.Visible;
			return;
		}

		rawTextBox.Visibility = Visibility.Collapsed;
		blocksHost.Visibility = Visibility.Visible;
		blocksHost.Children.Clear();

		DTextDocument document = DTextParser.Parse(raw);
		PopulateBlocks(blocksHost, document.Blocks, isRoot: true);
	}

	private void PopulateBlocks(StackPanel container, IReadOnlyList<DTextBlock> blocks, bool isRoot) {
		List<DTextBlock> pendingFlow = [];

		void FlushFlow() {
			if (pendingFlow.Count == 0) {
				return;
			}
			DTextFlowViewer viewer = CreateFlowViewer(pendingFlow);
			activeFlowViewers.Add(viewer);
			if (container.Children.Count > 0) {
				viewer.Margin = new Thickness(0, 4, 0, 0);
			}
			container.Children.Add(viewer);
			pendingFlow.Clear();
		}

		foreach (DTextBlock block in blocks) {
			switch (block) {
				case DTextSectionBlock sectionBlock:
					FlushFlow();
					FrameworkElement sectionEl = CreateSectionElement(sectionBlock);
					if (container.Children.Count > 0) {
						sectionEl.Margin = new Thickness(0, 6, 0, 0);
					}
					container.Children.Add(sectionEl);
					break;
				case DTextCodeBlock codeBlock:
					FlushFlow();
					FrameworkElement codeEl = CreateCodeBlockElement(codeBlock);
					if (container.Children.Count > 0) {
						codeEl.Margin = new Thickness(0, 6, 0, 0);
					}
					container.Children.Add(codeEl);
					break;
				default:
					pendingFlow.Add(block);
					break;
			}
		}

		FlushFlow();

		if (isRoot && container.Children.Count == 0 && !string.IsNullOrWhiteSpace(EmptyPlaceholder) && emptyText != null) {
			emptyText.Text = EmptyPlaceholder;
			emptyText.Visibility = Visibility.Visible;
		}
	}

	private DTextFlowViewer CreateFlowViewer(IReadOnlyList<DTextBlock> flowBlocks) {
		DTextFlowViewer viewer = new() {
			ModuleType = ModuleType,
			MainViewModel = MainViewModel,
			OnLinkNavigated = target => LinkNavigated?.Invoke(this, target),
		};

		FlowDocument doc = new() {
			PagePadding = new Thickness(0),
			FontFamily = FontFamily,
			FontSize = SnapToEvenFontSize(FontSize, 10.0),
			FontWeight = FontWeight,
			TextAlignment = TextAlignment.Left,
		};
		doc.SetResourceReference(FlowDocument.ForegroundProperty, "PrimaryTextBrush");

		for (int i = 0; i < flowBlocks.Count; i++) {
			Block wpfBlock = BuildWpfBlock(flowBlocks[i], isFirst: i == 0, isLast: i == flowBlocks.Count - 1);
			doc.Blocks.Add(wpfBlock);
		}

		viewer.Document = doc;
		return viewer;
	}

	private Block BuildWpfBlock(DTextBlock block, bool isFirst, bool isLast) {
		Thickness verticalMargin = new(0, isFirst ? 0 : 5, 0, isLast ? 0 : 1);

		return block switch {
			DTextParagraphBlock p => BuildParagraph(p.Inlines, verticalMargin),
			DTextHeaderBlock h => BuildHeader(h, isFirst),
			DTextQuoteBlock q => BuildQuote(q, isFirst, isLast),
			DTextListBlock l => BuildList(l, verticalMargin),
			DTextTableBlock t => BuildTable(t, verticalMargin),
			DTextHorizontalRuleBlock => BuildHorizontalRule(verticalMargin),
			DTextCodeBlock c => BuildInlineFallbackCodeSection(c),
			DTextSectionBlock s => BuildQuote(new DTextQuoteBlock(s.Title, s.Children), isFirst, isLast),
			_ => new Paragraph { Margin = new Thickness(0) },
		};
	}

	private Paragraph BuildParagraph(IReadOnlyList<DTextInline> inlines, Thickness margin) {
		Paragraph p = new() {
			Margin = margin,
			LineStackingStrategy = LineStackingStrategy.MaxHeight,
		};
		AppendInlines(p.Inlines, inlines);
		return p;
	}

	public static double SnapToEvenFontSize(double size, double minEven = 10.0) {
		double snapped = Math.Round(size / 2.0, MidpointRounding.AwayFromZero) * 2.0;
		double minSnapped = Math.Ceiling(minEven / 2.0) * 2.0;
		return Math.Max(minSnapped, snapped);
	}

	private Paragraph BuildHeader(DTextHeaderBlock header, bool isFirst) {
		double targetSize = header.Level switch {
			1 => FontSize + 6.0,
			2 => FontSize + 4.0,
			3 => FontSize + 2.0,
			4 => FontSize,
			5 => FontSize,
			_ => FontSize - 2.0,
		};
		Paragraph p = new() {
			FontSize = SnapToEvenFontSize(targetSize, 12.0),
			FontWeight = header.Level <= 3 ? FontWeights.Bold : FontWeights.SemiBold,
			Margin = new Thickness(0, isFirst ? 0 : 8, 0, header.Level <= 2 ? 4 : 2),
		};
		if (header.Level <= 2) {
			p.BorderThickness = new Thickness(0, 0, 0, 1);
			p.Padding = new Thickness(0, 0, 0, 2);
			p.SetResourceReference(Block.BorderBrushProperty, "BorderBrush");
		}
		AppendInlines(p.Inlines, header.Inlines);
		return p;
	}

	private System.Windows.Documents.Section BuildQuote(DTextQuoteBlock quote, bool isFirst, bool isLast) {
		System.Windows.Documents.Section section = new() {
			BorderThickness = new Thickness(3, 0, 0, 0),
			Padding = new Thickness(10, 5, 8, 5),
			Margin = new Thickness(0, isFirst ? 2 : 6, 0, isLast ? 2 : 4),
		};
		section.SetResourceReference(Block.BorderBrushProperty, "PrimaryBrush");
		section.SetResourceReference(TextElement.BackgroundProperty, "SecondaryRegionBrush");

		if (!string.IsNullOrWhiteSpace(quote.Author)) {
			Paragraph authorPara = new() {
				Margin = new Thickness(0, 0, 0, 3),
				FontSize = SnapToEvenFontSize(FontSize * 0.88, 12.0),
				FontWeight = FontWeights.SemiBold,
			};
			Run authorRun = new(LocalizationService.Instance.Format(LocKeys.E621_DText_QuoteAuthorWrote, quote.Author));
			authorRun.SetResourceReference(TextElement.ForegroundProperty, "SecondaryTextBrush");
			authorPara.Inlines.Add(authorRun);
			section.Blocks.Add(authorPara);
		}

		for (int i = 0; i < quote.Children.Count; i++) {
			Block child = BuildWpfBlock(quote.Children[i], isFirst: i == 0, isLast: i == quote.Children.Count - 1);
			section.Blocks.Add(child);
		}

		if (section.Blocks.Count == 0) {
			section.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
		}
		return section;
	}

	private System.Windows.Documents.List BuildList(DTextListBlock listBlock, Thickness margin) {
		System.Windows.Documents.List rootList = new() {
			MarkerStyle = TextMarkerStyle.Disc,
			Margin = new Thickness(0, margin.Top, 0, margin.Bottom),
			Padding = new Thickness(18, 0, 0, 0),
		};

		Stack<(int Depth, System.Windows.Documents.List List, ListItem? LastItem)> stack = new();
		stack.Push((1, rootList, null));

		foreach (DTextListItem item in listBlock.Items) {
			int targetDepth = Math.Clamp(item.Depth, 1, 6);

			while (stack.Count > 1 && stack.Peek().Depth > targetDepth) {
				stack.Pop();
			}

			while (stack.Peek().Depth < targetDepth) {
				(int currDepth, System.Windows.Documents.List currList, ListItem? lastItem) = stack.Peek();
				if (lastItem == null) {
					lastItem = new ListItem();
					currList.ListItems.Add(lastItem);
				}
				int nextDepth = currDepth + 1;
				System.Windows.Documents.List subList = new() {
					MarkerStyle = (nextDepth % 3) switch {
						2 => TextMarkerStyle.Circle,
						0 => TextMarkerStyle.Square,
						_ => TextMarkerStyle.Disc,
					},
					Margin = new Thickness(0, 2, 0, 0),
					Padding = new Thickness(16, 0, 0, 0),
				};
				lastItem.Blocks.Add(subList);
				stack.Push((nextDepth, subList, null));
			}

			Paragraph itemPara = new() { Margin = new Thickness(0, 1, 0, 1) };
			AppendInlines(itemPara.Inlines, item.Inlines);
			ListItem li = new(itemPara);

			(int d, System.Windows.Documents.List activeList, _) = stack.Pop();
			activeList.ListItems.Add(li);
			stack.Push((d, activeList, li));
		}

		return rootList;
	}

	private Table BuildTable(DTextTableBlock tableBlock, Thickness margin) {
		Table table = new() {
			CellSpacing = 0,
			Margin = new Thickness(0, margin.Top + 2, 0, margin.Bottom + 2),
			BorderThickness = new Thickness(1, 1, 0, 0),
		};
		table.SetResourceReference(Table.BorderBrushProperty, "BorderBrush");

		int maxCols = 0;
		foreach (DTextTableRow row in tableBlock.Rows) {
			int spanSum = 0;
			foreach (DTextTableCell cell in row.Cells) {
				spanSum += Math.Max(1, cell.ColSpan);
			}
			if (spanSum > maxCols) {
				maxCols = spanSum;
			}
		}
		for (int c = 0; c < maxCols; c++) {
			table.Columns.Add(new TableColumn());
		}

		TableRowGroup rowGroup = new();
		foreach (DTextTableRow row in tableBlock.Rows) {
			TableRow wpfRow = new();
			if (row.IsHeader) {
				wpfRow.SetResourceReference(TextElement.BackgroundProperty, "SecondaryRegionBrush");
				wpfRow.FontWeight = FontWeights.SemiBold;
			}
			foreach (DTextTableCell cell in row.Cells) {
				Paragraph cellPara = new() {
					Margin = new Thickness(0),
					TextAlignment = cell.Alignment,
				};
				AppendInlines(cellPara.Inlines, cell.Inlines);
				TableCell wpfCell = new(cellPara) {
					ColumnSpan = Math.Max(1, cell.ColSpan),
					Padding = new Thickness(7, 4, 7, 4),
					BorderThickness = new Thickness(0, 0, 1, 1),
				};
				wpfCell.SetResourceReference(TableCell.BorderBrushProperty, "BorderBrush");
				if (cell.IsHeader && !row.IsHeader) {
					wpfCell.SetResourceReference(TextElement.BackgroundProperty, "SecondaryRegionBrush");
					wpfCell.FontWeight = FontWeights.SemiBold;
				}
				wpfRow.Cells.Add(wpfCell);
			}
			rowGroup.Rows.Add(wpfRow);
		}
		table.RowGroups.Add(rowGroup);
		return table;
	}

	private static BlockUIContainer BuildHorizontalRule(Thickness margin) {
		Border hr = new() {
			Height = 1,
			Margin = new Thickness(0, 4, 0, 4),
			Opacity = 0.7,
		};
		hr.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
		return new BlockUIContainer(hr) {
			Margin = new Thickness(0, margin.Top, 0, margin.Bottom),
		};
	}

	private System.Windows.Documents.Section BuildInlineFallbackCodeSection(DTextCodeBlock codeBlock) {
		System.Windows.Documents.Section section = new() {
			Padding = new Thickness(8, 5, 8, 5),
			BorderThickness = new Thickness(1),
			Margin = new Thickness(0, 4, 0, 4),
		};
		section.SetResourceReference(Block.BorderBrushProperty, "BorderBrush");
		section.SetResourceReference(TextElement.BackgroundProperty, "SecondaryRegionBrush");
		Paragraph p = new(new Run(codeBlock.Code)) {
			Margin = new Thickness(0),
			FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, Microsoft YaHei UI, Segoe UI"),
			FontSize = SnapToEvenFontSize(FontSize * 0.88, 12.0),
		};
		section.Blocks.Add(p);
		return section;
	}

	private void AppendInlines(InlineCollection target, IReadOnlyList<DTextInline> inlines, bool insideHyperlink = false) {
		foreach (DTextInline inline in inlines) {
			switch (inline) {
				case DTextTextInline text:
					target.Add(new Run(text.Text));
					break;
				case DTextLineBreakInline:
					target.Add(new LineBreak());
					break;
				case DTextCodeInline code: {
					Span codeSpan = new(new Run($" {code.Code} ")) {
						FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, Microsoft YaHei UI, Segoe UI"),
						FontSize = SnapToEvenFontSize(FontSize * 0.88, 12.0),
					};
					codeSpan.SetResourceReference(TextElement.BackgroundProperty, "SecondaryRegionBrush");
					target.Add(codeSpan);
					break;
				}
				case DTextSpanInline spanNode: {
					Span span = new();
					switch (spanNode.Style) {
						case DTextStyleKind.Bold:
							span.FontWeight = FontWeights.Bold;
							break;
						case DTextStyleKind.Italic:
							span.FontStyle = FontStyles.Italic;
							break;
						case DTextStyleKind.Underline:
							span.TextDecorations = TextDecorations.Underline;
							break;
						case DTextStyleKind.Strikethrough:
							span.TextDecorations = TextDecorations.Strikethrough;
							break;
						case DTextStyleKind.Superscript:
							span.BaselineAlignment = BaselineAlignment.Superscript;
							span.FontSize = SnapToEvenFontSize(FontSize * 0.75, 10.0);
							break;
						case DTextStyleKind.Subscript:
							span.BaselineAlignment = BaselineAlignment.Subscript;
							span.FontSize = SnapToEvenFontSize(FontSize * 0.75, 10.0);
							break;
						case DTextStyleKind.TranslationNote:
							span.FontStyle = FontStyles.Italic;
							span.FontSize = SnapToEvenFontSize(FontSize * 0.86, 12.0);
							span.SetResourceReference(TextElement.ForegroundProperty, "SecondaryTextBrush");
							break;
					}
					AppendInlines(span.Inlines, spanNode.Children, insideHyperlink);
					target.Add(span);
					break;
				}
				case DTextColorInline colorNode: {
					Span span = new();
					if (TryResolveBrush(colorNode.Color) is { } colorBrush) {
						span.Foreground = colorBrush;
					}
					AppendInlines(span.Inlines, colorNode.Children, insideHyperlink);
					target.Add(span);
					break;
				}
				case DTextSpoilerInline spoilerNode: {
					bool isDark = IoC.GetService<IThemeManager>().IsDarkTheme();
					DTextSpoilerState state = new() {
						CustomTitle = spoilerNode.CustomTitle,
						HiddenBackground = new SolidColorBrush(isDark ? Color.FromRgb(46, 46, 52) : Color.FromRgb(64, 64, 70)),
						RevealedBackground = new SolidColorBrush(isDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0)),
						RevealedForeground = TryFindResource("PrimaryTextBrush") as Brush,
					};
					Span spoilerSpan = new() {
						Tag = state,
						Cursor = Cursors.Hand,
					};
					AppendInlines(spoilerSpan.Inlines, spoilerNode.Children, insideHyperlink);
					DTextFlowViewer.CaptureSpoilerStyles(spoilerSpan, state);
					target.Add(spoilerSpan);
					break;
				}
				case DTextLinkInline linkNode: {
					if (insideHyperlink) {
						// WPF forbids nesting Hyperlink inside Hyperlink (e.g. "https://...":https://... or "[url=...]@user[/url]").
						AppendInlines(target, linkNode.Children, insideHyperlink: true);
						break;
					}
					Hyperlink link = new() {
						Tag = linkNode.Target,
						Cursor = Cursors.Hand,
						ToolTip = linkNode.Target.GetToolTip(ModuleType),
						TextDecorations = linkNode.Target.Kind == DTextLinkKind.ExternalUrl ? TextDecorations.Underline : null,
					};
					link.SetResourceReference(TextElement.ForegroundProperty, "PrimaryBrush");
					link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
					link.MouseLeave += (_, _) => {
						if (linkNode.Target.Kind != DTextLinkKind.ExternalUrl) {
							link.TextDecorations = null;
						}
					};
					// Suppress default WPF RequestNavigate because DTextFlowViewer handles click vs drag & Ctrl/Middle click cleanly.
					link.RequestNavigate += (_, e) => e.Handled = true;
					AppendInlines(link.Inlines, linkNode.Children, insideHyperlink: true);
					target.Add(link);
					break;
				}
				case DTextThumbInline thumbNode: {
					if (insideHyperlink) {
						target.Add(new Run($"post #{thumbNode.PostId}"));
						break;
					}
					DTextThumbControl thumb = new() {
						PostId = thumbNode.PostId,
						ModuleType = ModuleType,
						MainViewModel = MainViewModel,
						OnLinkNavigated = linkTarget => LinkNavigated?.Invoke(this, linkTarget),
						Margin = new Thickness(2, 2, 4, 2),
					};
					InlineUIContainer container = new(thumb) {
						BaselineAlignment = BaselineAlignment.Bottom,
					};
					target.Add(container);
					break;
				}
			}
		}
	}

	private static Brush? TryResolveBrush(DTextColorSpec spec) {
		try {
			if (spec.Kind == DTextColorKind.TagCategory) {
				Color categoryColor = E621Tag.GetCategoryColor(spec.Category);
				SolidColorBrush brush = new(categoryColor);
				brush.Freeze();
				return brush;
			}

			if (!string.IsNullOrWhiteSpace(spec.RawValue) && ColorConverter.ConvertFromString(spec.RawValue) is Color c) {
				SolidColorBrush brush = new(c);
				brush.Freeze();
				return brush;
			}
		} catch {
		}
		return null;
	}

	private FrameworkElement CreateSectionElement(DTextSectionBlock sectionBlock) {
		Border card = new() {
			CornerRadius = new CornerRadius(6),
			BorderThickness = new Thickness(1),
			SnapsToDevicePixels = true,
		};
		card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
		card.SetResourceReference(Border.BackgroundProperty, "RegionBrush");

		StackPanel root = new();

		ToggleButton headerToggle = new() {
			IsChecked = sectionBlock.IsExpandedByDefault,
			IsTabStop = false,
			Cursor = Cursors.Hand,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left,
		};
		if (TryFindResource("DTextSectionToggleButtonStyle") is Style toggleStyle) {
			headerToggle.Style = toggleStyle;
		}
		headerToggle.Content = sectionBlock.Title;
		root.Children.Add(headerToggle);

		Border bodyBorder = new() {
			Padding = new Thickness(10, 6, 10, 8),
			BorderThickness = new Thickness(0, 1, 0, 0),
			Visibility = sectionBlock.IsExpandedByDefault ? Visibility.Visible : Visibility.Collapsed,
		};
		bodyBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

		StackPanel bodyPanel = new();
		bodyBorder.Child = bodyPanel;
		bool bodyBuilt = false;

		void EnsureBodyBuilt() {
			if (bodyBuilt) {
				return;
			}
			bodyBuilt = true;
			PopulateBlocks(bodyPanel, sectionBlock.Children, isRoot: false);
		}

		if (sectionBlock.IsExpandedByDefault) {
			EnsureBodyBuilt();
		}

		headerToggle.Checked += (_, _) => {
			EnsureBodyBuilt();
			bodyBorder.Visibility = Visibility.Visible;
		};
		headerToggle.Unchecked += (_, _) => {
			bodyBorder.Visibility = Visibility.Collapsed;
		};

		root.Children.Add(bodyBorder);
		card.Child = root;
		return card;
	}

	private FrameworkElement CreateCodeBlockElement(DTextCodeBlock codeBlock) {
		Border card = new() {
			CornerRadius = new CornerRadius(6),
			BorderThickness = new Thickness(1),
			Padding = new Thickness(10, 8, 10, 8),
			SnapsToDevicePixels = true,
		};
		card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
		card.SetResourceReference(Border.BackgroundProperty, "SecondaryRegionBrush");

		Grid grid = new();

		TextBoxExtend codeTextBox = new() {
			Text = codeBlock.Code,
			IsReadOnly = true,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			BorderThickness = new Thickness(0),
			Background = Brushes.Transparent,
			Padding = new Thickness(0, 0, 28, 0),
			FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, Microsoft YaHei UI, Segoe UI"),
			FontSize = SnapToEvenFontSize(FontSize * 0.88, 12.0),
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
		};
		codeTextBox.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
		InputMethod.SetIsInputMethodEnabled(codeTextBox, false);
		codeTextBox.PreviewMouseWheel += OnRawTextBoxPreviewMouseWheel;
		grid.Children.Add(codeTextBox);

		IconView copyIcon = new() {
			Icon = IconNameEnum.Copy_Regular,
		};
		copyIcon.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");

		Button copyButton = new() {
			Content = copyIcon,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0, -2, -2, 0),
			ToolTip = LocalizationService.Instance.GetString(LocKeys.E621_DText_CopyCode),
			IsTabStop = false,
			Cursor = Cursors.Hand,
		};
		if (TryFindResource("DTextCodeCopyButtonStyle") is Style copyStyle) {
			copyButton.Style = copyStyle;
		}

		DispatcherTimer? resetTimer = null;
		copyButton.Click += (_, _) => {
			codeBlock.Code.CopyToClipboard();
			(MainViewModel ?? DTextLinkNavigator.ResolveMainViewModel(this))?.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_DText_CopiedCodeToast));
			copyIcon.Icon = IconNameEnum.Checkmark_Regular;
			copyIcon.SetResourceReference(Control.ForegroundProperty, "SuccessBrush");
			resetTimer?.Stop();
			resetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
			resetTimer.Tick += (_, _) => {
				resetTimer?.Stop();
				copyIcon.Icon = IconNameEnum.Copy_Regular;
				copyIcon.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
			};
			resetTimer.Start();
		};
		grid.Children.Add(copyButton);

		card.Child = grid;
		return card;
	}

	private void OnContextMenuOpeningHandler(object sender, ContextMenuEventArgs e) {
		DTextLinkTarget? clickedLink = null;
		DependencyObject? source = e.OriginalSource as DependencyObject;
		foreach (DTextFlowViewer viewer in activeFlowViewers) {
			if (viewer.FindLinkTargetAt(source) is { } found) {
				clickedLink = found;
				break;
			}
		}

		ContextMenu = BuildContextMenu(clickedLink);
	}

	internal void OpenContextMenuAt(FrameworkElement anchor) {
		ContextMenu menu = BuildContextMenu(clickedLink: null);
		menu.PlacementTarget = anchor;
		menu.Placement = PlacementMode.Left;
		menu.IsOpen = true;
	}

	private ContextMenu BuildContextMenu(DTextLinkTarget? clickedLink) {
		ContextMenu menu = new();
		if (TryFindResource("ContextMenu.Custom") is Style menuStyle) {
			menu.Style = menuStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		if (clickedLink != null) {
			if (clickedLink.SupportsInAppTab) {
				MenuItem openNewTab = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInNewTab) };
				IconExtension.SetIcon(openNewTab, IconNameEnum.Open_Regular);
				openNewTab.Click += (_, _) => {
					if (DTextLinkNavigator.Navigate(clickedLink, ModuleType, this, MainViewModel, openInBackground: false)) {
						LinkNavigated?.Invoke(this, clickedLink);
					}
				};
				menu.Items.Add(openNewTab);

				MenuItem openBgTab = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInBackgroundTab) };
				IconExtension.SetIcon(openBgTab, IconNameEnum.TabAdd_Regular);
				openBgTab.Click += (_, _) => {
					if (DTextLinkNavigator.Navigate(clickedLink, ModuleType, this, MainViewModel, openInBackground: true)) {
						LinkNavigated?.Invoke(this, clickedLink);
					}
				};
				menu.Items.Add(openBgTab);
			}

			MenuItem openBrowser = new() { Header = loc.GetString(LocKeys.E621_DText_OpenExternalBrowser) };
			IconExtension.SetIcon(openBrowser, IconNameEnum.Globe_Regular);
			openBrowser.Click += (_, _) => clickedLink.ResolveWebUrl(ModuleType).OpenInBrowser();
			menu.Items.Add(openBrowser);

			MenuItem copyLink = new() { Header = loc.GetString(LocKeys.E621_DText_CopyLink) };
			IconExtension.SetIcon(copyLink, IconNameEnum.Link_Regular);
			copyLink.Click += (_, _) => {
				clickedLink.ResolveWebUrl(ModuleType).CopyToClipboard();
				(MainViewModel ?? DTextLinkNavigator.ResolveMainViewModel(this))?.ShowToast(loc.GetString(LocKeys.E621_DText_CopiedLinkToast));
			};
			menu.Items.Add(copyLink);
			menu.Items.Add(new Separator());
		}

		string? selectedText = GetActiveSelectedText();
		if (!string.IsNullOrEmpty(selectedText)) {
			MenuItem copySelection = new() { Header = loc.GetString(LocKeys.E621_DText_CopySelection) };
			IconExtension.SetIcon(copySelection, IconNameEnum.Copy_Regular);
			copySelection.Click += (_, _) => selectedText.CopyToClipboard();
			menu.Items.Add(copySelection);
		}

		if (!string.IsNullOrEmpty(DText)) {
			MenuItem copyAllRaw = new() { Header = loc.GetString(LocKeys.E621_DText_CopyAllRawText) };
			IconExtension.SetIcon(copyAllRaw, IconNameEnum.Copy_Regular);
			copyAllRaw.Click += (_, _) => {
				DText.CopyToClipboard();
				(MainViewModel ?? DTextLinkNavigator.ResolveMainViewModel(this))?.ShowToast(loc.GetString(LocKeys.E621_DText_CopiedRawTextToast));
			};
			menu.Items.Add(copyAllRaw);

			MenuItem toggleRaw = new() { Header = loc.GetString(IsRawMode ? LocKeys.E621_DText_ShowFormatted : LocKeys.E621_DText_ShowRawText) };
			IconExtension.SetIcon(toggleRaw, IconNameEnum.TextFont_Regular);
			toggleRaw.Click += (_, _) => IsRawMode = !IsRawMode;
			menu.Items.Add(toggleRaw);
		}

		return menu;
	}

	private string? GetActiveSelectedText() {
		if (IsRawMode && rawTextBox != null && !string.IsNullOrEmpty(rawTextBox.SelectedText)) {
			return rawTextBox.SelectedText;
		}
		foreach (DTextFlowViewer viewer in activeFlowViewers) {
			if (viewer.Selection != null && !viewer.Selection.IsEmpty) {
				return viewer.Selection.Text;
			}
		}
		return null;
	}
}
