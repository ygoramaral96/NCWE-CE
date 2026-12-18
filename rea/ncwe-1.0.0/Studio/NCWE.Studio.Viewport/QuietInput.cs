using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NCWE.Core;

namespace NCWE.Studio.Viewport;

internal static class QuietInput
{
	private struct Message
	{
		public nint Window;

		public uint Id;

		public nuint WParam;

		public nint LParam;

		public uint Time;

		public int X;

		public int Y;

		public uint Private;
	}

	private const int GetMessageHook = 3;

	private const int Remove = 1;

	private const uint KeyDown = 256u;

	private const uint SystemKeyDown = 260u;

	private static nint _hook;

	public static bool Moving { get; set; }

	public static bool Installed => _hook != 0;

	public static long DroppedRepeats { get; private set; }

	public unsafe static void Install()
	{
		if (_hook == 0 && PerfSwitches.On("quiet-input"))
		{
			_hook = SetWindowsHookExW(3, (delegate* unmanaged[Stdcall]<int, nuint, nint, nint>)(&OnMessage), (nint)0, GetCurrentThreadId());
			if (_hook == 0)
			{
				App.TraceLine($"The key repeat filter could not be installed (error {Marshal.GetLastPInvokeError()}).");
			}
		}
	}

	public static void Uninstall()
	{
		if (_hook != 0)
		{
			UnhookWindowsHookEx(_hook);
			_hook = 0;
		}
		Moving = false;
	}

	private static bool MovesTheView(uint scan)
	{
		switch (scan)
		{
		case 16u:
		case 17u:
		case 18u:
		case 30u:
		case 31u:
		case 32u:
		case 42u:
		case 46u:
		case 54u:
		case 56u:
		case 57u:
			return true;
		default:
			return false;
		}
	}

	[UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvStdcall) })]
	private unsafe static nint OnMessage(int code, nuint wParam, nint lParam)
	{
		if (code >= 0 && wParam == 1 && lParam != 0 && Moving)
		{
			uint id = ((Message*)lParam)->Id;
			if ((id == 256 || id == 260) && ((ulong)((Message*)lParam)->LParam & 0x40000000uL) != 0L && MovesTheView((uint)(((ulong)((Message*)lParam)->LParam >> 16) & 0xFF)))
			{
				((Message*)lParam)->Id = 0u;
				DroppedRepeats++;
			}
		}
		return CallNextHookEx(0, code, wParam, lParam);
	}

	[LibraryImport("user32.dll", SetLastError = true)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static nint SetWindowsHookExW(int kind, delegate* unmanaged[Stdcall]<int, nuint, nint, nint> procedure, nint module, uint thread)
	{
		Marshal.SetLastSystemError(0);
		nint result = __PInvoke(kind, procedure, module, thread);
		Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
		return result;
		[DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(int __kind_native, delegate* unmanaged[Stdcall]<int, nuint, nint, nint> __procedure_native, nint __module_native, uint __thread_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool UnhookWindowsHookEx(nint hook)
	{
		return __PInvoke(hook) != 0;
		[DllImport("user32.dll", EntryPoint = "UnhookWindowsHookEx", ExactSpelling = true)]
		static extern int __PInvoke(nint __hook_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	[LibraryImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hook, int code, nuint wParam, nint lParam);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	[LibraryImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();
}
