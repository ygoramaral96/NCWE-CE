// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record AddTrianglesOp(int Part, ImmutableArray<Vector3> Corners, Vector3? Facing = null) : MeshEditOp
{
	public override string Describe()
	{
		return $"Add {Corners.Length / 3} faces";
	}
}
