using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Threading;

namespace NCWE.Studio.Session;

internal sealed class GcWatch : EventListener
{
	public sealed record Pause(double At, double Milliseconds, double SuspendMilliseconds, double CollectMilliseconds, int Generation, string Kind, string Reason, double PromotedMb, double FromStacksMb, double FromHandlesMb, double FromOlderMb, double FromFinalizersMb, double FromDependentMb, double Survived0Mb, double Survived1Mb, double Survived2Mb, double SurvivedLargeMb, long Handles, long Pinned, double BeforeMilliseconds, double AfterMilliseconds, int Collections);

	private static GcWatch? _instance;

	private static long _startedAt;

	private static long _backgroundCount = -1L;

	private static long _completedTicks;

	private static int _collections;

	private static int _oldestSeen = GC.CollectionCount(2);

	private static long _backgroundSeen = GC.GetGCMemoryInfo(GCKind.Background).Index;

	private static bool _runningNow;

	private static long _runningSince;

	private static long _blockingSeen = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;

	private static readonly Dictionary<(int Depth, int Type, int Reason), int> Reasons = new Dictionary<(int, int, int), int>();

	private static readonly string[] ReasonNames = new string[18]
	{
		"small allocations", "induced", "low memory", "empty", "large allocations", "out of space (small)", "out of space (large)", "induced, not forced", "stress", "low memory, blocking",
		"induced, compacting", "low memory (host)", "provisional mode", "low memory (host, blocking)", "background tuning (small)", "background tuning (large)", "background stepping", "induced, aggressive"
	};

	private static int _pauseCollections;

	private static readonly long[] _survived = new long[4];

	private static long _handles;

	private static long _pinned;

	private static readonly List<Pause> Pauses = new List<Pause>();

	private static long _suspendBegin;

	private static long _suspendEnd;

	private static long _collectBegin;

	private static long _collectEnd;

	private static int _pauseDepth = -1;

	private static int _pauseType = -1;

	private static int _pauseReason = -1;

	private static long _promoted;

	private static readonly long[] _byRoot = new long[8];

	private static readonly long Origin = DateTime.UtcNow.Ticks;

	public static bool BackgroundRunning => Volatile.Read(in _startedAt) != 0;

	public static int BackgroundCollections => Volatile.Read(in _collections);

	public static double BackgroundMilliseconds
	{
		get
		{
			long num = Volatile.Read(in _startedAt);
			long num2 = Interlocked.Read(in _completedTicks);
			if (num != 0L)
			{
				num2 += Stopwatch.GetTimestamp() - num;
			}
			return (double)num2 * 1000.0 / (double)Stopwatch.Frequency;
		}
	}

	public static void Start()
	{
		if (_instance == null)
		{
			_instance = new GcWatch();
		}
	}

	public static bool BackgroundRunningNow()
	{
		int num = GC.CollectionCount(2);
		if (!_runningNow)
		{
			if (num == _oldestSeen)
			{
				return false;
			}
			_oldestSeen = num;
			long index = GC.GetGCMemoryInfo(GCKind.Background).Index;
			if (index != _backgroundSeen)
			{
				_backgroundSeen = index;
				return false;
			}
			long index2 = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
			if (index2 != _blockingSeen)
			{
				_blockingSeen = index2;
				return false;
			}
			_runningNow = true;
			_runningSince = Environment.TickCount64;
			return true;
		}
		long index3 = GC.GetGCMemoryInfo(GCKind.Background).Index;
		if (index3 != _backgroundSeen || Environment.TickCount64 - _runningSince > 5000)
		{
			_backgroundSeen = index3;
			_runningNow = false;
			_blockingSeen = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
		}
		return _runningNow;
	}

	public static object Summary(bool reset)
	{
		lock (Reasons)
		{
			var result = Reasons.OrderByDescending((KeyValuePair<(int Depth, int Type, int Reason), int> r) => r.Value).Select((KeyValuePair<(int Depth, int Type, int Reason), int> r) =>
			{
				int item = r.Key.Depth;
				return new
				{
					generation = item,
					kind = r.Key.Type switch
					{
						0 => "blocking", 
						1 => "background", 
						2 => "during background", 
						_ => "?", 
					},
					reason = ((r.Key.Reason >= 0 && r.Key.Reason < ReasonNames.Length) ? ReasonNames[r.Key.Reason] : r.Key.Reason.ToString()),
					count = r.Value
				};
			}).ToArray();
			if (reset)
			{
				Reasons.Clear();
			}
			return result;
		}
	}

