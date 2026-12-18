using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace NCWE.Studio.Session;

internal static class StallDump
{
	private static long _frame = Stopwatch.GetTimestamp();

	private static volatile bool _inside;

	private static Thread? _watch;

	private static readonly bool Inside;

	public static void FrameStarted()
	{
		_inside = true;
		Volatile.Write(ref _frame, Stopwatch.GetTimestamp());
	}

	public static void FrameEnded()
	{
		Volatile.Write(ref _frame, Stopwatch.GetTimestamp());
		_inside = false;
	}

	public static void StartIfRequested()
	{
		if (_watch != null)
		{
			return;
		}
		string folder = Environment.GetEnvironmentVariable("NCWE_STALL_DUMP");
		if (folder != null && folder.Length > 0)
		{
			int threshold = ((int.TryParse(Environment.GetEnvironmentVariable("NCWE_STALL_DUMP_MS"), out var result) && result > 0) ? result : 150);
			Directory.CreateDirectory(folder);
			_watch = new Thread(() =>
			{
				Watch(folder, threshold);
			})
			{
				IsBackground = true,
				Name = "NCWE stall watch"
			};
			_watch.Start();
		}
	}

	private static void Watch(string folder, int threshold)
	{
		int num = 0;
		long num2 = 0L;
		Thread.Sleep(1000 * ((int.TryParse(Environment.GetEnvironmentVariable("NCWE_STALL_DUMP_AFTER"), out var result) && result >= 0) ? result : 30));
		while (num < 6)
		{
			Thread.Sleep(15);
			long num3 = Volatile.Read(in _frame);
			double totalMilliseconds = Stopwatch.GetElapsedTime(num3).TotalMilliseconds;
			if (totalMilliseconds < (double)threshold || num3 == num2 || _inside != Inside)
			{
				continue;
			}
			num2 = num3;
			string path = Path.Combine(folder, $"stall-{++num}-{(int)totalMilliseconds}ms-{(GcWatch.BackgroundRunning ? "bgc" : "nobgc")}.dmp");
			try
			{
				using FileStream fileStream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
				using Process process = Process.GetCurrentProcess();
				MiniDumpWriteDump(process.Handle, (uint)process.Id, fileStream.SafeFileHandle.DangerousGetHandle(), 4096u, 0, 0, 0);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) ? true : false)
			{
				App.TraceLine("Stall dump: " + ex.Message);
			}
		}
	}

	[LibraryImport("dbghelp.dll", SetLastError = true)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool MiniDumpWriteDump(nint process, uint processId, nint file, uint type, nint exception, nint userStream, nint callback)
	{
		Marshal.SetLastSystemError(0);
		int num = __PInvoke(process, processId, file, type, exception, userStream, callback);
		int lastSystemError = Marshal.GetLastSystemError();
		bool result = num != 0;
		Marshal.SetLastPInvokeError(lastSystemError);
		return result;
		[DllImport("dbghelp.dll", EntryPoint = "MiniDumpWriteDump", ExactSpelling = true)]
		static extern int __PInvoke(nint __process_native, uint __processId_native, nint __file_native, uint __type_native, nint __exception_native, nint __userStream_native, nint __callback_native);
	}

	static StallDump()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("NCWE_STALL_DUMP_INSIDE");
		Inside = environmentVariable != null && environmentVariable.Length > 0;
	}
}
