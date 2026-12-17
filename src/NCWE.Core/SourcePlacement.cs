// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record SourcePlacement(SourceAnchor Source, string Name, MeshReference? Mesh, PlacementTransform Transform, PlacementSupport Support, string? Diagnostic = null)
{
	public int RangeIndex { get; init; }

	public ulong QuestPrefabRef { get; init; }

	public ulong PopulationId { get; init; }

	public CollisionActorRecord? Collision { get; init; }

	public MeshOccluder? Occluder { get; init; }

	public bool OccluderNode { get; init; }

	public ulong ProxyOwner { get; init; }

	public float MaxStreamingDistance { get; init; }

	public float NearHideDistance { get; init; }

	public DebugMarker? Marker { get; init; }

	public ImmutableArray<Matrix4x4> Deformation { get; init; } = ImmutableArray<Matrix4x4>.Empty;

	public ImmutableArray<PlacementTransform> InstanceOffsets { get; init; } = ImmutableArray<PlacementTransform>.Empty;

	public ElementProperties? Element { get; init; }

	public DecalInfo? Decal { get; init; }

	public EntityInfo? Entity { get; init; }

	public ImmutableArray<EntityPart> EntityParts { get; init; } = ImmutableArray<EntityPart>.Empty;

	[JsonIgnore]
	public string Id => Source.ObjectId;

	[JsonIgnore]
	public bool CanEdit
	{
		get
		{
			bool flag = Support != PlacementSupport.Unsupported;
			if (flag)
			{
				bool flag2 = (object)Mesh != null;
				if (!flag2)
				{
					PlacementSupport support = Support;
					bool flag3 = (uint)(support - 3) <= 1u;
					flag2 = flag3;
				}
				flag = flag2;
			}
			return flag;
		}
	}

	[JsonIgnore]
	public bool IsCollisionActor => Support == PlacementSupport.CollisionActor;

	public IEnumerable<MeshReference> Meshes()
	{
		if ((object)Mesh != null)
		{
			yield return Mesh;
		}
		foreach (EntityPart entityPart in EntityParts)
		{
			yield return entityPart.Mesh;
		}
	}
}