	protected override void OnEventSourceCreated(EventSource source)
	{
		if (source.Name == "Microsoft-Windows-DotNETRuntime")
		{
			EnableEvents(source, EventLevel.Informational, (EventKeywords)1L);
		}
	}

	public static object LongestPauses(bool reset, int take = 12)
	{
		lock (Pauses)
		{
			Pause[] result = Pauses.OrderByDescending((Pause x) => x.Milliseconds).Take(take).ToArray();
			if (reset)
			{
				Pauses.Clear();
			}
			return result;
		}
	}

	private void Anatomy(string name, EventWrittenEventArgs e)
	{
		long ticks = e.TimeStamp.Ticks;
		if (name.StartsWith("GCSuspendEEBegin", StringComparison.Ordinal))
		{
			_suspendBegin = ticks;
			_suspendEnd = 0L;
			_collectBegin = (_collectEnd = 0L);
			_pauseDepth = -1;
			_promoted = 0L;
			_pauseCollections = 0;
			Array.Clear(_byRoot);
			Array.Clear(_survived);
		}
		else if (name.StartsWith("GCSuspendEEEnd", StringComparison.Ordinal))
		{
			_suspendEnd = ticks;
		}
		else if (name.StartsWith("GCStart", StringComparison.Ordinal))
		{
			if (_collectBegin == 0L)
			{
				_collectBegin = ticks;
			}
			_pauseCollections++;
			for (int i = 0; i < e.PayloadNames.Count; i++)
			{
				switch (e.PayloadNames[i])
				{
				case "Depth":
					if (_pauseDepth < 0)
					{
						_pauseDepth = Convert.ToInt32(e.Payload[i]);
					}
					break;
				case "Type":
					_pauseType = Convert.ToInt32(e.Payload[i]);
					break;
				case "Reason":
					_pauseReason = Convert.ToInt32(e.Payload[i]);
					break;
				}
			}
		}
		else if (name.StartsWith("GCEnd", StringComparison.Ordinal))
		{
			_collectEnd = ticks;
		}
		else if (name.StartsWith("GCHeapStats", StringComparison.Ordinal))
		{
			for (int j = 0; j < e.PayloadNames.Count; j++)
			{
				switch (e.PayloadNames[j])
				{
				case "TotalPromotedSize0":
					_survived[0] = Convert.ToInt64(e.Payload[j]);
					break;
				case "TotalPromotedSize1":
					_survived[1] = Convert.ToInt64(e.Payload[j]);
					break;
				case "TotalPromotedSize2":
					_survived[2] = Convert.ToInt64(e.Payload[j]);
					break;
				case "TotalPromotedSize3":
					_survived[3] = Convert.ToInt64(e.Payload[j]);
					break;
				case "GCHandleCount":
					_handles = Convert.ToInt64(e.Payload[j]);
					break;
				case "PinnedObjectCount":
					_pinned = Convert.ToInt64(e.Payload[j]);
					break;
				}
			}
		}
		else if (name.StartsWith("GCMarkWithType", StringComparison.Ordinal))
		{
			int num = -1;
			long num2 = 0L;
			for (int k = 0; k < e.PayloadNames.Count; k++)
			{
				string text = e.PayloadNames[k];
				if (!(text == "Type"))
				{
					if (text == "Promoted")
					{
						num2 = Convert.ToInt64(e.Payload[k]);
					}
				}
				else
				{
					num = Convert.ToInt32(e.Payload[k]);
				}
			}
			if (num >= 0 && num < _byRoot.Length)
			{
				_byRoot[num] += num2;
			}
			_promoted += num2;
		}
		else
		{
			if (!name.StartsWith("GCRestartEEEnd", StringComparison.Ordinal) || _suspendBegin == 0L)
			{
				return;
			}
			double num3 = (double)(ticks - _suspendBegin) / 10000.0;
			if (num3 >= 8.0 && _pauseDepth >= 0)
			{
				double at = Math.Round((double)(_suspendBegin - Origin) / 10000000.0, 2);
				double milliseconds = Math.Round(num3, 1);
				double suspendMilliseconds = Math.Round((_suspendEnd == 0L) ? 0.0 : ((double)(_suspendEnd - _suspendBegin) / 10000.0), 1);
				double collectMilliseconds = Math.Round((_collectBegin == 0L || _collectEnd == 0L) ? 0.0 : ((double)(_collectEnd - _collectBegin) / 10000.0), 1);
				int pauseDepth = _pauseDepth;
				Pause item = new Pause(at, milliseconds, suspendMilliseconds, collectMilliseconds, pauseDepth, _pauseType switch
				{
					0 => "blocking", 
					1 => "background", 
					2 => "during background", 
					_ => "?", 
				}, (_pauseReason >= 0 && _pauseReason < ReasonNames.Length) ? ReasonNames[_pauseReason] : _pauseReason.ToString(), Math.Round((double)_promoted / 1048576.0, 1), Math.Round((double)_byRoot[0] / 1048576.0, 1), Math.Round((double)_byRoot[2] / 1048576.0, 1), Math.Round((double)_byRoot[3] / 1048576.0, 1), Math.Round((double)_byRoot[1] / 1048576.0, 1), Math.Round((double)_byRoot[6] / 1048576.0, 1), Math.Round((double)_survived[0] / 1048576.0, 1), Math.Round((double)_survived[1] / 1048576.0, 1), Math.Round((double)_survived[2] / 1048576.0, 1), Math.Round((double)_survived[3] / 1048576.0, 1), _handles, _pinned, Math.Round((_collectBegin == 0L || _suspendEnd == 0L) ? 0.0 : ((double)(_collectBegin - _suspendEnd) / 10000.0), 1), Math.Round((_collectEnd == 0L) ? 0.0 : ((double)(ticks - _collectEnd) / 10000.0), 1), _pauseCollections);
				lock (Pauses)
				{
					Pauses.Add(item);
					if (Pauses.Count > 4096)
					{
						Pauses.RemoveRange(0, 2048);
					}
				}
			}
			_suspendBegin = 0L;
		}
	}

