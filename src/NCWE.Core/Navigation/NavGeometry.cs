// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Navigation;

public sealed record NavGeometry(Vector3[] Vertices, int[] Indices, NavArea[] Areas)
{
	public int TriangleCount => Indices.Length / 3;

	public (int First, int Count)[] Solids { get; init; } = Array.Empty<(int, int)>();

	public static readonly NavGeometry Empty = new NavGeometry(Array.Empty<Vector3>(), Array.Empty<int>(), Array.Empty<NavArea>());
}
