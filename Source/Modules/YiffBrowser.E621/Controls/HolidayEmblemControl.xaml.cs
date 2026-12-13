using System.Windows;
using System.Windows.Controls;
using YiffBrowser.E621.Helpers;

namespace YiffBrowser.E621.Controls;

public partial class HolidayEmblemControl : UserControl {
	public HolidayKind Holiday {
		get => (HolidayKind)GetValue(HolidayProperty);
		set => SetValue(HolidayProperty, value);
	}

	public static readonly DependencyProperty HolidayProperty = DependencyProperty.Register(
		nameof(Holiday),
		typeof(HolidayKind),
		typeof(HolidayEmblemControl),
		new PropertyMetadata(HolidayKind.None)
	);

	public HolidayEmblemControl() => InitializeComponent();
}
