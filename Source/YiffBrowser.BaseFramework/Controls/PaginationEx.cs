﻿using HandyControl.Controls;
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

public class PaginationEx : Pagination {

	public bool AllowOpenInNewTab {
		get => (bool)GetValue(AllowOpenInNewTabProperty);
		set => SetValue(AllowOpenInNewTabProperty, value);
	}

	public static readonly DependencyProperty AllowOpenInNewTabProperty = DependencyProperty.Register(
		nameof(AllowOpenInNewTab),
		typeof(bool),
		typeof(PaginationEx),
		new PropertyMetadata(true)
	);

	/// <summary>
	/// Raised when the user requests opening a specific page in a new tab via right-click context menu
	/// or middle-click on any page button. Arguments: (pageNumber, activateTab).
	/// </summary>
	public event Action<int, bool>? OpenPageInNewTabRequested;

	static PaginationEx() => DefaultStyleKeyProperty.OverrideMetadata(typeof(PaginationEx), new FrameworkPropertyMetadata(typeof(PaginationEx)));

	public PaginationEx() {
		PreviewMouseDown += PaginationEx_PreviewMouseDown;
		PreviewMouseUp += PaginationEx_PreviewMouseUp;
		PreviewMouseRightButtonUp += PaginationEx_PreviewMouseRightButtonUp;
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (GetTemplateChild("PART_ButtonLeft") is Button button_left) {
			IconElement.SetGeometry(button_left, null);
			button_left.Content = new IconView { Icon = IconNameEnum.ChevronLeft_Regular, FontSize = 16.0 };
			button_left.Padding = new Thickness(0);
		}

		if (GetTemplateChild("PART_ButtonRight") is Button button_right) {
			IconElement.SetGeometry(button_right, null);
			button_right.Content = new IconView { Icon = IconNameEnum.ChevronRight_Regular, FontSize = 16.0 };
			button_right.Padding = new Thickness(0);
		}

		if (GetTemplateChild("PART_Jump") is NumericUpDown numericUpDown) {
			numericUpDown.MinWidth = 60;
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
		if (!TryResolvePageButton(e.OriginalSource as DependencyObject, out int page, out ButtonBase? button) || button == null) {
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
		if (button == null || !button.IsEnabled) {
			return false;
		}

		if (button.Name == "PART_ButtonLeft") {
			if (PageIndex > 1) {
				page = PageIndex - 1;
				return true;
			}
			return false;
		}

		if (button.Name == "PART_ButtonRight") {
			if (PageIndex < MaxPageCount) {
				page = PageIndex + 1;
				return true;
			}
			return false;
		}

		if (button.Content != null && int.TryParse(button.Content.ToString(), out int parsed) && parsed >= 1 && parsed <= MaxPageCount) {
			page = parsed;
			return true;
		}

		return false;
	}

	private static ButtonBase? FindAncestorButton(DependencyObject? start) {
		DependencyObject? current = start;
		while (current != null) {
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
