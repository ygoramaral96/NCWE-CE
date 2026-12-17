// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record CrowdLaneSettings(ImmutableArray<CrowdLaneFragment> Fragments)
{
	public static readonly ImmutableArray<string> Hours = ImmutableCollectionsMarshal.AsImmutableArray(new string[4] { "Morning", "Day", "Evening", "Night" });

	public CrowdLaneSettings Validated()
	{
		if (Fragments.IsDefault || Fragments.Length > 4096)
		{
			throw new InvalidDataException("Invalid crowd fragments.");
		}
		foreach (CrowdLaneFragment fragment in Fragments)
		{
			fragment.Validated();
		}
		return this;
	}

	public float Slots(int period)
	{
		return Fragments.Sum((CrowdLaneFragment f) => f.Periods[period].Slots);
	}

	public CrowdLaneSettings WithSlots(int period, float slots)
	{
		bool flag = ((period < 0 || period > 3) ? true : false);
		if (flag || !float.IsFinite(slots) || slots < 0f || slots > 100000f)
		{
			throw new InvalidDataException("Invalid crowd count.");
		}
		if (Fragments.IsEmpty)
		{
			throw new InvalidOperationException("Choose a crowd profile for this route before setting its population.");
		}
		float total = Slots(period);
		float length = Fragments.Sum((CrowdLaneFragment f) => f.End - f.Start);
		return this with
		{
			Fragments = ImmutableCollectionsMarshal.AsImmutableArray(Fragments.Select((CrowdLaneFragment f) =>
			{
				ImmutableArray<CrowdLanePeriod> periods = f.Periods;
				int index = period;
				ImmutableArray<CrowdLanePeriod> periods2 = f.Periods;
				CrowdLaneFragment crowdLaneFragment =  f with
				{
					Periods = periods.SetItem(index, periods2[period] with
				{
					Slots = slots * ((total > 1E-06f) ? (f.Periods[period].Slots / total) : ((f.End - f.Start) / length))
				})
				};
				return crowdLaneFragment;
			}).ToArray())
		};
	}

	public bool Equals(CrowdLaneSettings? other)
	{
		if ((object)other != null)
		{
			ImmutableArray<CrowdLaneFragment> fragments = Fragments;
			ReadOnlySpan<CrowdLaneFragment> span = fragments.AsSpan();
			fragments = other.Fragments;
			return span.SequenceEqual(fragments.AsSpan());
		}
		return false;
	}

	public override int GetHashCode()
	{
		if (!Fragments.IsDefault)
		{
			return Fragments.Length;
		}
		return 0;
	}
}
