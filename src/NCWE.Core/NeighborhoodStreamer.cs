// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Core;

public sealed class NeighborhoodStreamer
{
	private sealed class CachedMesh(MeshAsset asset, long used)
	{
		public long Used = used;

		public MeshAsset Asset { get; } = asset;

		public long Bytes { get; } = asset.CpuBytes;
	}

	private sealed record Work(bool Mesh, ulong Hash, long Allowance, CancellationTokenSource Cancellation, Task<Outcome> Task);

	private sealed record Outcome(SectorSnapshot? Sector = null, MeshAsset? Mesh = null, string? Error = null, bool Cancelled = false, (ulong Mesh, Bounds3 Box)[]? Summary = null, long DecodedBytes = 0L, ImmutableArray<VariantContent> Off = default(ImmutableArray<VariantContent>));

	private readonly IStreamingSource _source;

	private readonly Dictionary<ulong, SectorSnapshot> _sectors = new Dictionary<ulong, SectorSnapshot>();

	private readonly Dictionary<ulong, (ulong Mesh, Bounds3 Box)[]> _sectorMeshes = new Dictionary<ulong, (ulong, Bounds3)[]>();

	private readonly Dictionary<ulong, ImmutableArray<VariantContent>> _offByDefault = new Dictionary<ulong, ImmutableArray<VariantContent>>();

	private readonly Dictionary<ulong, CachedMesh> _cache = new Dictionary<ulong, CachedMesh>();

	private readonly Dictionary<(bool Mesh, ulong Hash), string> _errors = new Dictionary<(bool, ulong), string>();

	private ImmutableArray<StreamingDescriptor> _desired = ImmutableArray<StreamingDescriptor>.Empty;

	private readonly List<ulong> _wantedMeshes = new List<ulong>();

	private readonly HashSet<ulong> _wantedSet = new HashSet<ulong>();

	private readonly List<ulong> _pendingMeshes = new List<ulong>();

	private readonly Dictionary<(bool Mesh, ulong Hash), long> _budgetErrors = new Dictionary<(bool, ulong), long>();

	private Task? _stopTask;

	private readonly List<Work> _work = new List<Work>();

	private bool _stopped;

	private bool _preferMesh;

	private long _tick;

	private long _generation;

	private long _revision;

	private long _completed;

	private long _cancelled;

	private long _stale;

	private long _evicted;

	private long _sectorBytes;

	private Vector3 _position;

	private IReadOnlyCollection<ScenePlacement> _authored = Array.Empty<ScenePlacement>();

	private long _meshRevision;

	private long _meshBytes;

	private long _gpuRevision = -1L;

	private long _gpuReserved;

	private (long Tick, long Revision, int Work, int Pending, int Errors, StreamingMetrics Value)? _metrics;

	private bool _deferRefresh;

	private readonly Dictionary<ulong, double> _nearest = new Dictionary<ulong, double>();

	private (double Distance, ulong Mesh)[] _order = Array.Empty<(double, ulong)>();

	private long _nextPressureEviction;

	public StreamingBudgets Budgets { get; }

	public IReadOnlyDictionary<ulong, SectorSnapshot> Sectors => _sectors;

	public IEnumerable<VariantContent> OffByDefault => _offByDefault.Values.SelectMany((ImmutableArray<VariantContent> v) => v);

	public IReadOnlyDictionary<(bool Mesh, ulong Hash), string> Errors => _errors;

	public long Revision => _revision;

	public long MeshRevision => _meshRevision;

	public bool Stopped => _stopped;

	public bool HasActiveWork => _work.Count != 0;

	public IEnumerable<KeyValuePair<ulong, MeshAsset>> DrawableMeshes
	{
		get
		{
			long bytes = 0L;
			foreach (ulong wantedMesh in _wantedMeshes)
			{
				if (_cache.TryGetValue(wantedMesh, out CachedMesh value) && bytes + value.Bytes <= Budgets.GpuBytes)
				{
					bytes += value.Bytes;
					yield return new KeyValuePair<ulong, MeshAsset>(wantedMesh, value.Asset);
				}
			}
		}
	}

	private long SectorBytes => _sectorBytes;

	private long MeshBytes => _meshBytes;

