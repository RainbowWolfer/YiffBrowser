using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public static class ProjectDependencies {

	// dotnet list package --include-transitive

	public static readonly DependencyDescriptor[] AllDependencies = [.. new DependencyDescriptor[]{
		new("Flyleaf.FFmpeg.ABI", "9.1.0", "https://github.com/SuRGeoNix/Flyleaf"),
		new("FlyleafLib", "3.12.3", "https://github.com/SuRGeoNix/Flyleaf"),
		new("HandyControls", "3.7.0", "https://github.com/ghost1372/HandyControls"),
		new("LiteDB", "5.0.21", "https://github.com/mbdavid/LiteDB"),
		new("Mapster", "7.4.0", "https://github.com/MapsterMapper/Mapster"),
		new("NLog", "6.2.2", "https://nlog-project.org/"),
		new("PolySharp", "1.17.1", "https://github.com/Sergio0694/PolySharp"),
		new("RW.Base.WPF", "1.0.56", "https://github.com/RainbowWolfer/RW.Common"),
		new("RW.Common", "1.0.56", "https://github.com/RainbowWolfer/RW.Common"),
		new("RW.Common.WPF", "1.0.56", "https://github.com/RainbowWolfer/RW.Common"),
		new("RW.Icons", "1.0.1", "https://github.com/RainbowWolfer/RW.Common"),
		new("RW.WPF.DragDrop", "4.0.1", "https://github.com/RainbowWolfer/RW.Common"),
		new("RW.XamlAnimatedGif", "3.0.2", "https://github.com/RainbowWolfer/RW.Common"),
		new("Autofac", "9.0.0", "https://github.com/autofac/Autofac"),
		new("DevExpressMvvm", "24.1.6", "https://github.com/DevExpress/DevExpress.Mvvm.Free"),
		new("Microsoft.Xaml.Behaviors.Wpf", "1.1.135", "https://github.com/Microsoft/XamlBehaviorsWpf"),
		new("Newtonsoft.Json", "13.0.4", "https://www.newtonsoft.com/json"),
		new("SharpGen.Runtime", "2.4.2-beta", "https://github.com/SharpGenTools/SharpGenTools"),
		new("SharpGen.Runtime.COM", "2.4.2-beta", "https://github.com/SharpGenTools/SharpGenTools"),
		new("Vortice.D3DCompiler", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.Direct2D1", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.Direct3D11", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.DirectComposition", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.DirectX", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.DXGI", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.Mathematics", "2.1.1", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.MediaFoundation", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
		new("Vortice.XAudio2", "3.8.3", "https://github.com/amerkoleci/Vortice.Windows"),
	}.OrderBy(x => x.Name)];
}