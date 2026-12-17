// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record JunctionRoad(string Id, ImmutableArray<Vector3> Points, RoadProfile Profile, bool Trimmed = true)
{
	public ImmutableArray<Vector3> Ups { get; init; } = ImmutableArray<Vector3>.Empty;

	public JunctionStyle? Style { get; init; }
}
