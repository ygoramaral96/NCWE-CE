// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record Junction(string Key, Vector3 Center, ImmutableArray<JunctionArm> Arms, float Radius)
{
	public ImmutableArray<JunctionBed> Beds { get; init; } = ImmutableArray<JunctionBed>.Empty;

	public JunctionStyle Style { get; init; } = JunctionStyle.Default;
}
