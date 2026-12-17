// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record CutBoxOp(Vector3 Center, Quaternion Rotation, Vector3 HalfSize, bool Jambs = true) : MeshEditOp
{
	public override string Describe()
	{
		return $"Cut an opening {HalfSize.X * 2f:0.##} × {HalfSize.Y * 2f:0.##} m";
	}
}
