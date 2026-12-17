// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Formats;

public sealed record CollisionMeshData(Vector3[] Vertices, int[] Indices, bool Convex);
