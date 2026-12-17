// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core;

public static class GeometryArrays
{
	public static T[] Allocate<T>(int length) where T : unmanaged
	{
		if (length < 512)
		{
			return new T[length];
		}
		return GC.AllocateUninitializedArray<T>(length, pinned: true);
	}
}
