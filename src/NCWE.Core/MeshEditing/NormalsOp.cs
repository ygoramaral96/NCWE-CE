// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public sealed record NormalsOp(ImmutableArray<PartIndices> Faces, bool Smooth) : MeshEditOp
{
	public override string Describe()
	{
		if (!Smooth)
		{
			return "Flat normals";
		}
		return "Smooth normals";
	}
}
