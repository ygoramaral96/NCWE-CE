// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using NCWE.Core.Navigation;
using NCWE.Core.Terrain;

namespace NCWE.Core;

public sealed record ChangeSet(ImmutableDictionary<string, PlacementEdit> Modified, ImmutableDictionary<string, AuthoredPlacement> Added)
{
	public static ChangeSet Empty => new ChangeSet(ImmutableDictionary<string, PlacementEdit>.Empty, ImmutableDictionary<string, AuthoredPlacement>.Empty);

	public ImmutableDictionary<string, RoadDefinition> Roads { get; init; } = ImmutableDictionary<string, RoadDefinition>.Empty;

	public ImmutableDictionary<string, AuthoredElement> Elements { get; init; } = ImmutableDictionary<string, AuthoredElement>.Empty;

	public ImmutableDictionary<string, AuthoredCollision> Collisions { get; init; } = ImmutableDictionary<string, AuthoredCollision>.Empty;

	public ProjectOutliner Outliner { get; init; } = ProjectOutliner.Empty;

	public ImmutableDictionary<string, TrafficLaneEdit> Traffic { get; init; } = ImmutableDictionary<string, TrafficLaneEdit>.Empty;

	public ImmutableDictionary<string, CrowdProfile> CrowdProfiles { get; init; } = ImmutableDictionary<string, CrowdProfile>.Empty;

	public ImmutableDictionary<string, ElevatorDefinition> Elevators { get; init; } = ImmutableDictionary<string, ElevatorDefinition>.Empty;

	public ImmutableDictionary<string, TerrainCellData> Terrain { get; init; } = ImmutableDictionary<string, TerrainCellData>.Empty;

	public ImmutableDictionary<string, ProjectMaterial> Materials { get; init; } = ImmutableDictionary<string, ProjectMaterial>.Empty;

	public ImmutableDictionary<string, ProjectNote> Notes { get; init; } = ImmutableDictionary<string, ProjectNote>.Empty;

	public ImmutableDictionary<string, NavZone> NavZones { get; init; } = ImmutableDictionary<string, NavZone>.Empty;

	public ImmutableDictionary<string, NavTileData> NavTiles { get; init; } = ImmutableDictionary<string, NavTileData>.Empty;
}
