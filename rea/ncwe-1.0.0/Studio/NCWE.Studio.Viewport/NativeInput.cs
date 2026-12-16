using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NCWE.Studio.Viewport;

internal static class NativeInput
{
	public struct Point
	{
		public int X;

		public int Y;
	}

	public const uint ScanForward = 17u;

	public const uint ScanLeft = 30u;

	public const uint ScanBack = 31u;

	public const uint ScanRight = 32u;

	public const uint ScanDown = 16u;

	public const uint ScanUp = 18u;

	public const uint ScanSpace = 57u;

	public const uint ScanC = 46u;

	public const int VkShift = 16;

	public const int VkControl = 17;

	public const int VkMenu = 18;

	public const int VkRightButton = 2;

	public const int VkLeftButton = 1;

	[DllImport("user32.dll", ExactSpelling = true)]
	[LibraryImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	[DllImport("user32.dll", ExactSpelling = true)]
	[LibraryImport("user32.dll")]
	private static extern uint MapVirtualKeyW(uint code, uint type);

	[DllImport("user32.dll", ExactSpelling = true)]
	[LibraryImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private static int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show)
	{
		return __PInvoke(show ? 1 : 0);
		[DllImport("user32.dll", EntryPoint = "ShowCursor", ExactSpelling = true)]
		static extern int __PInvoke(int __show_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetCursorPos(out Point point)
	{
		point = default;
		int num;
		fixed (Point* _point_native = &point)
		{
			num = __PInvoke(_point_native);
		}
		return num != 0;
		[DllImport("user32.dll", EntryPoint = "GetCursorPos", ExactSpelling = true)]
		unsafe static extern int __PInvoke(Point* __point_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool SetCursorPos(int x, int y)
	{
		return __PInvoke(x, y) != 0;
		[DllImport("user32.dll", EntryPoint = "SetCursorPos", ExactSpelling = true)]
		static extern int __PInvoke(int __x_native, int __y_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	[LibraryImport("user32.dll")]
	private static extern uint GetDpiForWindow(nint window);

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsIconic(nint window)
	{
		return __PInvoke(window) != 0;
		[DllImport("user32.dll", EntryPoint = "IsIconic", ExactSpelling = true)]
		static extern int __PInvoke(nint __window_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static uint GetWindowThreadProcessId(nint window, out uint process)
	{
		process = 0u;
		uint result;
		fixed (uint* _process_native = &process)
		{
			result = __PInvoke(window, _process_native);
		}
		return result;
		[DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(nint __window_native, uint* __process_native);
	}

	public static bool IsForeground(nint window)
	{
		return GetForegroundWindow() == window;
	}

	public static bool IsMinimized(nint window)
	{
		return IsIconic(window);
	}

	public static int ForegroundProcess()
	{
		nint foregroundWindow = GetForegroundWindow();
		if (foregroundWindow == 0)
		{
			return 0;
		}
		GetWindowThreadProcessId(foregroundWindow, out var process);
		return (int)process;
	}

	public static bool IsVirtualKeyDown(int key)
	{
		return (GetAsyncKeyState(key) & 0x8000) != 0;
	}

	public static bool IsScanDown(uint scan)
	{
		return IsVirtualKeyDown((int)MapVirtualKeyW(scan, 3u));
	}

	public static char VirtualKeyChar(int key)
	{
		return char.ToUpperInvariant((char)(MapVirtualKeyW((uint)key, 2u) & 0x7FFF));
	}

	public static char ScanChar(uint scan)
	{
		return VirtualKeyChar((int)MapVirtualKeyW(scan, 3u));
	}

	public static uint ScanOf(int key)
	{
		return MapVirtualKeyW((uint)key, 0u);
	}

	public static Point Cursor()
	{
		GetCursorPos(out var point);
		return point;
	}

	public static void MoveCursor(Point p)
	{
		SetCursorPos(p.X, p.Y);
	}

	public static double Dpi(nint window)
	{
		return (double)GetDpiForWindow(window) / 96.0;
	}

	public static void SetCursorVisible(bool visible)
	{
		if (visible)
		{
			for (int i = 0; i < 16; i++)
			{
				if (ShowCursor(show: true) >= 0)
				{
					break;
				}
			}
			return;
		}
		for (int j = 0; j < 16; j++)
		{
			if (ShowCursor(show: false) < 0)
			{
				break;
			}
		}
	}
}
