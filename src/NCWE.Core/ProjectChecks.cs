// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;

namespace NCWE.Core;

// Edits that export fine and then misbehave in game, found in the project without exporting it. Unlike
// ExportPreparation.Validate, which checks that the export can be written, these come from edits that are valid
// but known to go wrong in the game. Read only; findings are advice, nothing is changed.
public static class ProjectChecks
{
    // A game instance moved further than this is no longer drawn where it was put: swap it for a new piece.
    public const float MaxInstanceMove = 1f;
    // A distant low-poly proxy counts as standing on a door when it is this close to the door's original position.
    public const float ProxyReach = .05f;

    public sealed record Finding(string Check, string Severity, string Target, string Detail, Vector3? Position);
    public sealed record Report(ImmutableArray<Finding> Findings, ImmutableArray<string> NotChecked)
    {
        public int Errors => Findings.Count(f => f.Severity == "error");
        public int Warnings => Findings.Count(f => f.Severity == "warning");
    }

    public static Report Run(ProjectData project, IReadOnlyDictionary<ulong, SectorSnapshot> currentSources)
    {
        var findings = ImmutableArray.CreateBuilder<Finding>();
        var notChecked = ImmutableArray.CreateBuilder<string>();
        Workspots(project.Changes, findings);
        MovedInstances(project.Changes, currentSources, findings, notChecked);
        Doors(project.Changes, currentSources, findings, notChecked);
        notChecked.Add("Game doors the project does not touch are not in the project.");
        return new(findings.ToImmutable(), notChecked.ToImmutable());
    }

    // An AI spot (workspot) node deleted: the export fails on it.
    private static void Workspots(ChangeSet changes, ImmutableArray<Finding>.Builder findings)
    {
        foreach (var (id, edit) in changes.Modified)
            if (edit.Deleted && edit.Source.NodeType == "worldAISpotNode")
                findings.Add(new("workspots", "error", id, "worldAISpotNode deleted: the export fails. Put the node back.", null));
    }

    private static SourcePlacement? Original(IReadOnlyDictionary<ulong, SectorSnapshot> sources, string id, ulong hash) =>
        sources.TryGetValue(hash, out var sector) ? sector.Placements.FirstOrDefault(p => p.Id == id) : null;

    // An instance of a game node moved more than a metre from its place has been seen to disappear in game
    // (seen in game, cause not established): a new piece in the new spot is the safe way.
    private static void MovedInstances(ChangeSet changes, IReadOnlyDictionary<ulong, SectorSnapshot> sources, ImmutableArray<Finding>.Builder findings, ImmutableArray<string>.Builder notChecked)
    {
        int unknown = 0;
        foreach (var (id, edit) in changes.Modified)
        {
            if (edit.Deleted || edit.Transform is not { } moved || edit.Source.InstanceIndex < 0 || NodeFamilies.IsCollision(edit.Source.NodeType)) continue;
            if (Original(sources, id, edit.Source.Sector.Hash) is not { } original) { unknown++; continue; }
            float distance = Vector3.Distance(moved.Position, original.Transform.Position);
            if (distance > MaxInstanceMove)
                findings.Add(new("moved_instances", "error", id,
                    string.Create(CultureInfo.InvariantCulture, $"{original.Name} moved {distance:0.0} m: it can vanish in game. Replace it with a new piece."), moved.Position));
        }
        if (unknown > 0) notChecked.Add($"{unknown} edited game instances whose source sector is not loaded.");
    }

    private static string FileOf(string? path) => Path.GetFileName((path ?? "").Replace('\\', '/'));

    // Door copies: a scenery door (…_static.ent) never opens, a copy of a game door may not, and the door's distant
    // low-poly proxy left in place draws over the copy.
    private static void Doors(ChangeSet changes, IReadOnlyDictionary<ulong, SectorSnapshot> sources, ImmutableArray<Finding>.Builder findings, ImmutableArray<string>.Builder notChecked)
    {
        var deleted = changes.Modified.Where(m => m.Value.Deleted).Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        int proxiesUnchecked = 0;
        foreach (var element in changes.Elements.Values)
        {
            var p = element.Properties;
            var originals = (element.Replaces.IsDefault ? [] : element.Replaces)
                .Select(id => (Id: id, Placement: sources.Values.Select(s => s.Placements.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x is not null)))
                .ToArray();
            bool copyOfDoor = originals.Any(o => o.Placement?.Element?.Kind == ElementKind.Door);
            if (p.Door is null && !copyOfDoor) continue;
            string target = $"{element.Name} ({element.Id})";
            var position = element.Transform.Position;
            string resource = FileOf(p.Resource);
            bool scenery = resource.EndsWith("_static.ent", StringComparison.OrdinalIgnoreCase);
            if (originals.Length > 0)
            {
                findings.Add(scenery
                    ? new("doors", "error", target, $"copy of a scenery door ({resource}): it does not open. Use a new entity.", position)
                    : new("doors", "warning", target, "copy of a game door: its opening may not carry over to the copy. Check it opens in game, or use a new door entity.", position));
                foreach (var (id, placement) in originals)
                {
                    if (placement is null) { proxiesUnchecked++; continue; }
                    foreach (var proxy in ProxiesAt(sources, placement))
                        if (!deleted.Contains(proxy.Id))
                            findings.Add(new("doors", "error", target, $"the low-poly proxy {proxy.Id} stayed: it draws over the door in game.", position));
                }
            }
            else if (scenery) findings.Add(new("doors", "warning", target, $"scenery door ({resource}): it does not open.", position));
            else if (p.Door is { } door && (door.DoorType is not ("INTERACTIVE" or "AUTOMATIC") || door.InitialState is "LOCKED" or "SEALED"))
                findings.Add(new("doors", "warning", target, $"type {door.DoorType} / {door.InitialState}: confirm it should stay shut.", position));
        }
        if (proxiesUnchecked > 0) notChecked.Add($"Low-poly proxies of {proxiesUnchecked} door copies whose original node is not loaded.");
    }

    private static IEnumerable<SourcePlacement> ProxiesAt(IReadOnlyDictionary<ulong, SectorSnapshot> sources, SourcePlacement door)
    {
        if (!sources.TryGetValue(door.Source.Sector.Hash, out var sector)) yield break;
        foreach (var other in sector.Placements)
            if (other.Source.NodeType == "worldEntityProxyMeshNode" && Vector3.Distance(other.Transform.Position, door.Transform.Position) <= ProxyReach)
                yield return other;
    }
}
