// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;

namespace NCWE.Core;

public sealed record CrowdLaneFragment(float Start, float End, uint Profile, ImmutableArray<CrowdLanePeriod> Periods)
{
	public string? ProfileId { get; init; }

	public CrowdLaneFragment Validated()
	{
		if (!float.IsFinite(Start) || !float.IsFinite(End) || Start < 0f || End > 1.00001f || End <= Start)
		{
			throw new InvalidDataException("A crowd fragment must cover a positive part of its lane (0 to 1).");
		}
		if (Periods.IsDefault || Periods.Length != 4)
		{
			throw new InvalidDataException("A crowd fragment needs Morning, Day, Evening and Night settings.");
		}
		foreach (CrowdLanePeriod period in Periods)
		{
			period.Validated();
		}
		return this;
	}

	public bool Equals(CrowdLaneFragment? other)
	{
		if ((object)other != null && Start == other.Start && End == other.End && Profile == other.Profile && ProfileId == other.ProfileId)
		{
			ImmutableArray<CrowdLanePeriod> periods = Periods;
			ReadOnlySpan<CrowdLanePeriod> span = periods.AsSpan();
			periods = other.Periods;
			return span.SequenceEqual(periods.AsSpan());
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Start, End, Profile);
	}
}