	private long GpuReserved
	{
		get
		{
			if (_gpuRevision != _meshRevision)
			{
				long num = 0L;
				foreach (ulong wantedMesh in _wantedMeshes)
				{
					if (_cache.TryGetValue(wantedMesh, out CachedMesh value) && num + value.Bytes <= Budgets.GpuBytes)
					{
						num += value.Bytes;
					}
				}
				_gpuReserved = num;
				_gpuRevision = _meshRevision;
			}
			return _gpuReserved;
		}
	}

	private int MissingMeshes => Enumerable.Count(_wantedMeshes, (ulong h) => !_cache.ContainsKey(h) && !_errors.ContainsKey((true, h)));

	public StreamingMetrics Metrics
	{
		get
		{
			(long, long, int, int, int, StreamingMetrics)? metrics = _metrics;
			if (metrics.HasValue)
			{
				(long, long, int, int, int, StreamingMetrics) valueOrDefault = metrics.GetValueOrDefault();
				if (valueOrDefault.Item1 == _tick && valueOrDefault.Item2 == _revision && valueOrDefault.Item3 == _work.Count && valueOrDefault.Item4 == _pendingMeshes.Count && valueOrDefault.Item5 == _errors.Count)
				{
					return valueOrDefault.Item6;
				}
			}
			StreamingMetrics streamingMetrics = new StreamingMetrics(_revision, _generation, _desired.Length, _sectors.Count, _desired.Count((StreamingDescriptor d) => !_sectors.ContainsKey(d.Sector.Hash) && !_errors.ContainsKey((false, d.Sector.Hash))), _pendingMeshes.Count, Math.Max(0, MissingMeshes - _pendingMeshes.Count), _work.Count, SectorBytes, MeshBytes, (_work.Count == 0) ? 0 : Budgets.WorkerReservationBytes, GpuReserved, _cache.Count, _completed, _cancelled, _stale, _evicted, _errors.Count);
			_metrics = (_tick, _revision, _work.Count, _pendingMeshes.Count, _errors.Count, streamingMetrics);
			return streamingMetrics;
		}
	}

	public VariantSelection Variants { get; private set; } = VariantSelection.Default;

	private long InFlightMeshAllowance
	{
		get
		{
			long num = 0L;
			foreach (Work item in _work)
			{
				if (item.Mesh)
				{
					num += item.Allowance;
				}
			}
			return num;
		}
	}

	private long MeshAllowance => Math.Min(Budgets.MaximumMeshBytes, Math.Min(Budgets.CpuBytes - Budgets.WorkerReservationBytes - SectorBytes - MeshBytes - InFlightMeshAllowance, Budgets.GpuBytes - GpuReserved - InFlightMeshAllowance));

	public bool MemoryPressure { get; set; }

	public NeighborhoodStreamer(IStreamingSource source, StreamingBudgets budgets)
	{
		budgets.Validate();
		_source = source;
		Budgets = budgets;
	}

	public void SetDesired(IEnumerable<StreamingDescriptor> descriptors, Vector3 position, IReadOnlyCollection<ScenePlacement>? authored = null)
	{
		if (_stopped)
		{
			return;
		}
		ImmutableArray<StreamingDescriptor> immutableArray = descriptors.DistinctBy((StreamingDescriptor d) => d.Sector.Hash).Take(Budgets.MaximumSectors).ToImmutableArray();
		bool flag = !_desired.Select((StreamingDescriptor d) => d.Sector.Hash).SequenceEqual(immutableArray.Select((StreamingDescriptor d) => d.Sector.Hash));
		_position = position;
		_authored = authored ?? Array.Empty<ScenePlacement>();
		if (flag)
		{
			_generation++;
			_desired = immutableArray;
		}
		HashSet<ulong> wanted = _desired.Select((StreamingDescriptor d) => d.Sector.Hash).ToHashSet();
		ulong[] array = _sectors.Keys.Where((ulong h) => !wanted.Contains(h)).ToArray();
		foreach (ulong key in array)
		{
			_sectorBytes -= _sectors[key].EstimatedBytes;
			_sectors.Remove(key);
			_sectorMeshes.Remove(key);
			_revision++;
		}
		array = _offByDefault.Keys.Where((ulong h) => !wanted.Contains(h)).ToArray();
		foreach (ulong key2 in array)
		{
			_offByDefault.Remove(key2);
		}
		RefreshMeshRequests();
		(bool, ulong)[] array2 = _errors.Keys.Where(((bool Mesh, ulong Hash) k) => (!k.Mesh) ? (!wanted.Contains(k.Hash)) : (!_wantedSet.Contains(k.Hash))).ToArray();
		foreach ((bool, ulong) key3 in array2)
		{
			_errors.Remove(key3);
		}
		array2 = _budgetErrors.Keys.Where(((bool Mesh, ulong Hash) k) => !_errors.ContainsKey(k)).ToArray();
		foreach ((bool, ulong) key4 in array2)
		{
			_budgetErrors.Remove(key4);
		}
		RefreshAdmission();
		foreach (Work item in _work)
		{
			if (!Wanted(item))
			{
				item.Cancellation.Cancel();
			}
		}
	}

