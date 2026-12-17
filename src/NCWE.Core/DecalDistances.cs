// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public static class DecalDistances
{
	public static float AutoHide(Vector3 scale)
	{
		float num = MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y));
		if (!float.IsFinite(num))
		{
			return 25f;
		}
		return Math.Clamp(num * 25f, 25f, 300f);
	}
}
