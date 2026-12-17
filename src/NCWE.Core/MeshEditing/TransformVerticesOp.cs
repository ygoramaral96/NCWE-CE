// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record TransformVerticesOp(ImmutableArray<PartIndices> Vertices, Matrix4x4 Matrix) : MeshEditOp
{
	public override string Describe()
	{
		return $"Move {Vertices.Sum((PartIndices v) => v.Indices.Length)} vertices";
	}
}
