// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public sealed record CustomSubmesh(int Material, Vector3[] Positions, Vector3[] Normals, Vector4[] Tangents, Vector2[] Uv, uint[] Indices)
{
	public int TriangleCount => Indices.Length / 3;
}