	public void Invalidate(ulong hash)
	{
		if (_cache.Remove(hash, out CachedMesh value))
		{
			_meshBytes -= value.Bytes;
		}
		_errors.Remove((true, hash));
		_budgetErrors.Remove((true, hash));
		foreach (Work item in _work)
		{
			if (item.Mesh && item.Hash == hash)
			{
				item.Cancellation.Cancel();
			}
		}
		_revision++;
		_meshRevision++;
		RefreshAdmission();
	}

	public bool SetVariants(VariantSelection selection)
	{
		if (_stopped || Variants.SameAs(selection))
		{
			return false;
		}
		Variants = selection;
		HashSet<ulong> hashSet = (from d in _desired
			where d.Variants.Length != 0 && (!_sectors.ContainsKey(d.Sector.Hash) || _offByDefault.ContainsKey(d.Sector.Hash))
			select d.Sector.Hash).ToHashSet();
		foreach (Work item in _work)
		{
			if (!item.Mesh && hashSet.Contains(item.Hash))
			{
				item.Cancellation.Cancel();
			}
		}
		ulong[] array = _sectors.Keys.Where(hashSet.Contains).ToArray();
		foreach (ulong key in array)
		{
			_sectorBytes -= _sectors[key].EstimatedBytes;
			_sectors.Remove(key);
			_sectorMeshes.Remove(key);
		}
		_generation++;
		_revision++;
		RefreshMeshRequests();
		RefreshAdmission();
		return true;
	}

	private bool Wanted(Work work)
	{
		if (!work.Mesh)
		{
			return _desired.Any((StreamingDescriptor d) => d.Sector.Hash == work.Hash);
		}
		return _wantedSet.Contains(work.Hash);
	}

	private void RefreshMeshRequests()
	{
		if (_deferRefresh)
		{
			return;
		}
		Dictionary<ulong, double> nearest = _nearest;
		nearest.Clear();
		ulong key;
		foreach (KeyValuePair<ulong, (ulong, Bounds3)[]> sectorMesh in _sectorMeshes)
		{
			sectorMesh.Deconstruct(out key, out var value);
			ulong key2 = key;
			(ulong, Bounds3)[] array = value;
			if (!_sectors.ContainsKey(key2))
			{
				continue;
			}
			value = array;
			for (int i = 0; i < value.Length; i++)
			{
				var (num, bounds) = value[i];
				if (num != 0L)
				{
					double num2 = SectorSpatialIndex.DistanceSquared(_position, bounds);
					ref double valueRefOrAddDefault = ref CollectionsMarshal.GetValueRefOrAddDefault(nearest, num, out var exists);
					if (!exists || num2 < valueRefOrAddDefault)
					{
						valueRefOrAddDefault = num2;
					}
				}
			}
		}
		foreach (ScenePlacement item3 in _authored)
		{
			MeshReference mesh = item3.Mesh;
			if ((object)mesh != null && mesh.Hash != 0L)
			{
				nearest[item3.Mesh.Hash] = -1.0;
			}
		}
		bool flag = nearest.Count == _wantedSet.Count;
		if (flag)
		{
			foreach (ulong key3 in nearest.Keys)
			{
				if (!_wantedSet.Contains(key3))
				{
					flag = false;
					break;
				}
			}
		}
		bool flag2 = false;
		if (flag)
		{
			foreach (ulong key4 in nearest.Keys)
			{
				if (!_cache.ContainsKey(key4) && !_errors.ContainsKey((true, key4)))
				{
					flag2 = true;
					break;
				}
			}
		}
		bool flag3 = _meshBytes > Budgets.GpuBytes;
		if (!flag | flag2 | flag3)
		{
			int count = nearest.Count;
			if (_order.Length < count)
			{
				_order = new (double, ulong)[Math.Max(count, _order.Length * 3 / 2)];
			}
			int num3 = 0;
			foreach (KeyValuePair<ulong, double> item4 in nearest)
			{
				item4.Deconstruct(out key, out var value2);
				ulong item = key;
				double item2 = value2;
				_order[num3++] = (Distance: item2, Mesh: item);
			}
			Array.Sort(_order, 0, count);
			bool flag4 = _wantedMeshes.Count != count;
			for (int j = 0; j < count; j++)
			{
				if (flag4)
				{
					break;
				}
				flag4 = _wantedMeshes[j] != _order[j].Mesh;
			}
			if (flag4)
			{
				_wantedMeshes.Clear();
				for (int k = 0; k < count; k++)
				{
					_wantedMeshes.Add(_order[k].Mesh);
				}
				if (!flag)
				{
					_wantedSet.Clear();
					_wantedSet.UnionWith(_wantedMeshes);
				}
				if (!flag | flag3)
				{
					_revision++;
					_meshRevision++;
				}
			}
		}
		foreach (ulong wantedMesh in _wantedMeshes)
		{
			if (_cache.TryGetValue(wantedMesh, out CachedMesh value3))
			{
				value3.Used = _tick;
			}
		}
		RefreshAdmission();
	}

