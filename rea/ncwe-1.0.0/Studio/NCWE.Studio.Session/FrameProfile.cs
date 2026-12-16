using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Studio.Session;

internal static class FrameProfile
{
	private sealed class Stage
	{
		public double Sum;

		public double Max;

		public int Count;
	}

	public sealed record Hitch(double At, double IntervalMs, KeyValuePair<string, double>[] Stages, float[] Position, string Note);

	private static readonly Dictionary<string, Stage> Stages = new Dictionary<string, Stage>(StringComparer.Ordinal);

	private static readonly Dictionary<string, double> Frame = new Dictionary<string, double>(StringComparer.Ordinal);

	private static readonly List<Hitch> Long = new List<Hitch>();

	private static readonly List<float> Intervals = new List<float>();

	private static TimeSpan _pauses = GC.GetTotalPauseDuration();

	private static double _background;

	private static int _oldest = GC.CollectionCount(2);

	private const int MaximumHitches = 4000;

	private const int MaximumIntervals = 2000000;

	private static readonly HashSet<string> Totals = new HashSet<string>(StringComparer.Ordinal)
	{
		"frame", "interval", "tick", "scene", "plan", "attach", "publish", "gcPause", "gc.paused", "gc.eph",
		"gc.bg", "gc.full", "gc.background", "gc.gen2", "alloc.all", "alloc.ui", "pub.mb", "slots.mb", "slots.repack", "slots.fresh.k",
		"pub.n.sectors", "pub.n.dirty", "pub.n.redrawn", "pub.n.groups", "pub.n.sets", "pub.n.rest", "att.n.whole", "world.n.gone", "gc.full.load%", "gc.full.high%",
		"gc.full.heapMB", "gc.full.compacted", "gpu.scene", "gpu.frame", "cullpar"
	};

	public static double HitchMilliseconds { get; set; } = 25.0;

	public static void Record(string name, double milliseconds)
	{
		if (!Stages.TryGetValue(name, out Stage value))
		{
			value = (Stages[name] = new Stage());
		}
		value.Sum += milliseconds;
		value.Count++;
		if (milliseconds > value.Max)
		{
			value.Max = milliseconds;
		}
		Frame[name] = Frame.GetValueOrDefault(name) + milliseconds;
	}

