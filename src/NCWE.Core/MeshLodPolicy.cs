// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace NCWE.Core;

public static class MeshLodPolicy
{
	private static readonly float[] Thresholds = (from i in Enumerable.Range(0, 32)
		select 200f * MathF.Pow(0.4f, i)).ToArray();

	public static uint Choose(ReadOnlySpan<uint> masks, float diameterPixels, bool selected, uint? previous = null)
	{
		if (masks.IsEmpty)
		{
			throw new ArgumentException("A mesh needs an available LOD group.", "masks");
		}
		if (selected || float.IsNaN(diameterPixels))
		{
			return masks[0];
		}
		int i;
		for (i = 0; i + 1 < masks.Length && diameterPixels < Threshold(i); i++)
		{
		}
		int num = (previous.HasValue ? masks.IndexOf(previous.Value) : (-1));
		if (num >= 0 && i > num && diameterPixels >= Threshold(num) * 0.85f)
		{
			return masks[num];
		}
		if (num > 0 && i < num && diameterPixels <= Threshold(num - 1) * 1.15f)
		{
			return masks[num];
		}
		return masks[i];
	}

	private static float Threshold(int index)
	{
		return Thresholds[Math.Min(index, Thresholds.Length - 1)];
	}
}
