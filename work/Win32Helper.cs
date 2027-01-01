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

	public const int WM_HOTKEY = 0x0312;
	public const int HOTKEY_HIDE = 20736;
	public const int HOTKEY_PAUSE = 20737;
	public const int HOTKEY_LOCK = 20738;
	public const uint VK_F8 = 0x77;
	public const uint VK_F9 = 0x78;
	public const uint VK_F10 = 0x79;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int GetWindowLong(nint hWnd, int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool UnregisterHotKey(nint hWnd, int id);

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
