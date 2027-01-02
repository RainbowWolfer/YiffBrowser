using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.Parameters;

public record ModuleNavigationActions(Action<ModuleType> ShowModule, Action<string>? ShowSiteModule = null);
