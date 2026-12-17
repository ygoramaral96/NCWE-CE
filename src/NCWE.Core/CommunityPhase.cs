// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record CommunityPhase
{
	public string Name { get; init; } = "default";

	public ImmutableArray<string> Appearances { get; init; } = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "default" });

	public ImmutableArray<CommunityPeriod> Periods { get; init; } = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPeriod[1]
	{
		new CommunityPeriod()
	});

	public PopulationOverride AlwaysSpawned { get; init; }

	public bool PrefetchAppearance { get; init; } = true;

	public CommunityPhase Validated()
	{
		PopulationRules.Name(Name);
		PopulationRules.Policy(AlwaysSpawned);
		if (Periods.IsDefaultOrEmpty || Periods.Length > PopulationRules.Hours.Length)
		{
			throw new InvalidDataException("A community phase needs one schedule per chosen time period.");
		}
		ImmutableArray<CommunityPeriod> immutableArray = Periods.Select((CommunityPeriod p) => p.Validated()).ToImmutableArray();
		PopulationRules.Unique(immutableArray.Select((CommunityPeriod p) => p.Hour), "time period");
		ImmutableArray<string> appearances = PopulationRules.Names(Appearances);
		if (appearances.Length == 0)
		{
			appearances = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "default" });
		}
		return this with
		{
			Appearances = appearances,
			Periods = immutableArray
		};
	}
}
