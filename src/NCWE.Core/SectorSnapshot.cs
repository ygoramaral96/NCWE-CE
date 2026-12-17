// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record SectorSnapshot(ResourceIdentity Resource, int NodeCount, byte Level, string Category, ImmutableArray<SourcePlacement> Placements, ImmutableArray<string> Diagnostics)
{
	public ImmutableArray<CollisionActorRecord> CollisionActors { get; init; } = ImmutableArray<CollisionActorRecord>.Empty;

	public ImmutableArray<int> RangeStarts { get; init; } = ImmutableArray<int>.Empty;

	public int PersistentRangeIndex { get; init; } = -1;

	[JsonIgnore]
	public long EstimatedBytes => 1024 + Placements.Sum((SourcePlacement p) => 1024 + 2L * (long)(p.Name.Length + (p.Mesh?.Path.Length ?? 0) + (p.Diagnostic?.Length ?? 0)));

	public static readonly Vector4 CollisionColor = new Vector4(1f, 0.42f, 0.25f, 1f);

	public SourcePlacement CollisionPlacement(CollisionActorRecord a)
	{
		return new SourcePlacement(new SourceAnchor(Resource, a.NodeIndex, a.PlacementIndex, a.ActorIndex, a.PlacementId, a.NodeType, NodeCount, a.ActorCount), $"{a.Node} / actor {a.ActorIndex}", null, a.Transform, PlacementSupport.CollisionActor)
		{
			Marker = new DebugMarker("Collision", CollisionColor, 0f),
			Collision = a
		};
	}

	public SourcePlacement? Find(string id)
	{
		foreach (SourcePlacement placement in Placements)
		{
			if (placement.Id == id)
			{
				return placement;
			}
		}
		foreach (CollisionActorRecord collisionActor in CollisionActors)
		{
			if (id == new SourceAnchor(Resource, collisionActor.NodeIndex, collisionActor.PlacementIndex, collisionActor.ActorIndex, collisionActor.PlacementId, collisionActor.NodeType, NodeCount, collisionActor.ActorCount).ObjectId)
			{
				return CollisionPlacement(collisionActor);
			}
		}
		return null;
	}
}