	private void RefreshAdmission()
	{
		_pendingMeshes.Clear();
		foreach (ulong wantedMesh in _wantedMeshes)
		{
			if (!_cache.ContainsKey(wantedMesh) && !_errors.ContainsKey((true, wantedMesh)) && !InFlight(mesh: true, wantedMesh))
			{
				_pendingMeshes.Add(wantedMesh);
			}
			if (_pendingMeshes.Count == Budgets.MaximumPendingMeshes)
			{
				break;
			}
		}
	}

	private bool InFlight(bool mesh, ulong hash)
	{
		foreach (Work item in _work)
		{
			if (item.Mesh == mesh && item.Hash == hash)
			{
				return true;
			}
		}
		return false;
	}

	public void Advance()
	{
		if (_stopped)
		{
			return;
		}
		_tick++;
		_deferRefresh = true;
		bool flag = false;
		try
		{
			for (int i = 0; i < _work.Count; i++)
			{
				Work work = _work[i];
				if (work.Task.IsCompleted)
				{
					_work.RemoveAt(i--);
					flag |= !work.Mesh;
					Complete(work, work.Task.GetAwaiter().GetResult());
				}
			}
		}
		finally
		{
			_deferRefresh = false;
		}
		if (flag)
		{
			RefreshMeshRequests();
		}
		if (MemoryPressure && _tick >= _nextPressureEviction)
		{
			_nextPressureEviction = _tick + 240;
			EvictUnderPressure();
		}
		if (_work.Count >= Budgets.MaximumWorkers)
		{
			return;
		}
		EvictUnused(Budgets.MaximumMeshBytes + Budgets.MaximumSectorBytes);
		KeyValuePair<(bool, ulong), long>[] array = _budgetErrors.ToArray();
		for (int j = 0; j < array.Length; j++)
		{
			var (key, num2) = array[j];
			if ((key.Item1 ? MeshAllowance : (Budgets.CpuBytes - Budgets.WorkerReservationBytes - SectorBytes - MeshBytes)) > num2)
			{
				_budgetErrors.Remove(key);
				_errors.Remove(key);
			}
		}
		RefreshAdmission();
		int num3 = 0;
		while (_work.Count < Budgets.MaximumWorkers)
		{
			StreamingDescriptor streamingDescriptor = _desired.FirstOrDefault((StreamingDescriptor d) => !_sectors.ContainsKey(d.Sector.Hash) && !_errors.ContainsKey((false, d.Sector.Hash)) && !InFlight(mesh: false, d.Sector.Hash));
			ulong num4 = ((num3 < _pendingMeshes.Count) ? _pendingMeshes[num3] : 0);
			bool flag2 = num4 != 0L && (_preferMesh || (object)streamingDescriptor == null);
			if (!flag2 && (object)streamingDescriptor == null)
			{
				break;
			}
			long meshAllowance = MeshAllowance;
			if (flag2 && meshAllowance <= 0)
			{
				if (!_work.Any((Work w) => w.Mesh))
				{
					_errors[(true, num4)] = "CPU/GPU residency budget exhausted.";
					_budgetErrors[(true, num4)] = meshAllowance;
					RefreshAdmission();
					break;
				}
				if ((object)streamingDescriptor == null)
				{
					break;
				}
				flag2 = false;
			}
			ulong num5 = (flag2 ? num4 : streamingDescriptor.Sector.Hash);
			if (flag2)
			{
				num3++;
			}
			if (!flag2 && streamingDescriptor.Sector.SourceBytes > Budgets.MaximumSourceBytes)
			{
				_errors[(false, num5)] = "Sector source exceeds the configured per-resource limit.";
				continue;
			}
			CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
			_work.Add(new Work(flag2, num5, meshAllowance, cancellationTokenSource, Read(flag2, num5, meshAllowance, flag2 ? null : streamingDescriptor, Variants, cancellationTokenSource.Token)));
			_preferMesh = !flag2;
		}
	}

