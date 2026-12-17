// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using NCWE.Core.Animation.Locomotion;

namespace NCWE.Core.Animation;

public static class LocomotionPreview
{
	public static List<(RigAnimation Animation, float Time, float Weight)> Mix(LocomotionSnapshot snapshot, IReadOnlyDictionary<string, RigAnimation> clips)
	{
		List<(RigAnimation, float, float)> list = new List<(RigAnimation, float, float)>();
		LocomotionSample[] samples = snapshot.Samples;
		foreach (LocomotionSample locomotionSample in samples)
		{
			if (clips.TryGetValue(locomotionSample.Clip, out RigAnimation value))
			{
				list.Add((value, (float)Math.Min(locomotionSample.Time, value.Duration), (float)locomotionSample.Weight));
			}
		}
		return list;
	}
}
