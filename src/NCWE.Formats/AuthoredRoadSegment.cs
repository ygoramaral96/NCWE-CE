// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using NCWE.Core;

namespace NCWE.Formats;

public sealed record AuthoredRoadSegment(string Id, string Name, MeshReference Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames, Bounds3 DeformedBox)
{
	public bool Cable { get; init; }

	public float Length { get; init; }

	public float? StreamingDistance { get; init; }
}
