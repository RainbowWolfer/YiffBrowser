using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace YiffBrowser.BaseFramework.Helpers;

public static class ExplorerFileHelper {
	public static bool CanAccessFile(string? filePath) =>
		!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath);

	internal static ProcessStartInfo BuildOpenFileStartInfo(string fullFilePath) => new(fullFilePath) {
		UseShellExecute = true,
	};

	internal static ProcessStartInfo BuildExplorerSelectStartInfo(string fullFilePath) => new("explorer.exe", $"/select,\"{fullFilePath}\"") {
		UseShellExecute = false,
	};

	public static bool TryOpenFile(string? filePath) {
		if (!CanAccessFile(filePath)) {
			return false;
		}

		try {
			string fullPath = Path.GetFullPath(filePath!);
			Process.Start(BuildOpenFileStartInfo(fullPath));
			return true;
		} catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or ArgumentException) {
			return false;
		}
	}

	public static bool TryRevealInExplorer(string? filePath) {
		if (string.IsNullOrWhiteSpace(filePath)) {
			return false;
		}

		try {
			string fullPath = Path.GetFullPath(filePath);
			if (File.Exists(fullPath)) {
				Process.Start(BuildExplorerSelectStartInfo(fullPath));
				return true;
			}

			string? parentDir = Path.GetDirectoryName(fullPath);
			if (!string.IsNullOrWhiteSpace(parentDir) && Directory.Exists(parentDir)) {
				Process.Start(BuildOpenFileStartInfo(parentDir));
				return true;
			}

			return false;
		} catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or ArgumentException) {
			return false;
		}
	}
}
