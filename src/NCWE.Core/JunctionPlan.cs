// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record JunctionPlan(ImmutableArray<Junction> Junctions, ImmutableDictionary<string, ImmutableArray<(float From, float To)>> Gaps)
{
	public static readonly JunctionPlan Empty = new JunctionPlan(ImmutableArray<Junction>.Empty, ImmutableDictionary<string, ImmutableArray<(float, float)>>.Empty);

	public ImmutableArray<(float From, float To)> GapsOf(string roadId)
	{
		if (!Gaps.TryGetValue(roadId, out ImmutableArray<(float, float)> value))
		{
			return ImmutableArray<(float, float)>.Empty;
		}
		return value;
	}
}
