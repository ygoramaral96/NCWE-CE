// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;

namespace NCWE.Core.Puppets;

public sealed record PuppetModel(string Name, string Rig, PuppetSkeleton Skeleton, PuppetMeshPart[] Parts, string[] Resources)
{
	public long CpuBytes => Parts.Sum((PuppetMeshPart p) => p.Geometry.CpuBytes + p.Weights.LongLength * 64);

	public int TriangleCount => Parts.Sum((PuppetMeshPart p) => p.Geometry.Indices.Length / 3);
}
