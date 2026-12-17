// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class CachedStreamingSource : IStreamingSource
{
	private readonly GameArchiveIndex _index;

	private readonly ConvertedMeshCache _cache;

	private readonly SnapshotCache? _sectors;

	private readonly bool _concurrent;

	private readonly long[] _ticks = new long[6];

	private readonly long[] _counts = new long[6];

	public static readonly string[] StepNames = new string[6] { "meshCacheRead", "meshDecode", "meshStore", "sectorCacheRead", "sectorDecode", "sectorStore" };

	private readonly SemaphoreSlim? _decodes;

	private static readonly ConcurrentDictionary<string, string> NodeTypes = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

	public long CacheHits => _cache.Hits + (_sectors?.Hits ?? 0);

	public long CacheMisses => _cache.Misses + (_sectors?.Misses ?? 0);

	public long CorruptEntries => _cache.CorruptEntries + (_sectors?.CorruptEntries ?? 0);

	public object Timings => StepNames.Select((string name, int i) => new
	{
		name = name,
		count = Interlocked.Read(in _counts[i]),
		totalMs = Math.Round(Stopwatch.GetElapsedTime(0L, Interlocked.Read(in _ticks[i])).TotalMilliseconds),
		avgMs = ((Interlocked.Read(in _counts[i]) == 0L) ? 0.0 : Math.Round(Stopwatch.GetElapsedTime(0L, Interlocked.Read(in _ticks[i])).TotalMilliseconds / (double)Interlocked.Read(in _counts[i]), 2))
	}).ToArray();

	public ConvertedMeshCache MeshCache => _cache;

	private void Time(int step, long started)
	{
		Interlocked.Add(ref _ticks[step], Stopwatch.GetTimestamp() - started);
		Interlocked.Increment(ref _counts[step]);
	}

	public CachedStreamingSource(GameArchiveIndex index, string directory, long diskBudget = 2147483648L, string? sectorDirectory = null, bool concurrent = false, int maximumDecodes = int.MaxValue)
	{
		_index = index;
		_cache = new ConvertedMeshCache(directory, diskBudget);
		_sectors = ((sectorDirectory == null) ? null : new SnapshotCache(sectorDirectory));
		_concurrent = concurrent;
		_decodes = ((maximumDecodes == int.MaxValue) ? null : new SemaphoreSlim(maximumDecodes, maximumDecodes));
	}

	public async Task<bool> WarmMeshAsync(ulong hash, long maximumBytes, CancellationToken cancellation)
	{
		if (_index.IsCustom(hash))
		{
			return false;
		}
		ResourceProvenance source = _index.Provenance(hash);
		if (source.Resolved && source.SourceBytes <= maximumBytes)
		{
			string entrySha = source.EntrySha1;
			if (entrySha != null && entrySha.Length == 40 && !_cache.Contains(source))
			{
				if (_decodes != null)
				{
					await _decodes.WaitAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
				}
				MeshAsset mesh;
				try
				{
					mesh = await _index.ReadMeshConcurrentAsync(hash, cancellation, maximumBytes, maximumBytes).ConfigureAwait(continueOnCapturedContext: false);
				}
				finally
				{
					_decodes?.Release();
				}
				await _cache.StoreAsync(source, mesh, cancellation).ConfigureAwait(continueOnCapturedContext: false);
				return true;
			}
		}
		return false;
	}

	public async Task<SectorSnapshot> ReadSectorAsync(ulong hash, long maximumSourceBytes, CancellationToken cancellation)
	{
		ResourceProvenance resourceProvenance = _index.Provenance(hash);
		object obj;
		if (_sectors != null)
		{
			string entrySha = resourceProvenance.EntrySha1;
			if (entrySha != null && entrySha.Length == 40)
			{
				obj = SnapshotCache.SectorKey(resourceProvenance);
				goto IL_0081;
			}
		}
		obj = null;
		goto IL_0081;
		IL_0081:
		string key = (string)obj;
		long started = Stopwatch.GetTimestamp();
		bool flag = key != null;
		SectorSnapshot sectorSnapshot = default;
		if (flag)
		{
			sectorSnapshot = await Task.Run(() =>
			{
				SectorSnapshot sectorSnapshot4 = _sectors.Read<SectorSnapshot>(key);
				return ((object)sectorSnapshot4 == null) ? null : Canonicalize(sectorSnapshot4);
			}, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			flag = (object)sectorSnapshot != null;
		}
		if (flag && sectorSnapshot.Resource.Hash == hash)
		{
			Time(3, started);
			return sectorSnapshot;
		}
		if (_decodes != null)
		{
			await _decodes.WaitAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
		}
		started = Stopwatch.GetTimestamp();
		SectorSnapshot sectorSnapshot3;
		try
		{
			SectorSnapshot sectorSnapshot2 = ((!_concurrent) ? (await _index.LoadSectorAsync(hash, cancellation, maximumSourceBytes).ConfigureAwait(continueOnCapturedContext: false)) : (await _index.ReadSectorConcurrentAsync(hash, cancellation, maximumSourceBytes).ConfigureAwait(continueOnCapturedContext: false)));
			sectorSnapshot3 = sectorSnapshot2;
		}
		finally
		{
			_decodes?.Release();
		}
		Time(4, started);
		started = Stopwatch.GetTimestamp();
		if (key != null)
		{
			_sectors.Store(key, sectorSnapshot3);
		}
		Time(5, started);
		return sectorSnapshot3;
	}

	public static SectorSnapshot Canonicalize(SectorSnapshot sector)
	{
		ResourceIdentity resource = sector.Resource;
		Dictionary<(ulong, string), MeshReference> dictionary = new Dictionary<(ulong, string), MeshReference>();
		ImmutableArray<SourcePlacement>.Builder builder = ImmutableArray.CreateBuilder<SourcePlacement>(sector.Placements.Length);
		foreach (SourcePlacement placement in sector.Placements)
		{
			SourceAnchor source = placement.Source with
			{
				Sector = ((placement.Source.Sector == resource) ? resource : placement.Source.Sector),
				NodeType = NodeTypes.GetOrAdd(placement.Source.NodeType, placement.Source.NodeType)
			};
			MeshReference meshReference = placement.Mesh;
			if ((object)meshReference != null)
			{
				if (dictionary.TryGetValue((meshReference.Hash, meshReference.Appearance), out var value) && value == meshReference)
				{
					meshReference = value;
				}
				else
				{
					dictionary[(meshReference.Hash, meshReference.Appearance)] = meshReference;
				}
			}
			builder.Add(placement with
			{
				Source = source,
				Mesh = meshReference
			});
		}
		Dictionary<string, string> nodeNames = new Dictionary<string, string>(StringComparer.Ordinal);
		ImmutableArray<CollisionActorRecord> immutableArray = (sector.CollisionActors.IsDefaultOrEmpty ? sector.CollisionActors : sector.CollisionActors.Select((CollisionActorRecord a) =>
		{
			string node2;
			if (!nodeNames.TryGetValue(a.Node, out string value2))
			{
				string text = (nodeNames[a.Node] = a.Node);
				node2 = text;
			}
			else
			{
				node2 = value2;
			}
			CollisionActorRecord collisionActorRecord =  a with
			{
				Node = node2
			};
			return collisionActorRecord;
		}).ToImmutableArray());
		return sector with
		{
			Placements = builder.MoveToImmutable(),
			CollisionActors = (immutableArray.IsDefault ? ImmutableArray<CollisionActorRecord>.Empty : immutableArray)
		};
	}

	public async Task<MeshAsset> ReadMeshAsync(ulong hash, long maximumMeshBytes, long maximumSourceBytes, CancellationToken cancellation)
	{
		if (_index.IsCustom(hash))
		{
			return await _index.ReadMeshConcurrentAsync(hash, cancellation, long.MaxValue, 268435456L).ConfigureAwait(continueOnCapturedContext: false);
		}
		ResourceProvenance source = _index.Provenance(hash);
		if (!source.Resolved)
		{
			throw new FileNotFoundException($"Mesh {hash} is missing from the selected archive profile.");
		}
		if (source.SourceBytes > maximumSourceBytes)
		{
			throw new NotSupportedException("Mesh exceeds the configured source budget.");
		}
		long started = Stopwatch.GetTimestamp();
		MeshAsset meshAsset = await _cache.ReadAsync(source, maximumMeshBytes, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		Time(0, started);
		if ((object)meshAsset != null)
		{
			return meshAsset;
		}
		if (_decodes != null)
		{
			await _decodes.WaitAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
		}
		started = Stopwatch.GetTimestamp();
		MeshAsset mesh;
		try
		{
			MeshAsset meshAsset2 = ((!_concurrent) ? (await _index.LoadMeshAsync(hash, cancellation, maximumMeshBytes, maximumSourceBytes).ConfigureAwait(continueOnCapturedContext: false)) : (await _index.ReadMeshConcurrentAsync(hash, cancellation, maximumMeshBytes, maximumSourceBytes).ConfigureAwait(continueOnCapturedContext: false)));
			mesh = meshAsset2;
		}
		finally
		{
			_decodes?.Release();
		}
		Time(1, started);
		started = Stopwatch.GetTimestamp();
		await _cache.StoreAsync(source, mesh, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		Time(2, started);
		return mesh;
	}
}
