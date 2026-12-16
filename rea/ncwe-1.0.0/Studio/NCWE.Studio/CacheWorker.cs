using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Formats;

namespace NCWE.Studio;

internal static class CacheWorker
{
	private static volatile string Phase = "convert";

	private static readonly object Output = new object();

	public static int Run(string[] args)
	{
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
		try
		{
			string game = Value("--game") ?? throw new ArgumentException("--game is required.");
			string fullPath = Path.GetFullPath(Value("--state-dir") ?? throw new ArgumentException("--state-dir is required."));
			float[] array = (from v in (Value("--center") ?? "0,0,0").Split(',')
				select float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
			float radius = float.Parse(Value("--radius") ?? "600", CultureInfo.InvariantCulture);
			int value = int.Parse(Value("--threads") ?? "4", CultureInfo.InvariantCulture);
			long diskBudget = long.Parse(Value("--disk-budget") ?? 4294967296L.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
			int num = int.Parse(Value("--parent") ?? "0", CultureInfo.InvariantCulture);
			try
			{
				Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception) ? true : false)
			{
			}
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
			if (num != 0)
			{
				WatchParent(num, cancellationTokenSource);
			}
			return RunAsync(game, fullPath, new Vector3(array[0], array[1], array[2]), radius, Math.Clamp(value, 1, 32), diskBudget, cancellationTokenSource.Token).GetAwaiter().GetResult();
		}
		catch (OperationCanceledException)
		{
			return 2;
		}
		catch (Exception ex3)
		{
			Report(new
			{
				error = ex3.Message
			});
			return 1;
		}
		string? Value(string key)
		{
			int num2 = Array.IndexOf(args, key);
			if (num2 < 0 || num2 + 1 >= args.Length)
			{
				return null;
			}
			return args[num2 + 1];
		}
	}

	private static async Task WatchParent(int pid, CancellationTokenSource stop)
	{
		try
		{
			using Process parent = Process.GetProcessById(pid);
			await parent.WaitForExitAsync(stop.Token);
		}
		catch (ArgumentException)
		{
		}
		catch (OperationCanceledException)
		{
			return;
		}
		stop.Cancel();
	}

	private static async Task WaitForMemory(CancellationToken cancellation)
	{
		if (!(SystemMemory.Load() <= 0.9))
		{
			Phase = "waiting-memory";
			while (SystemMemory.Load() > 0.85)
			{
				await Task.Delay(2000, cancellation);
			}
			Phase = "convert";
		}
	}

	private static void Report(object value)
	{
		lock (Output)
		{
			Console.Out.WriteLine(JsonSerializer.Serialize(value));
			Console.Out.Flush();
		}
	}

	private static async Task<int> RunAsync(string game, string state, Vector3 center, float radius, int threads, long diskBudget, CancellationToken cancellation)
	{
		Report(new
		{
			phase = "index"
		});
		using GameArchiveIndex index = new GameArchiveIndex(game, includeExpansion: true);
		await index.BuildAsync(null, cancellation);
		ArchiveResource archiveResource = index.Worlds.Single((ArchiveResource w) => w.Path.EndsWith("\\03_night_city.streamingworld", StringComparison.OrdinalIgnoreCase));
		string cache = Path.Combine(state, "Cache");
		SectorSpatialIndex sectorSpatialIndex = new SectorSpatialIndex((await index.LoadWorldCatalogCachedAsync(archiveResource.Hash, new SnapshotCache(Path.Combine(cache, "Catalog-v1")), null, cancellation)).Descriptors);
		CachedStreamingSource source = new CachedStreamingSource(index, Path.Combine(cache, "Meshes-v1"), diskBudget, Path.Combine(cache, "Sectors-v1"), concurrent: true);
		StreamingDescriptor[] targets = (from d in sectorSpatialIndex.Query(center, radius, 100000, NeighborhoodPolicy.SupportsRuntime).Candidates
			select (Descriptor: d, Distance: SectorSpatialIndex.DistanceSquared(center, d.GameBounds)) into t
			where t.Distance <= (double)radius * (double)radius
			orderby t.Distance, t.Descriptor.Level
			select t.Descriptor).DistinctBy((StreamingDescriptor d) => d.Sector.Hash).ToArray();
		int sectorsDone = 0;
		int meshesSeen = 0;
		int meshesConverted = 0;
		int failures = 0;
		ConcurrentDictionary<ulong, byte> seen = new ConcurrentDictionary<ulong, byte>();
		Stopwatch watch = Stopwatch.StartNew();
		using (new Timer((object? _) =>
		{
			Report(new
			{
				phase = Phase,
				sectorsDone = Volatile.Read(in sectorsDone),
				sectorsTotal = targets.Length,
				meshesSeen = Volatile.Read(in meshesSeen),
				meshesConverted = Volatile.Read(in meshesConverted),
				failures = Volatile.Read(in failures),
				seconds = Math.Round(watch.Elapsed.TotalSeconds, 1)
			});
		}, null, 0, 500))
		{
			await Parallel.ForEachAsync(targets, new ParallelOptions
			{
				MaxDegreeOfParallelism = threads,
				CancellationToken = cancellation
			}, async (StreamingDescriptor descriptor, CancellationToken token) =>
			{
				await WaitForMemory(token);
				try
				{
					SectorSnapshot sectorSnapshot = NeighborhoodPolicy.DefaultVariant(await source.ReadSectorAsync(descriptor.Sector.Hash, 100663296L, token), descriptor);
					foreach (MeshReference item in sectorSnapshot.Placements.SelectMany((SourcePlacement p) => p.Meshes()))
					{
						if (item.Hash != 0L && seen.TryAdd(item.Hash, 0))
						{
							Interlocked.Increment(ref meshesSeen);
							try
							{
								if (await source.WarmMeshAsync(item.Hash, 100663296L, token))
								{
									Interlocked.Increment(ref meshesConverted);
								}
							}
							catch (Exception ex) when (!(ex is OperationCanceledException))
							{
								Interlocked.Increment(ref failures);
							}
						}
					}
				}
				catch (Exception ex2) when (!(ex2 is OperationCanceledException))
				{
					Interlocked.Increment(ref failures);
				}
				Interlocked.Increment(ref sectorsDone);
			});
			Report(new
			{
				phase = "done",
				sectorsDone = sectorsDone,
				sectorsTotal = targets.Length,
				meshesSeen = meshesSeen,
				meshesConverted = meshesConverted,
				failures = failures,
				seconds = Math.Round(watch.Elapsed.TotalSeconds, 1)
			});
			return 0;
		}
	}
}
