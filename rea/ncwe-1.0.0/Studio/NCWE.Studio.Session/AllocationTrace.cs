using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Threading;

namespace NCWE.Studio.Session;

internal sealed class AllocationTrace : EventListener
{
	private static AllocationTrace? _instance;

	private readonly ConcurrentDictionary<(string Type, int Kind), long[]> _types = new ConcurrentDictionary<(string, int), long[]>();

	public static void StartIfRequested()
	{
		if (Environment.GetEnvironmentVariable("NCWE_ALLOC_TRACE") == "1" && _instance == null)
		{
			_instance = new AllocationTrace();
		}
	}

	protected override void OnEventSourceCreated(EventSource source)
	{
		if (source.Name == "Microsoft-Windows-DotNETRuntime")
		{
			EnableEvents(source, EventLevel.Verbose, (EventKeywords)1L);
		}
	}

	protected override void OnEventWritten(EventWrittenEventArgs e)
	{
		if (e.EventName == null || !e.EventName.StartsWith("GCAllocationTick", StringComparison.Ordinal) || e.Payload == null || e.PayloadNames == null)
		{
			return;
		}
		string item = "?";
		int item2 = 0;
		long num = 0L;
		for (int i = 0; i < e.PayloadNames.Count; i++)
		{
			switch (e.PayloadNames[i])
			{
			case "TypeName":
				item = (e.Payload[i] as string) ?? "?";
				break;
			case "AllocationKind":
				item2 = Convert.ToInt32(e.Payload[i]);
				break;
			case "AllocationAmount64":
				num = Convert.ToInt64(e.Payload[i]);
				break;
			case "AllocationAmount":
				if (num == 0L)
				{
					num = Convert.ToInt64(e.Payload[i]);
				}
				break;
			}
		}
		long[] orAdd = _types.GetOrAdd((item, item2), ((string Type, int Kind) _) => new long[2]);
		Interlocked.Add(ref orAdd[0], num);
		Interlocked.Increment(ref orAdd[1]);
	}

	public static object? Snapshot(bool reset)
	{
		AllocationTrace instance = _instance;
		if (instance == null)
		{
			return null;
		}
		var result = (from t in instance._types.Select((KeyValuePair<(string Type, int Kind), long[]> t) =>
			{
				string item = t.Key.Type;
				return new
				{
					type = item,
					kind = t.Key.Kind switch
					{
						1 => "large", 
						2 => "pinned", 
						_ => "small", 
					},
					mb = Math.Round((double)t.Value[0] / 1048576.0, 1),
					ticks = t.Value[1]
				};
			})
			orderby t.mb descending
			select t).Take(40).ToArray();
		if (reset)
		{
			instance._types.Clear();
		}
		return result;
	}
}
