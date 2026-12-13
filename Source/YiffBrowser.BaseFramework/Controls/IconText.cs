using RW.Icons;
using System.Windows;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// 单色图标（基于 RW.Icons.IconView：零 Viewbox、单 Visual 节点直接 OnRender，完整保留 SVG ViewBox 视觉留白）。
/// FontSize 决定边长，Foreground 决定填充色。
/// </summary>
public class IconText : IconView {
	static IconText() => DefaultStyleKeyProperty.OverrideMetadata(typeof(IconText), new FrameworkPropertyMetadata(typeof(IconText)));
}
