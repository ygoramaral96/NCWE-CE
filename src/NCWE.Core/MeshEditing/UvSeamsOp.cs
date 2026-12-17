// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public sealed record UvSeamsOp(ImmutableArray<UvSeam> Edges, bool Clear = false) : MeshEditOp
{
	public override string Describe()
	{
		if (Clear)
		{
			return $"Clear {Edges.Length} seams";
		}
		return $"Mark {Edges.Length} seams";
	}
}
