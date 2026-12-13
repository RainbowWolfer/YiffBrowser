using HandyControl.Controls;
using RW.Icons;
using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.BaseFramework.Controls;

public class PaginationEx : Pagination {

	static PaginationEx() => DefaultStyleKeyProperty.OverrideMetadata(typeof(PaginationEx), new FrameworkPropertyMetadata(typeof(PaginationEx)));

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (GetTemplateChild("PART_ButtonLeft") is Button button_left) {
			IconElement.SetGeometry(button_left, null);
			button_left.Content = new IconText { Icon = IconNameEnum.ChevronLeft };
			button_left.Padding = new Thickness(0);
		}

		if (GetTemplateChild("PART_ButtonRight") is Button button_right) {
			IconElement.SetGeometry(button_right, null);
			button_right.Content = new IconText { Icon = IconNameEnum.ChevronRight };
			button_right.Padding = new Thickness(0);
		}

		if (GetTemplateChild("PART_Jump") is NumericUpDown numericUpDown) {
			numericUpDown.MinWidth = 60;
		}

	}
}
