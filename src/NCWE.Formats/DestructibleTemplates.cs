// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Text.Json;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

// What the game's own destructible node of a mesh holds (physics type, collision preset and masks, damage, break effect...).
// A project prop placed with Physics takes these from the game's node of the same mesh instead of inventing values.
public sealed record DestructibleTemplate
{
    public string SimulationType { get; init; } = "Dynamic";
    public bool IsDestructible { get; init; }
    public bool TurnDynamicOnImpulse { get; init; }
    public bool StartInactive { get; init; }
    public bool UseAggregate { get; init; }
    public bool EnableSelfCollisionInAggregate { get; init; }
    public bool IsWorkspot { get; init; }
    public string Preset { get; init; } = "World Dynamic";
    public ulong SimMask1 { get; init; }
    public ulong SimMask2 { get; init; }
    public ulong QueryMask1 { get; init; }
    public ulong QueryMask2 { get; init; }
    public float DamageThreshold { get; init; }
    public float DamageEndurance { get; init; }
    public float ImpulseToDamage { get; init; }
    public bool AccumulateDamage { get; init; }
    public string FracturingEffect { get; init; } = "";
    public ushort SystemsToNotifyFlags { get; init; }
    public int Count { get; init; }
}

public static class DestructibleTemplates
{
    // Generated from the game by GameArchiveIndex.ScanDestructibleTemplates; keyed by lower-case mesh depot path.
    private static readonly Lazy<Dictionary<string, DestructibleTemplate>> Table = new(() =>
    {
        using var stream = typeof(DestructibleTemplates).Assembly.GetManifestResourceStream("NCWE.Formats.Data.destructible-props.json");
        return stream is null ? new(StringComparer.OrdinalIgnoreCase)
            : new(JsonSerializer.Deserialize<Dictionary<string, DestructibleTemplate>>(stream) ?? [], StringComparer.OrdinalIgnoreCase);
    });
    public static DestructibleTemplate? For(string meshPath) => Table.Value.GetValueOrDefault(meshPath);
    public static int Count => Table.Value.Count;
}

public sealed partial class GameArchiveIndex
{
    // Scans every streaming sector for destructible mesh nodes and keeps, per mesh, the most common set of values.
    public Dictionary<string, DestructibleTemplate> ScanDestructibleTemplates(IProgress<string>? progress = null, CancellationToken cancellation = default)
    {
        var all = new ConcurrentBag<(string Mesh, DestructibleTemplate T)>();
        int done = 0, total = Sectors.Length;
        Parallel.ForEach(Sectors, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = cancellation }, sectorResource =>
        {
            try
            {
                var entry = EntryOrNull(sectorResource.Hash);
                if (entry is null) return;
                using var data = ExtractEntry(entry, default);
                using var reader = new CR2WReader(data);
                reader.ParsingError += SectorReader.TolerateSectorParsingError;
                if (reader.ReadFile(out var file) != EFileReadErrorCodes.NoError || file is null) return;
                using (file)
                {
                    if (file.RootChunk is not worldStreamingSector sector) return;
                    foreach (var handle in sector.Nodes)
                        if (handle.Chunk is worldInstancedDestructibleMeshNode d && d.Mesh.DepotPath.GetResolvedText() is { Length: > 0 } mesh)
                        {
                            var f = d.FilterData.Chunk;
                            all.Add((mesh.ToLowerInvariant(), new DestructibleTemplate
                            {
                                SimulationType = d.SimulationType.ToString(), IsDestructible = d.IsDestructible, TurnDynamicOnImpulse = d.TurnDynamicOnImpulse,
                                StartInactive = d.StartInactive, UseAggregate = d.UseAggregate, EnableSelfCollisionInAggregate = d.EnableSelfCollisionInAggregate,
                                IsWorkspot = d.IsWorkspot, Preset = f?.Preset.GetResolvedText() ?? "World Dynamic",
                                SimMask1 = f?.SimulationFilter.Mask1 ?? 0, SimMask2 = f?.SimulationFilter.Mask2 ?? 0,
                                QueryMask1 = f?.QueryFilter.Mask1 ?? 0, QueryMask2 = f?.QueryFilter.Mask2 ?? 0,
                                DamageThreshold = d.DamageThreshold, DamageEndurance = d.DamageEndurance, ImpulseToDamage = d.ImpulseToDamage,
                                AccumulateDamage = d.AccumulateDamage, FracturingEffect = d.FracturingEffect.DepotPath.GetResolvedText() ?? "",
                                SystemsToNotifyFlags = (ushort)d.SystemsToNotifyFlags
                            }));
                        }
                }
            }
            catch (Exception) when (!cancellation.IsCancellationRequested) { }
            int n = Interlocked.Increment(ref done);
            if (n % 500 == 0) progress?.Report($"{n}/{total} sectors, {all.Count} nodes");
        });
        return all.GroupBy(a => a.Mesh).ToDictionary(g => g.Key, g =>
            g.GroupBy(a => a.T with { Count = 0 }).OrderByDescending(x => x.Count()).First().Key with { Count = g.Count() });
    }
}
