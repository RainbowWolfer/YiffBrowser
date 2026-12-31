using System.IO;
using System.Runtime.InteropServices;

namespace YiffBrowser.BaseFramework.Helpers;

/// <summary>
/// Moves local files safely to the Windows Recycle Bin without popping native Win32 modal prompts
/// (confirmation is handled in YiffBrowser's non-blocking WPF UI).
/// </summary>
public static class RecycleBinHelper {
	private const uint FO_DELETE = 0x0003;
	private const ushort FOF_SILENT = 0x0004;
	private const ushort FOF_NOCONFIRMATION = 0x0010;
	private const ushort FOF_ALLOWUNDO = 0x0040;
	private const ushort FOF_NOERRORUI = 0x0400;

	public static bool TryMoveFilesToRecycleBin(IEnumerable<string> filePaths, bool includeMatchingTxtSidecar, out int movedCount) {
		movedCount = 0;
		List<string> existing = [];
		HashSet<string> dedup = new(StringComparer.OrdinalIgnoreCase);

		foreach (string raw in filePaths) {
			if (string.IsNullOrWhiteSpace(raw)) {
				continue;
			}

			try {
				string full = Path.GetFullPath(raw);
				if (File.Exists(full) && dedup.Add(full)) {
					existing.Add(full);
				}

				if (includeMatchingTxtSidecar) {
					string sidecar = Path.ChangeExtension(full, ".txt");
					if (!string.Equals(sidecar, full, StringComparison.OrdinalIgnoreCase)
						&& File.Exists(sidecar)
						&& dedup.Add(sidecar)) {
						existing.Add(sidecar);
					}
				}
			} catch {
			}
		}

		if (existing.Count == 0) {
			return true;
		}

		// SHFileOperation expects a double-null-terminated list of full paths.
		string joined = string.Join('\0', existing) + "\0\0";
		SHFILEOPSTRUCT op = new() {
			wFunc = FO_DELETE,
			pFrom = joined,
			fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT,
		};

		int rc = SHFileOperationW(ref op);
		if (rc != 0 || op.fAnyOperationsAborted) {
			// Count any files that were already moved before failure.
			movedCount = existing.Count(p => !File.Exists(p));
			return false;
		}

		movedCount = existing.Count(p => !File.Exists(p));
		return true;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct SHFILEOPSTRUCT {
		public nint hwnd;
		public uint wFunc;
		[MarshalAs(UnmanagedType.LPWStr)]
		public string pFrom;
		[MarshalAs(UnmanagedType.LPWStr)]
		public string? pTo;
		public ushort fFlags;
		[MarshalAs(UnmanagedType.Bool)]
		public bool fAnyOperationsAborted;
		public nint hNameMappings;
		[MarshalAs(UnmanagedType.LPWStr)]
		public string? lpszProgressTitle;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHFileOperationW(ref SHFILEOPSTRUCT FileOp);
}