	private void Complete(Work work, Outcome result)
	{
		bool num = result.Cancelled || work.Cancellation.IsCancellationRequested;
		work.Cancellation.Dispose();
		if (num)
		{
			_cancelled++;
			return;
		}
		if (!Wanted(work))
		{
			_stale++;
			return;
		}
		if (result.Error != null)
		{
			_errors[(work.Mesh, work.Hash)] = result.Error;
			if (work.Mesh && work.Allowance < Budgets.MaximumMeshBytes)
			{
				_budgetErrors[(true, work.Hash)] = work.Allowance;
			}
			return;
		}
		SectorSnapshot sector = result.Sector;
		if ((object)sector != null)
		{
			if (result.DecodedBytes > Budgets.MaximumSectorBytes || SectorBytes + MeshBytes + result.DecodedBytes > Budgets.CpuBytes - Budgets.WorkerReservationBytes)
			{
				_errors[(false, work.Hash)] = "Sector metadata exceeds the resident CPU budget.";
				if (result.DecodedBytes <= Budgets.MaximumSectorBytes)
				{
					_budgetErrors[(false, work.Hash)] = Budgets.CpuBytes - Budgets.WorkerReservationBytes - SectorBytes - MeshBytes;
				}
				return;
			}
			_sectors[work.Hash] = sector;
			_completed++;
			_revision++;
			_sectorMeshes[work.Hash] = result.Summary ?? Summarize(sector);
			if (!result.Off.IsDefaultOrEmpty)
			{
				_offByDefault[work.Hash] = result.Off;
			}
			_sectorBytes += sector.EstimatedBytes;
			RefreshMeshRequests();
			return;
		}
		MeshAsset mesh = result.Mesh;
		if ((object)mesh == null)
		{
			return;
		}
		if (mesh.CpuBytes > Budgets.MaximumMeshBytes || SectorBytes + MeshBytes + mesh.CpuBytes > Budgets.CpuBytes - Budgets.WorkerReservationBytes || GpuReserved + mesh.CpuBytes > Budgets.GpuBytes)
		{
			_errors[(true, work.Hash)] = "Mesh exceeds remaining CPU/GPU residency budget.";
			if (mesh.CpuBytes <= Budgets.MaximumMeshBytes)
			{
				_budgetErrors[(true, work.Hash)] = MeshAllowance;
			}
			return;
		}
		if (_cache.TryGetValue(work.Hash, out CachedMesh value))
		{
			_meshBytes -= value.Bytes;
		}
		long gpuReserved = GpuReserved;
		_cache[work.Hash] = new CachedMesh(mesh, _tick);
		_meshBytes += mesh.CpuBytes;
		_completed++;
		_revision++;
		_meshRevision++;
		if (value == null)
		{
			_gpuReserved = gpuReserved + mesh.CpuBytes;
			_gpuRevision = _meshRevision;
		}
	}

