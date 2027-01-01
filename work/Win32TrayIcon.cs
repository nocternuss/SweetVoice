using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CanliCeviri;

internal sealed class Win32TrayIcon : IDisposable
{
	public const int WM_TRAYICON = 0x8001;
	private const int WM_LBUTTONDBLCLK = 0x0203;
	private const int WM_RBUTTONUP = 0x0205;
	private const int WM_CONTEXTMENU = 0x007B;

	private const uint NIM_ADD = 0x00000000;
	private const uint NIM_MODIFY = 0x00000001;
	private const uint NIM_DELETE = 0x00000002;
	private const uint NIF_MESSAGE = 0x00000001;
	private const uint NIF_ICON = 0x00000002;
	private const uint NIF_TIP = 0x00000004;

	private const uint MF_STRING = 0x00000000;
	private const uint MF_SEPARATOR = 0x00000800;
	private const uint TPM_RIGHTBUTTON = 0x0002;
	private const uint TPM_RETURNCMD = 0x0100;

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct NOTIFYICONDATA
	{
		public uint cbSize;
		public nint hWnd;
		public uint uID;
		public uint uFlags;
		public uint uCallbackMessage;
		public nint hIcon;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string szTip;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct POINT
	{
		public int X;
		public int Y;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATA lpData);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, nint[]? phiconLarge, nint[]? phiconSmall, uint nIcons);

	[DllImport("user32.dll")]
	private static extern nint LoadIconW(nint hInstance, nint lpIconName);

	[DllImport("user32.dll")]
	private static extern nint CreatePopupMenu();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

	[DllImport("user32.dll")]
	private static extern uint TrackPopupMenuEx(nint hMenu, uint fuFlags, int x, int y, nint hwnd, nint lptpm);

	[DllImport("user32.dll")]
	private static extern bool DestroyMenu(nint hMenu);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT lpPoint);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

	private readonly nint _hwnd;
	private readonly uint _id = 1;
	private nint _hicon;
	private bool _ownsIcon;
	private bool _added;
	private string _tooltip = "";
	private readonly List<(string? Label, Action? Callback)> _items = new();

	public event Action? DoubleClicked;

	public Win32TrayIcon(nint ownerHwnd, string tooltip)
	{
		_hwnd = ownerHwnd;
		_tooltip = TruncateTip(tooltip);
		_hicon = LoadAppIcon(out _ownsIcon);
		NOTIFYICONDATA data = BuildData(NIF_MESSAGE | NIF_ICON | NIF_TIP);
		_added = Shell_NotifyIconW(NIM_ADD, ref data);
	}

	public void UpdateTooltip(string tooltip)
	{
		_tooltip = TruncateTip(tooltip);
		if (!_added) return;
		NOTIFYICONDATA data = BuildData(NIF_TIP);
		Shell_NotifyIconW(NIM_MODIFY, ref data);
	}

	public void SetMenuItems(IEnumerable<(string? Label, Action? Callback)> items)
	{
		_items.Clear();
		_items.AddRange(items);
	}

	public bool HandleMessage(int msg, nint lParam)
	{
		if (msg != WM_TRAYICON) return false;
		int mouseMsg = unchecked((int)(lParam.ToInt64() & 0xFFFF));
		if (mouseMsg == WM_LBUTTONDBLCLK)
		{
			DoubleClicked?.Invoke();
			return true;
		}
		if (mouseMsg == WM_RBUTTONUP || mouseMsg == WM_CONTEXTMENU)
		{
			ShowContextMenu();
			return true;
		}
		return false;
	}

	private void ShowContextMenu()
	{
		if (_items.Count == 0) return;
		nint menu = CreatePopupMenu();
		if (menu == IntPtr.Zero) return;
		try
		{
			for (int i = 0; i < _items.Count; i++)
			{
				var (label, _) = _items[i];
				if (label == null)
					AppendMenuW(menu, MF_SEPARATOR, 0, null);
				else
					AppendMenuW(menu, MF_STRING, (nuint)(i + 1), label);
			}
			GetCursorPos(out POINT pt);
			SetForegroundWindow(_hwnd);
			uint cmd = TrackPopupMenuEx(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD, pt.X, pt.Y, _hwnd, IntPtr.Zero);
			PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);
			if (cmd >= 1 && cmd <= (uint)_items.Count)
			{
				_items[(int)cmd - 1].Callback?.Invoke();
			}
		}
		finally
		{
			DestroyMenu(menu);
		}
	}

	private NOTIFYICONDATA BuildData(uint flags) => new()
	{
		cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
		hWnd = _hwnd,
		uID = _id,
		uFlags = flags,
		uCallbackMessage = WM_TRAYICON,
		hIcon = _hicon,
		szTip = _tooltip
	};

	private static string TruncateTip(string tip) =>
		string.IsNullOrEmpty(tip) ? "" : (tip.Length > 120 ? tip[..120] : tip);

	private static nint LoadAppIcon(out bool owns)
	{
		owns = false;
		try
		{
			string? exe = Environment.ProcessPath;
			if (!string.IsNullOrEmpty(exe))
			{
				nint[] small = new nint[1];
				if (ExtractIconExW(exe, 0, null, small, 1) > 0 && small[0] != IntPtr.Zero)
				{
					owns = true;
					return small[0];
				}
			}
		}
		catch
		{
		}
		return LoadIconW(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION fallback
	}

	public void Dispose()
	{
		if (_added)
		{
			NOTIFYICONDATA data = BuildData(0);
			Shell_NotifyIconW(NIM_DELETE, ref data);
			_added = false;
		}
		if (_ownsIcon && _hicon != IntPtr.Zero)
		{
			Win32Helper.DestroyIcon(_hicon);
			_hicon = IntPtr.Zero;
			_ownsIcon = false;
		}
	}
}
