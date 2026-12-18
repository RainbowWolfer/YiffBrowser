using System.Runtime.InteropServices;
using System.Windows;

namespace YiffBrowser.BaseFramework.Helpers;

public static class WindowBoundsHelper {
	private const double MinWidth = 800;
	private const double MinHeight = 600;
	private const double TitleBarProbeHeight = 40;
	private const double MinVisibleTitleWidth = 80;
	private const double MinVisibleTitleHeight = 12;

	/// <summary>
	/// Clamps window bounds so the title-bar region visibly intersects an actual monitor work area
	/// (preventing windows from getting stranded in L-shaped multi-monitor dead zones or unplugged displays).
	/// </summary>
	public static Rect ClampToVirtualScreen(double left, double top, double width, double height) {
		Rect virtualBounds = GetVirtualScreenBounds();
		List<Rect> workAreas = GetMonitorWorkAreasInDip();
		return ClampToWorkAreas(left, top, width, height, workAreas, virtualBounds);
	}

	public static Rect ClampToWorkAreas(double left, double top, double width, double height, IReadOnlyList<Rect> workAreas, Rect virtualBounds) {
		if (!double.IsFinite(width) || width < MinWidth) {
			width = MinWidth;
		}
		if (!double.IsFinite(height) || height < MinHeight) {
			height = MinHeight;
		}

		if (workAreas.Count > 0) {
			if (double.IsFinite(left) && double.IsFinite(top)) {
				Rect titleBar = new(left, top, width, TitleBarProbeHeight);
				foreach (Rect area in workAreas) {
					Rect intersection = Rect.Intersect(titleBar, area);
					if (!intersection.IsEmpty && intersection.Width >= MinVisibleTitleWidth && intersection.Height >= MinVisibleTitleHeight) {
						if (virtualBounds.Width > 0 && virtualBounds.Height > 0) {
							width = Math.Min(width, virtualBounds.Width);
							height = Math.Min(height, virtualBounds.Height);
						}
						return new Rect(left, top, width, height);
					}
				}
			}

			double centerX = double.IsFinite(left) ? left + (width * 0.5) : 0;
			double centerY = double.IsFinite(top) ? top + (height * 0.5) : 0;
			Rect target = FindNearestWorkArea(workAreas, centerX, centerY);

			const double margin = 24;
			double maxW = Math.Max(MinWidth, target.Width);
			double maxH = Math.Max(MinHeight, target.Height);
			double clampedW = Math.Clamp(width, Math.Min(MinWidth, target.Width), maxW);
			double clampedH = Math.Clamp(height, Math.Min(MinHeight, target.Height), maxH);

			double minLeft = target.Left;
			double maxLeft = Math.Max(minLeft, target.Right - clampedW);
			double clampedL = double.IsFinite(left)
				? Math.Clamp(left, minLeft, maxLeft)
				: Math.Min(maxLeft, target.Left + margin);

			double minTop = target.Top;
			double maxTop = Math.Max(minTop, target.Bottom - Math.Max(TitleBarProbeHeight, Math.Min(clampedH, target.Height)));
			double clampedT = double.IsFinite(top)
				? Math.Clamp(top, minTop, maxTop)
				: Math.Min(maxTop, target.Top + margin);

			return new Rect(clampedL, clampedT, clampedW, clampedH);
		}

		if (virtualBounds.Width <= 0 || virtualBounds.Height <= 0) {
			return new Rect(
				double.IsFinite(left) ? left : 0,
				double.IsFinite(top) ? top : 0,
				width,
				height);
		}

		if (double.IsFinite(left) && double.IsFinite(top)) {
			Rect titleBar = new(left, top, width, TitleBarProbeHeight);
			if (titleBar.IntersectsWith(virtualBounds)) {
				width = Math.Min(width, virtualBounds.Width);
				height = Math.Min(height, virtualBounds.Height);
				return new Rect(left, top, width, height);
			}
		}

		const double fallbackMargin = 40;
		width = Math.Max(MinWidth, Math.Min(width, virtualBounds.Width - (fallbackMargin * 2)));
		height = Math.Max(MinHeight, Math.Min(height, virtualBounds.Height - (fallbackMargin * 2)));

		double fallbackLeft = double.IsFinite(left)
			? Math.Clamp(left, virtualBounds.Left + fallbackMargin, Math.Max(virtualBounds.Left + fallbackMargin, virtualBounds.Right - width - fallbackMargin))
			: virtualBounds.Left + fallbackMargin;
		double fallbackTop = double.IsFinite(top)
			? Math.Clamp(top, virtualBounds.Top + fallbackMargin, Math.Max(virtualBounds.Top + fallbackMargin, virtualBounds.Bottom - TitleBarProbeHeight - fallbackMargin))
			: virtualBounds.Top + fallbackMargin;

		return new Rect(fallbackLeft, fallbackTop, width, height);
	}

	private static Rect FindNearestWorkArea(IReadOnlyList<Rect> workAreas, double x, double y) {
		Rect best = workAreas[0];
		double bestDistSq = double.MaxValue;
		foreach (Rect area in workAreas) {
			double nearestX = Math.Clamp(x, area.Left, area.Right);
			double nearestY = Math.Clamp(y, area.Top, area.Bottom);
			double dx = x - nearestX;
			double dy = y - nearestY;
			double distSq = (dx * dx) + (dy * dy);
			if (distSq < bestDistSq) {
				bestDistSq = distSq;
				best = area;
			}
		}
		return best;
	}

	private static Rect GetVirtualScreenBounds() {
		double left = SystemParameters.VirtualScreenLeft;
		double top = SystemParameters.VirtualScreenTop;
		double width = SystemParameters.VirtualScreenWidth;
		double height = SystemParameters.VirtualScreenHeight;
		return new Rect(left, top, width, height);
	}

	private static List<Rect> GetMonitorWorkAreasInDip() {
		List<Rect> areas = [];
		try {
			uint systemDpi = GetDpiForSystem();
			double scale = systemDpi > 0 ? systemDpi / 96.0 : 1.0;

			MonitorEnumProc callback = (nint hMonitor, nint _, ref NativeRect _, nint _) => {
				MonitorInfo info = new() { cbSize = Marshal.SizeOf<MonitorInfo>() };
				if (GetMonitorInfo(hMonitor, ref info)) {
					double w = (info.rcWork.Right - info.rcWork.Left) / scale;
					double h = (info.rcWork.Bottom - info.rcWork.Top) / scale;
					if (w >= 100 && h >= 100) {
						areas.Add(new Rect(
							info.rcWork.Left / scale,
							info.rcWork.Top / scale,
							w,
							h));
					}
				}
				return true;
			};

			EnumDisplayMonitors(0, 0, callback, 0);
		} catch {
			// Fall back to VirtualScreen if Win32 enumeration fails.
		}
		return areas;
	}

	private delegate bool MonitorEnumProc(nint hMonitor, nint hdcMonitor, ref NativeRect lprcMonitor, nint dwData);

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeRect {
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MonitorInfo {
		public int cbSize;
		public NativeRect rcMonitor;
		public NativeRect rcWork;
		public uint dwFlags;
	}

	[DllImport("user32.dll")]
	private static extern bool EnumDisplayMonitors(nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MonitorInfo lpmi);

	[DllImport("user32.dll")]
	private static extern uint GetDpiForSystem();
}
