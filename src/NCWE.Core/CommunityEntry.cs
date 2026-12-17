// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record CommunityEntry
{
	public string Name { get; init; } = "resident";

	public string CharacterRecord { get; init; } = "";

	public string InitialPhase { get; init; } = "default";

	public bool ActiveOnStart { get; init; } = true;

	public PopulationOverride SpawnInView { get; init; }

	public ImmutableArray<CommunityPhase> Phases { get; init; } = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPhase[1]
	{
		new CommunityPhase()
	});

	public CommunityEntry Validated()
	{
		PopulationRules.Name(Name);
		PopulationRules.Record(CharacterRecord);
		PopulationRules.Policy(SpawnInView);
		if (Phases.IsDefaultOrEmpty || Phases.Length > 256)
		{
			throw new InvalidDataException("A community entry needs between 1 and 256 phases.");
		}
		ImmutableArray<CommunityPhase> immutableArray = Phases.Select((CommunityPhase p) => p.Validated()).ToImmutableArray();
		PopulationRules.Unique(immutableArray.Select((CommunityPhase p) => p.Name), "phase name");
		if (!immutableArray.Any((CommunityPhase p) => p.Name == InitialPhase))
		{
			throw new InvalidDataException($"Entry '{Name}' has no initial phase '{InitialPhase}'.");
		}
		return this with
		{
			Phases = immutableArray
		};
	}
}
