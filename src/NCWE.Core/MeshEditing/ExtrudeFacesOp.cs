// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed record ExtrudeFacesOp(ImmutableArray<PartIndices> Faces, float Distance, Vector3? Direction = null) : MeshEditOp
{
	public override string Describe()
	{
		return $"Extrude {Faces.Sum((PartIndices f) => f.Indices.Length)} faces by {Distance:0.###} m";
	}
}
