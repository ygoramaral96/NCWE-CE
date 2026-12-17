// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class SkyBackdrop
{
	private const string Folder = "base\\environment\\decoration\\unique\\quest\\q201_q203\\";

	public static readonly ImmutableArray<string> MeshPaths = ImmutableCollectionsMarshal.AsImmutableArray(new string[4] { "base\\environment\\decoration\\unique\\quest\\q201_q203\\q201_q203_earth_globe.mesh", "base\\environment\\decoration\\unique\\quest\\q201_q203\\q201_q203_earth_city_lights.mesh", "base\\environment\\decoration\\unique\\quest\\q201_q203\\q201_q203_moon.mesh", "base\\environment\\decoration\\unique\\quest\\q201_q203\\q201_q203_starfield.mesh" });

	private static readonly HashSet<ulong> Hashes;

	public static bool IsMesh(ulong hash)
	{
		return Hashes.Contains(hash);
	}

	static SkyBackdrop()
	{
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (ulong item in MeshPaths.Select(CustomMeshInfo.Fnv1a64))
		{
			hashSet.Add(item);
		}
		Hashes = hashSet;
	}
}
