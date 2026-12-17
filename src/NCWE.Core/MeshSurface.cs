// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public sealed record MeshSurface(ulong Mesh, Vector2[]?[] Uvs, int[] VertexCounts, IReadOnlyDictionary<string, SurfaceMaterial?[]> Appearances)
{
	public SurfaceMaterial?[]? For(string? appearance)
	{
		if (!Appearances.TryGetValue(appearance ?? "default", out SurfaceMaterial[] value))
		{
			if (!Appearances.TryGetValue("default", out SurfaceMaterial[] value2))
			{
				return Appearances.Values.FirstOrDefault();
			}
			return value2;
		}
		return value;
	}
}
