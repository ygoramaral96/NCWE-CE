using System.Numerics;

namespace NCWE.Formats;

public sealed record CollisionMeshData(Vector3[] Vertices, int[] Indices, bool Convex);
