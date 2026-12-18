using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using NCWE.Render;
using NCWE.Studio.Session;

namespace NCWE.Studio.Viewport;

internal sealed class RouteProfiler
{
	private readonly Vector3[] _points;

	private readonly float _speed;

	private int _leg;

	private float _along;

	private readonly List<double> _intervals = new List<double>();

	private readonly List<double> _cpu = new List<double>();

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private double _last = -1.0;

	private double _distance;

	private long _peakPrivate;

	private long _peakManaged;

	private long _peakGpu;

	private long _peakStreamCpu;

	private long _peakCommitted;

	private double _peakLoad;

	private int _peakPending;

	private int _peakDeferred;

	private int _peakSectors;

	private int _peakVisible;

	private readonly TimeSpan _pauseAtStart = GC.GetTotalPauseDuration();

	private readonly int _gen2AtStart = GC.CollectionCount(2);

	private readonly int _gen1AtStart = GC.CollectionCount(1);

	private readonly int _gen0AtStart = GC.CollectionCount(0);

	private readonly long _allocatedAtStart = GC.GetTotalAllocatedBytes();

	private readonly (int Count, double Ms)[] _gcAtStart = new (int, double)[3]
	{
		(GcPauses.Ephemeral.Count, GcPauses.Ephemeral.TotalMs),
		(GcPauses.Background.Count, GcPauses.Background.TotalMs),
		(GcPauses.Blocking.Count, GcPauses.Blocking.TotalMs)
	};

	private readonly double[] _gcMax = new double[3];

	private readonly double[] _gcSeen = new double[3];

	private int _sampleCountdown;

	private readonly float _sweep;

	private readonly float _period;

	private readonly float _pitch;

	private float _time;

	public bool Done { get; private set; }

	public double Progress
	{
		get
		{
			if (_points.Length >= 2)
			{
				return ((double)_leg + (double)_along / (double)Math.Max(0.001f, Vector3.Distance(_points[Math.Min(_leg, _points.Length - 2)], _points[Math.Min(_leg + 1, _points.Length - 1)]))) / (double)(_points.Length - 1);
			}
			return 1.0;
		}
	}

	public RouteProfiler(IEnumerable<Vector3> gamePoints, float speed, float sweep = 0f, float period = 6f, float pitch = 0.25f)
	{
		_points = gamePoints.Select(Coordinates.GameToView).ToArray();
		_speed = speed;
		_sweep = sweep;
		_period = Math.Max(0.5f, period);
		_pitch = pitch;
		if (_points.Length < 2)
		{
			throw new ArgumentException("A route needs at least two points.");
		}
	}

	public void Step(SceneCamera camera, float dt)
	{
		if (Done)
		{
			return;
		}
		float num = _speed * dt;
		_distance += num;
		_time += dt;
		while (num > 0f && _leg < _points.Length - 1)
		{
			Vector3 value = _points[_leg];
			Vector3 value2 = _points[_leg + 1];
			float num2 = Vector3.Distance(value, value2) - _along;
			if (num < num2)
			{
				_along += num;
				num = 0f;
			}
			else
			{
				num -= num2;
				_leg++;
				_along = 0f;
			}
		}
		if (_leg >= _points.Length - 1)
		{
			Done = true;
			camera.SetEye(_points[^1]);
			return;
		}
		Vector3 vector = _points[_leg];
		Vector3 vector2 = Vector3.Normalize(_points[_leg + 1] - vector);
		camera.SetEye(vector + vector2 * _along);
		camera.Yaw = MathF.Atan2(0f - vector2.X, 0f - vector2.Z) + _sweep * MathF.Sin(_time * ((float)Math.PI * 2f) / _period);
		camera.Pitch = _pitch;
	}