	public static object Snapshot(bool reset)
	{
		var result = Stages.OrderBy((KeyValuePair<string, Stage> s) => s.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, Stage> s) => s.Key, (KeyValuePair<string, Stage> s) => new
		{
			avg = ((s.Value.Count == 0) ? 0.0 : Math.Round(s.Value.Sum / (double)s.Value.Count, 2)),
			max = Math.Round(s.Value.Max, 1),
			n = s.Value.Count
		});
		if (reset)
		{
			Stages.Clear();
		}
		return result;
	}

	public static void CloseFrame(double at, double intervalMs, Vector3 position, Func<string> note)
	{
		TimeSpan totalPauseDuration = GC.GetTotalPauseDuration();
		double totalMilliseconds = (totalPauseDuration - _pauses).TotalMilliseconds;
		_pauses = totalPauseDuration;
		double backgroundMilliseconds = GcWatch.BackgroundMilliseconds;
		double val = backgroundMilliseconds - _background;
		_background = backgroundMilliseconds;
		int num = GC.CollectionCount(2);
		int num2 = num - _oldest;
		_oldest = num;
		if (intervalMs > 0.0 && intervalMs < 60000.0)
		{
			if (Intervals.Count < 2000000)
			{
				Intervals.Add((float)intervalMs);
			}
			if (intervalMs >= HitchMilliseconds && Long.Count < 4000)
			{
				Frame["gc.paused"] = totalMilliseconds;
				Frame["gc.background"] = Math.Max(0.0, val);
				Frame["gc.gen2"] = num2;
				Frame["plan.set"] = Math.Max(0.0, Of("plan") - Of("plan.choose"));
				Frame["attach.sectors"] = Math.Max(0.0, Of("attach") - Of("att.assets") - Of("att.bend") - Of("att.setworld"));
				Frame["publish.other"] = Math.Max(0.0, Of("publish") - Of("pub.build") - Of("pub.groups"));
				Frame["tick.other"] = Math.Max(0.0, Of("tick") - Of("plan") - Of("advance") - Of("attach") - Of("publish"));
				Frame["scene.other"] = Math.Max(0.0, Of("scene") - Of("cull") - Of("submit"));
				Frame["outside"] = Math.Max(0.0, intervalMs - Frame.GetValueOrDefault("frame") - Frame.GetValueOrDefault("shell"));
				Long.Add(new Hitch(Math.Round(at, 3), Math.Round(intervalMs, 1), (from s in Frame
					where s.Value >= 0.3
					orderby s.Value descending
					select KeyValuePair.Create(s.Key, Math.Round(s.Value, 1))).ToArray(), new float[3]
				{
					MathF.Round(position.X, 1),
					MathF.Round(position.Y, 1),
					MathF.Round(position.Z, 1)
				}, note()));
			}
		}
		Frame.Clear();
		static double Of(string name)
		{
			return Frame.GetValueOrDefault(name);
		}
	}

	public static object Hitches(bool reset, int take)
	{
		float[] sorted = Intervals.Order().ToArray();
		var result = new
		{
			frames = sorted.Length,
			seconds = Math.Round(((IEnumerable<float>)sorted).Sum((Func<float, double>)((float v) => v)) / 1000.0, 2),
			threshold = HitchMilliseconds,
			p50 = P(0.5),
			p95 = P(0.95),
			p99 = P(0.99),
			p999 = P(0.999),
			max = ((sorted.Length == 0) ? 0.0 : Math.Round(sorted[^1], 1)),
			over = new
			{
				ms17 = Over(16.7),
				ms25 = Over(25.0),
				ms33 = Over(33.4),
				ms50 = Over(50.0),
				ms100 = Over(100.0),
				ms250 = Over(250.0),
				ms500 = Over(500.0)
			},
			lostMs = Math.Round(sorted.Where((float v) => (double)v >= HitchMilliseconds).Sum((float v) => (double)v - P(0.5)), 0),
			kept = Long.Count,
			hitches = (from h in Long.OrderByDescending((Hitch h) => h.IntervalMs).Take(take)
				select new
				{
					at = h.At,
					ms = h.IntervalMs,
					position = h.Position,
					note = h.Note,
					stages = h.Stages.ToDictionary((KeyValuePair<string, double> s) => s.Key, (KeyValuePair<string, double> s) => s.Value)
				}).ToArray(),
			timeline = Long.Select((Hitch h) => new object[3]
			{
				h.At,
				h.IntervalMs,
				Culprit(h)
			}).ToArray()
		};
		if (reset)
		{
			Long.Clear();
			Intervals.Clear();
		}
		return result;
		int Over(double ms)
		{
			int i = Array.BinarySearch(sorted, (float)ms);
			if (i < 0)
			{
				i = ~i;
			}
			else
			{
				for (; i < sorted.Length && (double)sorted[i] <= ms; i++)
				{
				}
			}
			return sorted.Length - i;
		}
		double P(double p)
		{
			if (sorted.Length != 0)
			{
				return Math.Round(sorted[(int)Math.Min(sorted.Length - 1, Math.Ceiling(p * (double)sorted.Length) - 1.0)], 2);
			}
			return 0.0;
		}
	}

	private static string Culprit(Hitch h)
	{
		if (h.Stages.FirstOrDefault((KeyValuePair<string, double> s) => s.Key == "gc.paused").Value >= h.IntervalMs * 0.5)
		{
			return "gc";
		}
		KeyValuePair<string, double>[] stages = h.Stages;
		for (int num = 0; num < stages.Length; num++)
		{
			var (text2, _) = stages[num];
			if (!Totals.Contains(text2))
			{
				return text2;
			}
		}
		if (h.Stages.Length == 0)
		{
			return "";
		}
		return h.Stages[0].Key;
	}
}
