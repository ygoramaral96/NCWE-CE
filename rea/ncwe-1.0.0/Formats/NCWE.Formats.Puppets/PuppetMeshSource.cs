using System.Numerics;

namespace NCWE.Formats.Puppets;

public sealed record PuppetMeshSource(string Path, Vector4 Color)
{
	public ulong ChunkMask { get; init; } = ulong.MaxValue;
}
