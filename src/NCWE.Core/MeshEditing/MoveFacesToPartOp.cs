// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public sealed record MoveFacesToPartOp(ImmutableArray<PartIndices> Faces, int Target) : MeshEditOp
{
	public override string Describe()
	{
		return "Change the faces' material";
	}
}
