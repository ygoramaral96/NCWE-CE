// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record UvTransformOp(ImmutableArray<PartIndices> Faces, Matrix3x2 Matrix, int Channel = 0) : MeshEditOp
{
	public override string Describe()
	{
		return "Transform UVs";
	}
}
