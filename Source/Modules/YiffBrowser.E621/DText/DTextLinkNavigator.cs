using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls.Primitives;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.DText;

public static class DTextLinkNavigator {
	internal static E621MainViewModel? ResolveMainViewModel(DependencyObject? source) {
		DependencyObject? current = source;
		int guard = 0;
		while (current != null && guard++ < 64) {
			if (current is FrameworkElement fe) {
				if (TryExtractMainViewModel(fe.DataContext) is { } found) {
					return found;
				}
			}

			DependencyObject? parent = ViewHelper.GetParent(current);
			if (parent == null && current is FrameworkElement { Parent: DependencyObject logicalParent }) {
				parent = logicalParent;
			}
			if (parent == null && current is Popup popup && popup.PlacementTarget != null) {
				parent = popup.PlacementTarget;
			}
			current = parent;
		}
		return null;
	}

	private static E621MainViewModel? TryExtractMainViewModel(object? dataContext) => dataContext switch {
		E621MainViewModel mainVm => mainVm,
		PostDetailViewModel detailVm => detailVm.ParentViewModel?.TabItem.ParentViewModel,
		PostsViewModel postsVm => postsVm.TabItem.ParentViewModel,
		_ => null,
	};

	internal static bool Navigate(
		DTextLinkTarget target,
		ModuleType moduleType,
		DependencyObject? source,
		E621MainViewModel? explicitMainVm = null,
		bool openInBackground = false
	) {
		if (target == null) {
			return false;
		}

		E621MainViewModel? mainVm = explicitMainVm ?? ResolveMainViewModel(source);
		bool activate = !openInBackground;

		if (mainVm != null && target.SupportsInAppTab) {
			switch (target.Kind) {
				case DTextLinkKind.Post when target.TargetId > 0:
					mainVm.OpenPostByIdTab(target.TargetId, activate);
					return true;
				case DTextLinkKind.Pool when target.TargetId > 0:
					mainVm.OpenPoolTab(target.TargetId, activate);
					return true;
				case DTextLinkKind.Set when target.TargetId > 0:
					mainVm.OpenSetTab(target.TargetId, activate);
					return true;
				case DTextLinkKind.Wiki or DTextLinkKind.TagSearch when target.Tags is { Count: > 0 }:
					mainVm.OpenSearchTab(target.Tags, activate);
					return true;
			}
		}

		string webUrl = target.ResolveWebUrl(moduleType);
		if (!string.IsNullOrWhiteSpace(webUrl)) {
			webUrl.OpenInBrowser();
			return true;
		}

		return false;
	}
}