	private async Task<Outcome> Read(bool mesh, ulong hash, long allowance, StreamingDescriptor? descriptor, VariantSelection variants, CancellationToken cancellation)
	{
		_ = 1;
		try
		{
			if (mesh)
			{
				return new Outcome(null, await _source.ReadMeshAsync(hash, allowance, Budgets.MaximumSourceBytes, cancellation).ConfigureAwait(continueOnCapturedContext: false), null, Cancelled: false, null, 0L);
			}
			SectorSnapshot sectorSnapshot = await _source.ReadSectorAsync(hash, Budgets.MaximumSourceBytes, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			SectorSnapshot sector = NeighborhoodPolicy.Variant(sectorSnapshot, descriptor, variants);
			(ulong, Bounds3)[] summary = Summarize(sector);
			return new Outcome(sector, null, null, Cancelled: false, summary, sectorSnapshot.EstimatedBytes, NeighborhoodPolicy.OffByDefault(sectorSnapshot, descriptor));
		}
		catch (OperationCanceledException)
		{
			return new Outcome(null, null, null, Cancelled: true, null, 0L);
		}
		catch (Exception ex2)
		{
			return new Outcome(null, null, ex2.Message, Cancelled: false, null, 0L);
		}
	}

	private static (ulong Mesh, Bounds3 Box)[] Summarize(SectorSnapshot sector)
	{
		Dictionary<ulong, (Vector3, Vector3)> dictionary = new Dictionary<ulong, (Vector3, Vector3)>();
		foreach (SourcePlacement placement in sector.Placements)
		{
			Vector3 position = placement.Transform.Position;
			foreach (MeshReference item in placement.Meshes())
			{
				dictionary[item.Hash] = (dictionary.TryGetValue(item.Hash, out var value) ? (Vector3.Min(value.Item1, position), Vector3.Max(value.Item2, position)) : (position, position));
			}
		}
		return dictionary.Select((KeyValuePair<ulong, (Vector3 Min, Vector3 Max)> b) => (Key: b.Key, new Bounds3(b.Value.Min, b.Value.Max))).ToArray();
	}

	private void EvictUnderPressure()
	{
		int num = 0;
		KeyValuePair<ulong, CachedMesh>[] array = (from e in _cache
			where !_wantedSet.Contains(e.Key) && e.Value.Used < _tick - 600
			orderby e.Value.Used
			select e).Take(4000).ToArray();
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			KeyValuePair<ulong, CachedMesh> keyValuePair = array[num2];
			_cache.Remove(keyValuePair.Key);
			_meshBytes -= keyValuePair.Value.Bytes;
			num++;
		}
		if (num != 0)
		{
			_evicted += num;
			_revision++;
		}
	}

	private void EvictUnused(long reserve)
	{
		long num = MeshBytes;
		if (num + SectorBytes + reserve <= Budgets.CpuBytes - Budgets.WorkerReservationBytes)
		{
			return;
		}
		HashSet<ulong> wanted = _wantedMeshes.ToHashSet();
		KeyValuePair<ulong, CachedMesh>[] array = (from e in _cache
			where !wanted.Contains(e.Key)
			orderby e.Value.Used
			select e).ToArray();
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			KeyValuePair<ulong, CachedMesh> keyValuePair = array[num2];
			if (num + SectorBytes + reserve > Budgets.CpuBytes - Budgets.WorkerReservationBytes)
			{
				_cache.Remove(keyValuePair.Key);
				num -= keyValuePair.Value.Bytes;
				_meshBytes -= keyValuePair.Value.Bytes;
				_evicted++;
				_revision++;
				_meshRevision++;
				continue;
			}
			break;
		}
	}

	public object Inspect()
	{
		ulong num = ((_pendingMeshes.Count > 0) ? _pendingMeshes[0] : 0);
		return new
		{
			stopped = _stopped,
			work = _work.Count,
			pending = _pendingMeshes.Count,
			wanted = _wantedMeshes.Count,
			first = num,
			firstCached = _cache.ContainsKey(num),
			firstError = _errors.ContainsKey((true, num)),
			allowance = MeshAllowance,
			gpuReserved = GpuReserved,
			meshBytes = MeshBytes,
			sectorBytes = SectorBytes,
			preferMesh = _preferMesh,
			errors = _errors.Select((KeyValuePair<(bool Mesh, ulong Hash), string> e) => $"{(e.Key.Mesh ? "mesh" : "sector")} {e.Key.Hash}: {e.Value}").ToArray()
		};
	}

	public Task StopAsync()
	{
		if (_stopTask != null)
		{
			return _stopTask;
		}
		_stopped = true;
		Work[] work = _work.ToArray();
		_work.Clear();
		_sectors.Clear();
		_sectorMeshes.Clear();
		_offByDefault.Clear();
		_cache.Clear();
		_meshBytes = 0L;
		_wantedMeshes.Clear();
		_wantedSet.Clear();
		_pendingMeshes.Clear();
		_errors.Clear();
		_budgetErrors.Clear();
		_sectorBytes = 0L;
		return _stopTask = FinishStop(work);
	}

	private static async Task FinishStop(Work[] work)
	{
		for (int i = 0; i < work.Length; i++)
		{
			work[i].Cancellation.Cancel();
		}
		foreach (Work w in work)
		{
			await w.Task.ConfigureAwait(continueOnCapturedContext: false);
			w.Cancellation.Dispose();
		}
	}
}
