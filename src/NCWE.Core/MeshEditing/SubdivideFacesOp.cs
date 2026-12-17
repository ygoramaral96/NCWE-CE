// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;

namespace NCWE.Core.MeshEditing;

public sealed record SubdivideFacesOp(ImmutableArray<PartIndices> Faces) : MeshEditOp
{
	public override string Describe()
	{
		return $"Subdivide {Faces.Sum((PartIndices f) => f.Indices.Length)} faces";
	}
}