	protected override void OnEventWritten(EventWrittenEventArgs e)
	{
		string eventName = e.EventName;
		if (eventName == null || e.Payload == null || e.PayloadNames == null)
		{
			return;
		}
		Anatomy(eventName, e);
		bool flag = eventName.StartsWith("GCStart", StringComparison.Ordinal);
		if (!flag && !eventName.StartsWith("GCEnd", StringComparison.Ordinal))
		{
			return;
		}
		long num = -1L;
		int num2 = -1;
		int item = -1;
		int item2 = -1;
		for (int i = 0; i < e.PayloadNames.Count; i++)
		{
			switch (e.PayloadNames[i])
			{
			case "Count":
				num = Convert.ToInt64(e.Payload[i]);
				break;
			case "Type":
				num2 = Convert.ToInt32(e.Payload[i]);
				break;
			case "Depth":
				item = Convert.ToInt32(e.Payload[i]);
				break;
			case "Reason":
				item2 = Convert.ToInt32(e.Payload[i]);
				break;
			}
		}
		if (flag)
		{
			lock (Reasons)
			{
				(int, int, int) key = (item, num2, item2);
				Reasons[key] = Reasons.GetValueOrDefault(key) + 1;
			}
		}
		if (flag && num2 == 1)
		{
			_backgroundCount = num;
			Interlocked.Increment(ref _collections);
			Volatile.Write(ref _startedAt, Stopwatch.GetTimestamp());
		}
		else if (!flag && num == _backgroundCount)
		{
			long num3 = Volatile.Read(in _startedAt);
			if (num3 != 0L)
			{
				Interlocked.Add(ref _completedTicks, Math.Max(0L, Stopwatch.GetTimestamp() - num3));
				_backgroundCount = -1L;
				Volatile.Write(ref _startedAt, 0L);
			}
		}
	}
}
