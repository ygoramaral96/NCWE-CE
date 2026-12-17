// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using NCWE.Core.MeshEditing;

namespace NCWE.Core;

public sealed record AuthoredPlacement(string Id, string Name, MeshReference Mesh, PlacementTransform Transform)
{
	public string NodeReference { get; init; } = "";

	public SourceAnchor? Template { get; init; }

	public ImmutableArray<string> Replaces { get; init; } = ImmutableArray<string>.Empty;

	public ImmutableArray<SlotMaterial> Materials { get; init; } = ImmutableArray<SlotMaterial>.Empty;

	public MeshOccluder? Occluder { get; init; }

	public float? StreamingDistance { get; init; }

	public MeshEditDefinition? MeshEdit { get; init; }

	public const float MaxStreamingDistance = 10000f;
}
