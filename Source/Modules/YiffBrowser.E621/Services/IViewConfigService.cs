using DevExpress.Mvvm;
using RW.Base.WPF.Interfaces;
using RW.Common;
using System.Collections.ObjectModel;
using System.Windows.Controls;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

internal interface IViewConfigService {
	event TypedEventHandler<IViewConfigService, EventArgs> PostItemSizeChanged;

	Dock TabDock { get; set; }
	double PostItemHeight { get; set; }
	double PostItemWidth { get; set; }

	IReadOnlyList<PostItemWidthOption> PostItemWidthOptions { get; }
	PostItemWidthOption SelectedPostItemWidthOption { get; set; }

}

internal class ViewConfigService(IAppSettingsService appSettingsService, IAppProfileService appProfileService) : BindableBase, IViewConfigService, IAppInitialize {

	string IAppInitialize.Description => "";
	int IPriority.Priority => IntPriority.Normal;
	private bool isInitializing;

	public event TypedEventHandler<IViewConfigService, EventArgs>? PostItemSizeChanged;

	public Dock TabDock {
		get => GetProperty(() => TabDock);
		set {
			if (SetProperty(() => TabDock, value) && !isInitializing) {
				appProfileService.Model.TabDock = (int)value;
				appProfileService.ScheduleSave();
			}
		}
	}

	public double PostItemHeight {
		get => GetProperty(() => PostItemHeight);
		set => SetProperty(() => PostItemHeight, value);
	}

	public double PostItemWidth {
		get => GetProperty(() => PostItemWidth);
		set => SetProperty(() => PostItemWidth, value);
	}

	public ObservableCollection<PostItemWidthOption> PostItemWidthOptions { get; } = [];
	IReadOnlyList<PostItemWidthOption> IViewConfigService.PostItemWidthOptions => PostItemWidthOptions;

	public PostItemWidthOption SelectedPostItemWidthOption {
		get => GetProperty(() => SelectedPostItemWidthOption);
		set {
			SetProperty(() => SelectedPostItemWidthOption, value);
			if (value != null) {
				PostItemWidth = value.Value;
				if (Math.Abs(appSettingsService.Model.PostItemWidth - value.Value) > 0.5) {
					appSettingsService.Model.PostItemWidth = value.Value;
					appSettingsService.SaveSettings();
				}
			}
			PostItemSizeChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	void IAppInitialize.AppInitialize(IStatusReport statusReport) {
		isInitializing = true;
		try {
			int savedDock = appProfileService.Model.TabDock;
			TabDock = Enum.IsDefined(typeof(Dock), savedDock) ? (Dock)savedDock : Dock.Top;
		} finally {
			isInitializing = false;
		}

		PostItemHeight = 50;
		PostItemWidth = 396;

		PostItemWidthOptions.Add(new PostItemWidthOption("Extra Small", 150, LocKeys.E621_Posts_WidthExtraSmall));
		PostItemWidthOptions.Add(new PostItemWidthOption("Small", 250, LocKeys.E621_Posts_WidthSmall));
		PostItemWidthOptions.Add(new PostItemWidthOption("Default", 300, LocKeys.E621_Posts_WidthDefault));
		PostItemWidthOptions.Add(new PostItemWidthOption("Large", 396, LocKeys.E621_Posts_WidthLarge));
		PostItemWidthOptions.Add(new PostItemWidthOption("Extra Large", 460, LocKeys.E621_Posts_WidthExtraLarge));

		double savedWidth = appSettingsService.Model.PostItemWidth;
		PostItemWidthOption option = PostItemWidthOptions.FirstOrDefault(o => Math.Abs(o.Value - savedWidth) < 0.5)
			?? PostItemWidthOptions[3];
		SelectedPostItemWidthOption = option;
	}






}

public record class PostItemWidthOption(string Name, double Value, string? NameKey = null);