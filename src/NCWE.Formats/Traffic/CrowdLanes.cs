// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Traffic;

public static class CrowdLanes
{
	public static CrowdLaneSettings? Read(worldTrafficLanePersistent lane)
	{
		float length = lane.Length;
		if (length <= 0f)
		{
			return null;
		}
		if (lane.CrowdCreationInfo.ConnectedFragments.Any((worldTrafficLaneCrowdFragment f) => f.DesiredSlotCountsPerTimePeriod.Count != 4 || (float)f.LaneX2 <= (float)f.LaneX1))
		{
			return null;
		}
		return new CrowdLaneSettings(ImmutableCollectionsMarshal.AsImmutableArray(lane.CrowdCreationInfo.ConnectedFragments.Select((worldTrafficLaneCrowdFragment f) => new CrowdLaneFragment(Math.Clamp(f.LaneX1 / length, 0f, 1f), Math.Clamp(f.LaneX2 / length, 0f, 1f), f.CrowdCreationDataIndex, ImmutableCollectionsMarshal.AsImmutableArray(f.DesiredSlotCountsPerTimePeriod.Select((worldDesiredSlotsCountInfo p) => new CrowdLanePeriod(p.SiredSlotsCount, p.NCoeff, p.NCoeffWhenMounted)).ToArray()))).ToArray()));
	}

	public static void Write(worldTrafficLanePersistent lane, CrowdLaneSettings settings)
	{
		settings.Validated();
		worldTrafficLaneCrowdFragment[] array = lane.CrowdCreationInfo.ConnectedFragments.ToArray();
		lane.CrowdCreationInfo.ConnectedFragments = new CArray<worldTrafficLaneCrowdFragment>();
		for (int i = 0; i < settings.Fragments.Length; i++)
		{
			CrowdLaneFragment crowdLaneFragment = settings.Fragments[i];
			worldTrafficLaneCrowdFragment worldTrafficLaneCrowdFragment2 = ((i < array.Length) ? array[i] : new worldTrafficLaneCrowdFragment());
			worldTrafficLaneCrowdFragment2.LaneX1 = crowdLaneFragment.Start * lane.Length;
			worldTrafficLaneCrowdFragment2.LaneX2 = crowdLaneFragment.End * lane.Length;
			worldTrafficLaneCrowdFragment2.CrowdCreationDataIndex = crowdLaneFragment.Profile;
			CStatic<worldDesiredSlotsCountInfo> cStatic = new CStatic<worldDesiredSlotsCountInfo>(4);
			foreach (CrowdLanePeriod period in crowdLaneFragment.Periods)
			{
				cStatic.Add(new worldDesiredSlotsCountInfo
				{
					SiredSlotsCount = period.Slots,
					NCoeff = period.DensityCoefficient,
					NCoeffWhenMounted = period.MountedDensityCoefficient
				});
			}
			worldTrafficLaneCrowdFragment2.DesiredSlotCountsPerTimePeriod = cStatic;
			lane.CrowdCreationInfo.ConnectedFragments.Add(worldTrafficLaneCrowdFragment2);
		}
	}
}
