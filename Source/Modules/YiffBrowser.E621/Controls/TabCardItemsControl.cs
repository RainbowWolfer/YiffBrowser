using GongSolutions.Wpf.DragDrop;
using System.Collections;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Controls;

internal class TabCardItemsControl : ItemsControl, IGetSelectedItems {
	private readonly TabCardDragHandler dragHandler;
	private bool suppressClick;

	public TabCardItemsControl() {
		dragHandler = new TabCardDragHandler(this);
		DragDrop.SetDragHandler(this, dragHandler);
	}

	public void SuppressNextClick() => suppressClick = true;

	public IEnumerable GetSelectedItems() {
		return Items.OfType<PostTabItem>().Where(tab => tab.IsManageSelected).ToList();
	}

	protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) {
		suppressClick = false;
		base.OnPreviewMouseLeftButtonDown(e);
	}

	protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) {
		if (suppressClick) {
			suppressClick = false;
			if (Mouse.Captured != null) {
				Mouse.Capture(null);
			}

			e.Handled = true;
			return;
		}

		base.OnPreviewMouseLeftButtonUp(e);
	}

	private sealed class TabCardDragHandler(TabCardItemsControl cards) : DefaultDragHandler {
		public override void StartDrag(IDragInfo dragInfo) {
			cards.SuppressNextClick();
			base.StartDrag(dragInfo);
		}
	}
}
