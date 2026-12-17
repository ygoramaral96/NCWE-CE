// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record UvPinsOp(ImmutableArray<Vector3> Positions, bool Clear = false) : MeshEditOp
{
	public override string Describe()
	{
		if (Clear)
		{
			return $"Unpin {Positions.Length} UVs";
		}
		return $"Pin {Positions.Length} UVs";
	}
}
