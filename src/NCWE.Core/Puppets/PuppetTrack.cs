// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Puppets;

public sealed class PuppetTrack<T> where T : struct
{
	public PuppetKey<T>[] Keys { get; }

	public PuppetInterpolation Interpolation { get; }

	public PuppetTrack(IEnumerable<PuppetKey<T>> keys, PuppetInterpolation interpolation = PuppetInterpolation.Linear)
	{
		Keys = keys.OrderBy((PuppetKey<T> k) => k.Time).ToArray();
		Interpolation = interpolation;
		if (Keys.Length == 0 || Keys.Any((PuppetKey<T> k) => !float.IsFinite(k.Time) || k.Time < 0f))
		{
			throw new InvalidDataException("Invalid animation key times.");
		}
		for (int num = 1; num < Keys.Length; num++)
		{
			if (Keys[num].Time <= Keys[num - 1].Time)
			{
				throw new InvalidDataException("Animation key times must be unique.");
			}
		}
		PuppetKey<T>[] keys2 = Keys;
		int num2 = 0;
		while (num2 < keys2.Length)
		{
			PuppetKey<T> puppetKey = keys2[num2];
			T value = puppetKey.Value;
			if (!(value is Vector3 v) || BonePose.Finite(v))
			{
				value = puppetKey.Value;
				if (!(value is Quaternion quaternion) || (float.IsFinite(quaternion.LengthSquared()) && !(quaternion.LengthSquared() < 1E-12f)))
				{
					num2++;
					continue;
				}
			}
			throw new InvalidDataException("Invalid animation key value.");
		}
	}

	internal (T A, T B, float Amount) Segment(float time)
	{
		if (time <= Keys[0].Time)
		{
			return (A: Keys[0].Value, B: Keys[0].Value, Amount: 0f);
		}
		if (time >= Keys[^1].Time)
		{
			return (A: Keys[^1].Value, B: Keys[^1].Value, Amount: 0f);
		}
		int num = 0;
		int num2 = Keys.Length - 1;
		while (num2 - num > 1)
		{
			int num3 = (num + num2) / 2;
			if (Keys[num3].Time <= time)
			{
				num = num3;
			}
			else
			{
				num2 = num3;
			}
		}
		return (A: Keys[num].Value, B: Keys[num2].Value, Amount: (Interpolation == PuppetInterpolation.Step) ? 0f : ((time - Keys[num].Time) / (Keys[num2].Time - Keys[num].Time)));
	}
}
