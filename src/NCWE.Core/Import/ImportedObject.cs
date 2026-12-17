// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.Import;

public sealed record ImportedObject(ImportedKind Kind, string Name, PlacementTransform Transform)
{
	public string NodeReference { get; init; } = "";

	public string Resource { get; init; } = "";

	public string Appearance { get; init; } = "default";

	public ElementProperties? Properties { get; init; }

	public ImmutableArray<CollisionShape> Shapes { get; init; } = ImmutableArray<CollisionShape>.Empty;

	public ulong CookedSector { get; init; }

	public MeshOccluder? Occluder { get; init; }

	public ImmutableArray<string> Folder { get; init; } = ImmutableArray<string>.Empty;

	public bool Hidden { get; init; }
}
