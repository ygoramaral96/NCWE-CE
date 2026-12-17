// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace NCWE.Core.MeshEditing;

public sealed class MixedKeys : IEqualityComparer<long>
{
	public static readonly MixedKeys Instance = new MixedKeys();

	public bool Equals(long a, long b)
	{
		return a == b;
	}

	public int GetHashCode(long key)
	{
		return (int)(key * -7046029254386353131L >>> 32);
	}
}
