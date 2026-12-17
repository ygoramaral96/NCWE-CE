// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;

namespace NCWE.Core.MeshEditing;

public sealed record TwoSidedOp(ImmutableArray<PartIndices> Faces, bool All = false) : MeshEditOp
{
	public override string Describe()
	{
		if (!All)
		{
			return $"Two-sided: {Faces.Sum((PartIndices f) => f.Indices.Length)} faces";
		}
		return "Two-sided (every face)";
	}
}
