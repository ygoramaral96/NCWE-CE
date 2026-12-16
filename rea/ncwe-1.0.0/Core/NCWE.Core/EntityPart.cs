namespace NCWE.Core;

public readonly record struct EntityPart(MeshReference Mesh, PlacementTransform Local)
{
	public bool Moving { get; init; } = false;
}
