// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public static class SpatialBounds
{
	public static bool IsValid(Bounds3 b)
	{
		if (float.IsFinite(b.Min.X) && float.IsFinite(b.Min.Y) && float.IsFinite(b.Min.Z) && float.IsFinite(b.Max.X) && float.IsFinite(b.Max.Y) && float.IsFinite(b.Max.Z) && b.Min.X <= b.Max.X && b.Min.Y <= b.Max.Y)
		{
			return b.Min.Z <= b.Max.Z;
		}
		return false;
	}
}
