using YiffBrowser.BaseFramework.Interfaces;

namespace YiffBrowser.BaseFramework.Modules;

public interface IMainModuleWindow : IMainWindow {
	string ModuleId { get; }
	void FlushSessionSnapshot();
}