	public void Record(double cpuMs, D3DRenderer renderer, StudioSession session)
	{
		double totalMilliseconds = _clock.Elapsed.TotalMilliseconds;
		if (_last >= 0.0)
		{
			_intervals.Add(totalMilliseconds - _last);
		}
		_last = totalMilliseconds;
		_cpu.Add(cpuMs);
		_peakGpu = Math.Max(_peakGpu, renderer.MeshGpuBytes);
		_peakVisible = Math.Max(_peakVisible, renderer.VisiblePlacements);
		if (_sampleCountdown % 6 == 1)
		{
			StreamingMetrics streamMetrics = session.StreamMetrics;
			if ((object)streamMetrics != null)
			{
				_peakPending = Math.Max(_peakPending, streamMetrics.PendingMeshes);
				_peakDeferred = Math.Max(_peakDeferred, streamMetrics.DeferredMeshes);
				_peakSectors = Math.Max(_peakSectors, streamMetrics.ResidentSectors);
				_peakStreamCpu = Math.Max(_peakStreamCpu, streamMetrics.SectorBytes + streamMetrics.MeshBytes + streamMetrics.WorkerReservedBytes);
			}
		}
		GcPauses.Kind[] all = GcPauses.All;
		for (int i = 0; i < 3; i++)
		{
			double num = all[i].TotalMs - _gcAtStart[i].Ms;
			_gcMax[i] = Math.Max(_gcMax[i], num - _gcSeen[i]);
			_gcSeen[i] = num;
		}
		if (--_sampleCountdown <= 0)
		{
			_sampleCountdown = 30;
			_peakPrivate = Math.Max(_peakPrivate, SystemMemory.PrivateBytes());
			_peakManaged = Math.Max(_peakManaged, GC.GetTotalMemory(forceFullCollection: false));
			GCMemoryInfo gCMemoryInfo = GC.GetGCMemoryInfo();
			_peakCommitted = Math.Max(_peakCommitted, gCMemoryInfo.TotalCommittedBytes);
			if (gCMemoryInfo.TotalAvailableMemoryBytes > 0)
			{
				_peakLoad = Math.Max(_peakLoad, 100.0 * (double)gCMemoryInfo.MemoryLoadBytes / (double)gCMemoryInfo.TotalAvailableMemoryBytes);
			}
		}
	}

	public RouteReport Report(D3DRenderer renderer, StudioSession session, int width, int height)
	{
		return new RouteReport(Statistics(_intervals), Statistics(_cpu), _distance, _peakPrivate, _peakManaged, _peakGpu, _peakStreamCpu, _peakPending, _peakDeferred, _peakSectors, session.CacheHits, (GC.GetTotalPauseDuration() - _pauseAtStart).TotalMilliseconds, GC.CollectionCount(2) - _gen2AtStart, _peakVisible, renderer.AdapterName, width, height, new GcBreakdown(GcPauses.Ephemeral.Count - _gcAtStart[0].Count, GcPauses.Ephemeral.TotalMs - _gcAtStart[0].Ms, _gcMax[0], GcPauses.Background.Count - _gcAtStart[1].Count, GcPauses.Background.TotalMs - _gcAtStart[1].Ms, _gcMax[1], GcPauses.Blocking.Count - _gcAtStart[2].Count, GcPauses.Blocking.TotalMs - _gcAtStart[2].Ms, _gcMax[2], GC.CollectionCount(0) - _gen0AtStart, GC.CollectionCount(1) - _gen1AtStart), (double)(GC.GetTotalAllocatedBytes() - _allocatedAtStart) / 1048576.0, _peakCommitted, Math.Round(_peakLoad, 1), AllocationTrace.Snapshot(reset: false));
	}

	private static FrameStatistics Statistics(List<double> values)
	{
		if (values.Count == 0)
		{
			return new FrameStatistics(0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0, 0, 0);
		}
		double[] sorted = values.Order().ToArray();
		return new FrameStatistics(sorted.Length, values.Sum() / 1000.0, values.Average(), P(0.5), P(0.95), P(0.99), sorted[^1], Enumerable.Count(values, (double v) => v > 33.4), Enumerable.Count(values, (double v) => v > 50.0), Enumerable.Count(values, (double v) => v > 100.0));
		double P(double p)
		{
			return sorted[(int)Math.Min(sorted.Length - 1, Math.Ceiling(p * (double)sorted.Length) - 1.0)];
		}
	}
}
