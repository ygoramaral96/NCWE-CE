// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record UvProjectOp(ImmutableArray<PartIndices> Faces, Vector3 Origin, Vector3 AxisU, Vector3 AxisV, Vector2 Scale, Vector2 Offset, int Channel = 0) : MeshEditOp
{
	public override string Describe()
	{
		return "Project UVs";
	}
}
