using System;
using NCWE.Studio.Session;

namespace NCWE.Studio.Viewport;

internal static class GcPauses
{
	internal sealed class Kind(GCKind kind, string name)
	{
		public long LastIndex = -1L;

		public int Count;

		public double TotalMs;

		public double MaxMs;

		public GCKind Value { get; } = kind;

		public string Name { get; } = name;
	}

	public static readonly Kind Ephemeral = new Kind(GCKind.Ephemeral, "gc.eph");

	public static readonly Kind Background = new Kind(GCKind.Background, "gc.bg");

	public static readonly Kind Blocking = new Kind(GCKind.FullBlocking, "gc.full");

	public static readonly Kind[] All = new Kind[3] { Ephemeral, Background, Blocking };

	private static int _collections = -1;

	public static void Poll()
	{
		int num = GC.CollectionCount(0);
		if (num != _collections)
		{
			bool first = _collections < 0;
			_collections = num;
			Check(Ephemeral, first);
			Check(Background, first);
			Check(Blocking, first);
		}
	}

	private static void Check(Kind kind, bool first)
	{
		GCMemoryInfo gCMemoryInfo = GC.GetGCMemoryInfo(kind.Value);
		if (gCMemoryInfo.Index == kind.LastIndex)
		{
			return;
		}
		kind.LastIndex = gCMemoryInfo.Index;
		if (!first && gCMemoryInfo.Index != 0L)
		{
			double num = 0.0;
			ReadOnlySpan<TimeSpan> pauseDurations = gCMemoryInfo.PauseDurations;
			for (int i = 0; i < pauseDurations.Length; i++)
			{
				TimeSpan timeSpan = pauseDurations[i];
				num += timeSpan.TotalMilliseconds;
			}
			kind.Count++;
			kind.TotalMs += num;
			kind.MaxMs = Math.Max(kind.MaxMs, num);
			FrameProfile.Record(kind.Name, num);
			if (kind == Blocking && gCMemoryInfo.TotalAvailableMemoryBytes > 0)
			{
				FrameProfile.Record("gc.full.load%", 100.0 * (double)gCMemoryInfo.MemoryLoadBytes / (double)gCMemoryInfo.TotalAvailableMemoryBytes);
				FrameProfile.Record("gc.full.high%", 100.0 * (double)gCMemoryInfo.HighMemoryLoadThresholdBytes / (double)gCMemoryInfo.TotalAvailableMemoryBytes);
				FrameProfile.Record("gc.full.heapMB", (double)gCMemoryInfo.HeapSizeBytes / 1048576.0);
				FrameProfile.Record("gc.full.compacted", gCMemoryInfo.Compacted ? 1 : 0);
			}
		}
	}
}
