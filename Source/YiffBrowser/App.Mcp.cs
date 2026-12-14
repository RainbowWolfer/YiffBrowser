#if DEBUG
using MAX.MCP.WpfProbe;
using System.Diagnostics;
using WpfVisualTreeMcp.Inspector;

namespace YiffBrowser;

public partial class App {
	private ProbeHost? mcpWpfProbe;

	private void StartMcpProbes() {
		try {
			mcpWpfProbe = ProbeHost.Start();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to start WpfBuddy MCP probe");
			Debug.WriteLine(ex);
		}

		try {
			InspectorService.Initialize(Environment.ProcessId);
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to start WPF visual tree inspector");
			Debug.WriteLine(ex);
		}
	}

	private void StopMcpProbes() {
		try {
			mcpWpfProbe?.Dispose();
			mcpWpfProbe = null;
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to stop WpfBuddy MCP probe");
			Debug.WriteLine(ex);
		}

		try {
			InspectorService.Instance?.Dispose();
		} catch (Exception ex) {
			AppLog.For<App>().Warn(ex, "Failed to stop WPF visual tree inspector");
			Debug.WriteLine(ex);
		}
	}
}
#endif
