using System.Runtime.InteropServices;

namespace NCWE.Studio;

internal static class SystemMemory
{
	private struct MemoryStatus
	{
		public uint Length;

		public uint MemoryLoad;

		public ulong TotalPhysical;

		public ulong AvailablePhysical;

		public ulong TotalPageFile;

		public ulong AvailablePageFile;

		public ulong TotalVirtual;

		public ulong AvailableVirtual;

		public ulong AvailableExtendedVirtual;
	}

	private struct ProcessCounters
	{
		public uint Size;

		public uint PageFaultCount;

		public nuint PeakWorkingSetSize;

		public nuint WorkingSetSize;

		public nuint QuotaPeakPagedPoolUsage;

		public nuint QuotaPagedPoolUsage;

		public nuint QuotaPeakNonPagedPoolUsage;

		public nuint QuotaNonPagedPoolUsage;

		public nuint PagefileUsage;

		public nuint PeakPagefileUsage;

		public nuint PrivateUsage;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

	[DllImport("psapi.dll", SetLastError = true)]
	private static extern bool GetProcessMemoryInfo(nint process, ref ProcessCounters counters, uint size);

	[DllImport("kernel32.dll")]
	private static extern nint GetCurrentProcess();

	public static long PrivateBytes()
	{
		ProcessCounters counters = new ProcessCounters
		{
			Size = (uint)Marshal.SizeOf<ProcessCounters>()
		};
		if (!GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.Size))
		{
			return 0L;
		}
		return (long)counters.PrivateUsage;
	}

	public static double Load()
	{
		MemoryStatus status = new MemoryStatus
		{
			Length = (uint)Marshal.SizeOf<MemoryStatus>()
		};
		if (!GlobalMemoryStatusEx(ref status) || status.TotalPhysical == 0)
		{
			return 0.0;
		}
		return 1.0 - (double)status.AvailablePhysical / (double)status.TotalPhysical;
	}
}
