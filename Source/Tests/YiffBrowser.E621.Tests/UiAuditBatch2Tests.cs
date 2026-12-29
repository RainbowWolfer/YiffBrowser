using System.Windows;
using System.Windows.Controls;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public class UiAuditBatch2Tests {

	[Fact]
	public void VariableSizedWrapGrid_StretchItemsToFill_FillsFullWidthWithNearestColumnCountAndPreservesAspectRatio() {
		WpfTestApplicationHost.Run(() => {
			VariableSizedWrapGrid grid = new() {
				Orientation = Orientation.Horizontal,
				ItemWidth = 396,
				ItemHeight = 20,
				StretchItemsToFill = true,
				HorizontalChildrenAlignment = HorizontalAlignment.Stretch,
				VerticalChildrenAlignment = VerticalAlignment.Stretch,
			};

			for (int i = 0; i < 6; i++) {
				Border card = new();
				VariableSizedWrapGrid.SetColumnSpan(card, 1);
				VariableSizedWrapGrid.SetRowSpan(card, 15);
				grid.Children.Add(card);
			}

			// 1180 / 396 = 2.98 -> nearest column count is 3 (each 1180 / 3 = 393.333px), filling 100% width
			grid.Measure(new Size(1180, 900));
			grid.Arrange(new Rect(0, 0, 1180, 900));

			Assert.Equal(6, grid.ItemRects.Count);
			Assert.Equal(1180.0, grid.ExtentWidth, precision: 3);
			Assert.Equal(0.0, grid.ItemRects[0].Left, precision: 3);
			Assert.Equal(1180.0 / 3.0, grid.ItemRects[0].Width, precision: 3);
			Assert.Equal(1180.0, grid.ItemRects[2].Right, precision: 3);

			// Aspect ratio preserved: nominal was 396 / (15 * 20) = 1.32
			double nominalAspect = 396.0 / (15.0 * 20.0);
			double stretchedAspect = grid.ItemRects[0].Width / grid.ItemRects[0].Height;
			Assert.Equal(nominalAspect, stretchedAspect, precision: 5);

			// Ultra-narrow 340px (< 396px) -> clamps to 1 column of 340px with zero horizontal overflow
			grid.Measure(new Size(340, 900));
			grid.Arrange(new Rect(0, 0, 340, 900));
			Assert.Equal(340.0, grid.ExtentWidth, precision: 3);
			Assert.Equal(340.0, grid.ItemRects[0].Width, precision: 3);
		});
	}

	[Fact]
	public void VariableSizedWrapGrid_StretchItemsToFill_SingleItemKeepsMultiColumnWidthInsteadOfFullScreenBloat() {
		WpfTestApplicationHost.Run(() => {
			VariableSizedWrapGrid grid = new() {
				Orientation = Orientation.Horizontal,
				ItemWidth = 300,
				ItemHeight = 20,
				StretchItemsToFill = true,
			};

			Border singleCard = new();
			VariableSizedWrapGrid.SetColumnSpan(singleCard, 1);
			VariableSizedWrapGrid.SetRowSpan(singleCard, 12);
			grid.Children.Add(singleCard);

			// 1200 / 300 = 4 columns -> single item stays 300px wide, not 1200px
			grid.Measure(new Size(1200, 800));
			grid.Arrange(new Rect(0, 0, 1200, 800));

			Assert.Single(grid.ItemRects);
			Assert.Equal(300.0, grid.ItemRects[0].Width, precision: 3);
		});
	}

	[Fact]
	public void DownloadConfigViewModel_UpdatesHasDestinationFolderAndConfirmCanExecuteLive() {
		StubE621ProfileService profileService = new();
		PostsViewModel dummyParent = (PostsViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PostsViewModel));
		DownloadCurrentPageViewModel vm = new(profileService) {
			ParentViewModel = dummyParent,
			Tags = ["wolf"],
			AppSettingsDownloadFolder = string.Empty,
			Posts = [new E621Post { ID = 1 }],
		};

		Assert.False(vm.HasDestinationFolder);
		Assert.False(vm.ConfirmCommand.CanExecute(null));

		vm.AppSettingsDownloadFolder = @"C:\Downloads\YiffBrowser";
		Assert.True(vm.HasDestinationFolder);
		Assert.True(vm.ConfirmCommand.CanExecute(null));

		vm.UseCustomPath = true;
		Assert.False(vm.HasDestinationFolder);
		Assert.False(vm.ConfirmCommand.CanExecute(null));

		vm.CustomPath = @"D:\CustomFolder";
		Assert.True(vm.HasDestinationFolder);
		Assert.True(vm.ConfirmCommand.CanExecute(null));
	}

	private sealed class StubE621ProfileService : IE621ProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public E621ProfileModel Model { get; set; } = new();
		public E621ProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public (string? username, string? apiKey) GetUser(ModuleType moduleType) => (null, null);
		public void SetUser(ModuleType moduleType, string? username, string? apiKey) { }
	}
}
