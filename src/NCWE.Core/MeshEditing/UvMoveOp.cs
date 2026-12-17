// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record UvMoveOp(ImmutableArray<PartIndices> Vertices, Vector2 Delta, int Channel = 0) : MeshEditOp
{
	public override string Describe()
	{
		return "Move UVs";
	}
}
