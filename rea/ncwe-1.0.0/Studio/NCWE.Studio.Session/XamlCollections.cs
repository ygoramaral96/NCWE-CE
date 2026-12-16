using System;
using System.CodeDom.Compiler;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI.Xaml;
using NCWE.Core;
using WinRT;

namespace NCWE.Studio.Session;

internal static class XamlCollections
{
	private struct MemoryInformation
	{
		public nint BaseAddress;

		public nint AllocationBase;

		public uint AllocationProtect;

		public ushort PartitionId;

		public nuint RegionSize;

		public uint State;

		public uint Protect;

		public uint Type;
	}

	private static readonly Guid TrackerIid = new Guid("11D3B13A-180E-4789-A8BE-7712882893E6");

	private static readonly Guid HostIid = new Guid("29A71C6A-3C42-4416-A39D-E2825A07A773");

	private const int HostSlots = 9;

	private const int DisconnectSlot = 3;

	private const int ManagerOfTrackerSlot = 6;

	private const int SetHostSlot = 6;

	private const uint Suspend = 1u;

	private unsafe static nint* _host;

	private unsafe static delegate* unmanaged[MemberFunction]<nint, uint, int> _runtime;

	private static int _requests;

	private static int _collections;

	private static int _pending;

	private static int _oldestAtRequest;

	public static string State { get; private set; } = "not installed";

	public static int Requests => Volatile.Read(in _requests);

	public static int Collections => Volatile.Read(in _collections);

	public static void Serve(bool calm)
	{
		if (Volatile.Read(in _pending) != 0)
		{
			if (GC.CollectionCount(2) != Volatile.Read(in _oldestAtRequest))
			{
				Volatile.Write(ref _pending, 0);
			}
			else if (calm)
			{
				Volatile.Write(ref _pending, 0);
				Interlocked.Increment(ref _collections);
				GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
			}
		}
	}

	public unsafe static void Install(DependencyObject element)
	{
		if (_host != null || State != "not installed")
		{
			return;
		}
		if (!PerfSwitches.On("xaml-collections"))
		{
			State = "off";
			return;
		}
		try
		{
			State = TryInstall(element);
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			State = "failed: " + ex.Message;
		}
		App.TraceLine("XAML's collection requests: " + State);
	}

	private unsafe static string TryInstall(DependencyObject element)
	{
		Type type = typeof(object).Assembly.GetType("System.Runtime.InteropServices.ReferenceTrackerHost");
		if (!(type?.GetField("s_globalHostServices", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) is nint num) || num == 0)
		{
			return "the runtime's host was not found";
		}
		MethodInfo method = type.GetMethod("IReferenceTrackerHost_DisconnectUnusedReferenceSources", BindingFlags.Static | BindingFlags.NonPublic);
		if ((object)method == null)
		{
			return "the runtime's request handler was not found";
		}
		if (!Readable(num, 9 * sizeof(nint)))
		{
			return "the runtime's host cannot be read";
		}
		nint* ptr = (nint*)num;
		for (int i = 0; i < 9; i++)
		{
			if (ptr[i] == 0)
			{
				return "the runtime's host is not the one expected";
			}
		}
		if (ptr[3] != method.MethodHandle.GetFunctionPointer())
		{
			return "the runtime's host is not the one expected";
		}
		nint* ptr2 = (nint*)NativeMemory.Alloc(9u, (nuint)sizeof(nint));
		nint* ptr3 = (nint*)NativeMemory.Alloc(1u, (nuint)sizeof(nint));
		bool flag = false;
		try
		{
			for (int j = 0; j < 9; j++)
			{
				ptr2[j] = ptr[j];
			}
			ptr2[3] = (nint)(delegate* unmanaged[MemberFunction]<nint, uint, int>)(&OnDisconnect);
			*ptr3 = (nint)ptr2;
			_runtime = (delegate* unmanaged[MemberFunction]<nint, uint, int>)ptr[3];
			Guid hostIid = HostIid;
			nint num2 = 0;
			int num3 = ((delegate* unmanaged[MemberFunction]<nint, Guid*, nint*, int>)(*ptr2))((nint)ptr3, &hostIid, &num2);
			if (num3 != 0 || num2 != (nint)ptr3)
			{
				return "the runtime's host does not answer as expected";
			}
			if (Marshal.QueryInterface(((IWinRTObject)element).NativeObject.ThisPtr, in TrackerIid, out var ppv) != 0)
			{
				return "XAML's reference tracker was not found";
			}
			nint num4 = 0;
			try
			{
				num3 = ((delegate* unmanaged[MemberFunction]<nint, nint*, int>)(*(IntPtr*)((nint)(*(IntPtr*)ppv) + (nint)6 * (nint)sizeof(nint))))(ppv, &num4);
			}
			finally
			{
				Marshal.Release(ppv);
			}
			if (num3 != 0 || num4 == 0)
			{
				return $"XAML's reference manager was not found (0x{num3:X8})";
			}
			try
			{
				num3 = ((delegate* unmanaged[MemberFunction]<nint, nint, int>)(*(IntPtr*)((nint)(*(IntPtr*)num4) + (nint)6 * (nint)sizeof(nint))))(num4, (nint)ptr3);
			}
			finally
			{
				Marshal.Release(num4);
			}
			if (num3 != 0)
			{
				return $"XAML refused the host (0x{num3:X8})";
			}
			_host = ptr3;
			flag = true;
			return "installed";
		}
		finally
		{
			if (!flag)
			{
				NativeMemory.Free(ptr3);
				NativeMemory.Free(ptr2);
			}
		}
	}

	[UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvMemberFunction) })]
	private unsafe static int OnDisconnect(nint self, uint flags)
	{
		if ((flags & 1) != 0)
		{
			return _runtime(self, flags);
		}
		try
		{
			Interlocked.Increment(ref _requests);
			if (Volatile.Read(in _pending) == 0)
			{
				Volatile.Write(ref _oldestAtRequest, GC.CollectionCount(2));
				Volatile.Write(ref _pending, 1);
			}
			return 0;
		}
		catch (Exception e)
		{
			return Marshal.GetHRForException(e);
		}
	}

	private unsafe static bool Readable(nint address, int bytes)
	{
		if (VirtualQuery(address, out var information, (nuint)sizeof(MemoryInformation)) == 0)
		{
			return false;
		}
		if (information.State != 4096 || (information.Protect & 0x101) != 0 || information.Protect == 0)
		{
			return false;
		}
		return (ulong)((long)address + (long)bytes) <= (ulong)((long)information.BaseAddress + (long)information.RegionSize);
	}

	[LibraryImport("kernel32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static nuint VirtualQuery(nint address, out MemoryInformation information, nuint length)
	{
		information = default;
		nuint result;
		fixed (MemoryInformation* _information_native = &information)
		{
			result = __PInvoke(address, _information_native, length);
		}
		return result;
		[DllImport("kernel32.dll", EntryPoint = "VirtualQuery", ExactSpelling = true)]
		unsafe static extern nuint __PInvoke(nint __address_native, MemoryInformation* __information_native, nuint __length_native);
	}
}
