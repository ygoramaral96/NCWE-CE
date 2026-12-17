// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;

namespace NCWE.Core.MeshEditing;

public sealed record FlipFacesOp(ImmutableArray<PartIndices> Faces) : MeshEditOp
{
	public override string Describe()
	{
		return $"Flip {Faces.Sum((PartIndices f) => f.Indices.Length)} faces";
	}
}
