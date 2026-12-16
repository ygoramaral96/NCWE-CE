using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;

namespace NCWE.Core;

public sealed class NonPumpingSynchronizationContext : SynchronizationContext
{
	private readonly SynchronizationContext _inner;

	public static int Waits { get; private set; }

	public NonPumpingSynchronizationContext(SynchronizationContext inner)
	{
		_inner = inner;
		SetWaitNotificationRequired();
	}

	public static void InstallOnCurrentThread()
	{
		if (!(SynchronizationContext.Current is NonPumpingSynchronizationContext))
		{
			SynchronizationContext current = SynchronizationContext.Current;
			if (current != null)
			{
				SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext(current));
			}
		}
	}

	public override void Post(SendOrPostCallback d, object? state)
	{
		_inner.Post(d, state);
	}

	public override void Send(SendOrPostCallback d, object? state)
	{
		_inner.Send(d, state);
	}

	public override void OperationStarted()
	{
		_inner.OperationStarted();
	}

	public override void OperationCompleted()
	{
		_inner.OperationCompleted();
	}

	public override SynchronizationContext CreateCopy()
	{
		return new NonPumpingSynchronizationContext(_inner.CreateCopy());
	}

	public override int Wait(nint[] waitHandles, bool waitAll, int millisecondsTimeout)
	{
		Waits++;
		return (int)WaitForMultipleObjectsEx((uint)waitHandles.Length, waitHandles, waitAll, (uint)millisecondsTimeout, alertable: false);
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static uint WaitForMultipleObjectsEx(uint count, nint[] handles, [MarshalAs(UnmanagedType.Bool)] bool waitAll, uint milliseconds, [MarshalAs(UnmanagedType.Bool)] bool alertable)
	{
		int _alertable_native = (alertable ? 1 : 0);
		int _waitAll_native = (waitAll ? 1 : 0);
		uint result;
		int lastSystemError;
		fixed (nint* ptr = &ArrayMarshaller<nint, nint>.ManagedToUnmanagedIn.GetPinnableReference(handles))
		{
			void* _handles_native = ptr;
			Marshal.SetLastSystemError(0);
			result = __PInvoke(count, (nint*)_handles_native, _waitAll_native, milliseconds, _alertable_native);
			lastSystemError = Marshal.GetLastSystemError();
		}
		Marshal.SetLastPInvokeError(lastSystemError);
		return result;
		[DllImport("kernel32.dll", EntryPoint = "WaitForMultipleObjectsEx", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(uint __count_native, nint* __handles_native, int __waitAll_native, uint __milliseconds_native, int __alertable_native);
	}
}
