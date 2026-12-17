// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace NCWE.Core;

public sealed record CommunitySettings
{
	public ImmutableArray<CommunityEntry> Entries { get; init; } = ImmutableArray<CommunityEntry>.Empty;

	public float StreamingDistance { get; init; } = 200f;

	public string SpawnSetReference { get; init; } = "";

	public CommunitySettings Validated()
	{
		if (!float.IsFinite(StreamingDistance) || StreamingDistance < 1f || StreamingDistance > 10000f)
		{
			throw new InvalidDataException("Community streaming distance must be between 1 and 10,000 m.");
		}
		if (SpawnSetReference.Length > 0)
		{
			PopulationRules.Name(SpawnSetReference);
		}
		ImmutableArray<CommunityEntry> immutableArray = (Entries.IsDefault ? ImmutableArray<CommunityEntry>.Empty : Entries);
		if (immutableArray.Length > 4096)
		{
			throw new InvalidDataException("A community supports up to 4,096 entries.");
		}
		immutableArray = immutableArray.Select((CommunityEntry e) => e.Validated()).ToImmutableArray();
		PopulationRules.Unique(immutableArray.Select((CommunityEntry e) => e.Name), "entry name");
		return this with
		{
			Entries = immutableArray
		};
	}
}
