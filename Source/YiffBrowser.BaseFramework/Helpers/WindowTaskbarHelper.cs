using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YiffBrowser.BaseFramework.Helpers;

/// <summary>
/// Controls per-window Windows Taskbar grouping via <c>System.AppUserModel.ID</c>.
/// </summary>
public static class WindowTaskbarHelper {
	private static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
	private static readonly PropertyKey AppUserModelIdKey = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

	public static void SetAppUserModelId(Window window, string? appUserModelId) {
		IntPtr hwnd = new WindowInteropHelper(window).Handle;
		if (hwnd == IntPtr.Zero) {
			return;
		}

		try {
			Guid iid = IidPropertyStore;
			int hr = SHGetPropertyStoreForWindow(hwnd, ref iid, out IPropertyStore? store);
			if (hr != 0 || store == null) {
				return;
			}

			try {
				PropertyKey key = AppUserModelIdKey;
				PropVariant value = string.IsNullOrWhiteSpace(appUserModelId)
					? PropVariant.Empty()
					: PropVariant.FromString(appUserModelId);
				try {
					store.SetValue(ref key, ref value);
					store.Commit();
				} finally {
					PropVariantClear(ref value);
				}
			} finally {
				Marshal.ReleaseComObject(store);
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to set AppUserModelID: {ex.Message}");
		}
	}

	[DllImport("shell32.dll", PreserveSig = true)]
	private static extern int SHGetPropertyStoreForWindow(
		IntPtr hwnd,
		ref Guid riid,
		[MarshalAs(UnmanagedType.Interface)] out IPropertyStore? ppv);

	[DllImport("ole32.dll", PreserveSig = true)]
	private static extern int PropVariantClear(ref PropVariant pvar);

	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	private struct PropertyKey(Guid fmtid, uint pid) {
		public Guid fmtid = fmtid;
		public uint pid = pid;
	}

	[StructLayout(LayoutKind.Explicit, Size = 24)]
	private struct PropVariant {
		[FieldOffset(0)]
		public ushort vt;
		[FieldOffset(8)]
		public IntPtr ptr;

		private const ushort VtEmpty = 0;
		private const ushort VtLpwstr = 31;

		public static PropVariant Empty() => new() { vt = VtEmpty };

		public static PropVariant FromString(string value) => new() {
			vt = VtLpwstr,
			ptr = Marshal.StringToCoTaskMemUni(value),
		};
	}

	[ComImport]
	[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IPropertyStore {
		int GetCount(out uint cProps);
		int GetAt(uint iProp, out PropertyKey pkey);
		int GetValue(ref PropertyKey key, out PropVariant pv);
		int SetValue(ref PropertyKey key, ref PropVariant pv);
		int Commit();
	}
}
