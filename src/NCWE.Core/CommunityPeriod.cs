// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;

namespace NCWE.Core;

public sealed record CommunityPeriod
{
	public string Hour { get; init; } = "Day";

	public int Quantity { get; init; } = 1;

	public bool Sequence { get; init; }

	public ImmutableArray<string> SpotIds { get; init; } = ImmutableArray<string>.Empty;

	public ImmutableArray<string> ExternalSpotRefs { get; init; } = ImmutableArray<string>.Empty;

	public ImmutableArray<string> Markings { get; init; } = ImmutableArray<string>.Empty;

	public CommunityPeriod Validated()
	{
		if (!PopulationRules.Hours.Contains(Hour))
		{
			throw new InvalidDataException("Unknown community time period: " + Hour);
		}
		if (Quantity < 0 || Quantity > 65535)
		{
			throw new InvalidDataException("Community quantity must be between 0 and 65,535.");
		}
		ImmutableArray<string> externalSpotRefs = PopulationRules.List(ExternalSpotRefs);
		foreach (string item in externalSpotRefs)
		{
			PopulationRules.Reference(item, required: true);
		}
		return this with
		{
			SpotIds = PopulationRules.List(SpotIds),
			ExternalSpotRefs = externalSpotRefs,
			Markings = PopulationRules.Names(Markings)
		};
	}
}
