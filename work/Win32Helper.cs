using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CanliCeviri;

public static class Win32Helper
{
	private const int GWL_EXSTYLE = -20;
	private const int WS_EX_TRANSPARENT = 0x00000020;
	private const int WS_EX_TOOLWINDOW = 0x00000080;
	private const int WS_EX_NOACTIVATE = 0x08000000;

	private static readonly nint HWND_TOPMOST = new IntPtr(-1);
	private const uint SWP_NOSIZE = 0x0001;
	private const uint SWP_NOMOVE = 0x0002;
	private const uint SWP_NOACTIVATE = 0x0010;
	private const uint SWP_SHOWWINDOW = 0x0040;

	private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
	private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
	private const int DWMWCP_ROUND = 2;

	private const int WCA_ACCENT_POLICY = 19;
	private const int ACCENT_DISABLED = 0;
	private const int ACCENT_ENABLE_BLURBEHIND = 3;
	private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

	public const int WM_HOTKEY = 0x0312;
	public const uint MOD_ALT = 0x0001;
	public const int HOTKEY_HIDE = 20736;
	public const int HOTKEY_PAUSE = 20737;
	public const int HOTKEY_LOCK = 20738;
	public const int HOTKEY_REPLY = 20739;
	public const int HOTKEY_COPY = 20740;
	public const int HOTKEY_SUMMARY = 20741;
	public const int HOTKEY_SPEAK = 20742;
	public const uint VK_F8 = 0x77;
	public const uint VK_F9 = 0x78;
	public const uint VK_F10 = 0x79;
	public const uint VK_C = 0x43;
	public const uint VK_R = 0x52;
	public const uint VK_S = 0x53;
	public const uint VK_T = 0x54;

	[StructLayout(LayoutKind.Sequential)]
	private struct AccentPolicy
	{
		public int AccentState;
		public int AccentFlags;
		public uint GradientColor; // ABGR
		public int AnimationId;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct WindowCompositionAttributeData
	{
		public int Attribute;
		public nint Data;
		public int SizeOfData;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll")]
	private static extern int SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttributeData data);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool UnregisterHotKey(nint hWnd, int id);

	private const uint WDA_NONE = 0x00000000;
	private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool DestroyIcon(nint hIcon);

	[DllImport("winmm.dll", ExactSpelling = true)]
	private static extern uint timeBeginPeriod(uint uPeriod);

	[DllImport("winmm.dll", ExactSpelling = true)]
	private static extern uint timeEndPeriod(uint uPeriod);

	public static void BeginHighResTimer()
	{
		try { timeBeginPeriod(1); } catch { }
	}

	public static void EndHighResTimer()
	{
		try { timeEndPeriod(1); } catch { }
	}

	/// <summary>
	/// Applies native Windows 10/11 hardware-composited Acrylic glass blur behind a layered WPF window
	/// plus rounded Win11 corners and immersive dark frame hints. Zero CPU cost; degrades cleanly if unsupported.
	/// </summary>
	public static void SetGlassBlur(Window window, bool enable, byte tintAlpha = 0xAA, byte r = 0x05, byte g = 0x07, byte b = 0x0B)
	{
		try
		{
			nint handle = new WindowInteropHelper(window).Handle;
			if (handle == IntPtr.Zero) return;

			int dark = 1;
			_ = DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
			int round = DWMWCP_ROUND;
			_ = DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

			// ABGR layout required by SetWindowCompositionAttribute
			uint abgr = ((uint)tintAlpha << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
			AccentPolicy accent = new()
			{
				AccentState = enable
					? (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134) ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_ENABLE_BLURBEHIND)
					: ACCENT_DISABLED,
				AccentFlags = enable ? 2 : 0,
				GradientColor = enable ? abgr : 0
			};

			int size = Marshal.SizeOf<AccentPolicy>();
			nint ptr = Marshal.AllocHGlobal(size);
			try
			{
				Marshal.StructureToPtr(accent, ptr, false);
				WindowCompositionAttributeData data = new()
				{
					Attribute = WCA_ACCENT_POLICY,
					Data = ptr,
					SizeOfData = size
				};
				_ = SetWindowCompositionAttribute(handle, ref data);
			}
			finally
			{
				Marshal.FreeHGlobal(ptr);
			}
		}
		catch
		{
		}
	}

	public static void SetCaptureExcluded(Window window, bool exclude)
	{
		try
		{
			nint handle = new WindowInteropHelper(window).Handle;
			if (handle == IntPtr.Zero) return;
			_ = SetWindowDisplayAffinity(handle, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
		}
		catch
		{
		}
	}

	public static void SetOverlayStyle(Window window, bool clickThrough)
	{
		try
		{
			nint handle = new WindowInteropHelper(window).Handle;
			if (handle != IntPtr.Zero)
			{
				int style = GetWindowLong(handle, GWL_EXSTYLE);
				style |= WS_EX_TOOLWINDOW;
				if (clickThrough)
					style |= (WS_EX_TRANSPARENT | WS_EX_NOACTIVATE);
				else
					style &= ~(WS_EX_TRANSPARENT | WS_EX_NOACTIVATE);
				SetWindowLong(handle, GWL_EXSTYLE, style);
			}
		}
		catch
		{
		}
	}

	public static void KeepTopMost(Window window)
	{
		try
		{
			nint handle = new WindowInteropHelper(window).Handle;
			if (handle != IntPtr.Zero)
			{
				SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
			}
		}
		catch
		{
		}
	}
}
