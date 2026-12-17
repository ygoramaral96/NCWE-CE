// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core;

public static class SyntheticMesh
{
	public static MeshAsset Cube()
	{
		List<MeshVertex> list = new List<MeshVertex>();
		List<uint> list2 = new List<uint>();
		Vector3[] array = new Vector3[6]
		{
			Vector3.UnitX,
			-Vector3.UnitX,
			Vector3.UnitY,
			-Vector3.UnitY,
			Vector3.UnitZ,
			-Vector3.UnitZ
		};
		for (int i = 0; i < array.Length; i++)
		{
			Vector3 vector = array[i];
			Vector3 vector2 = ((Math.Abs(vector.Y) > 0.5f) ? Vector3.UnitX : Vector3.UnitY);
			Vector3 vector3 = Vector3.Cross(vector, vector2);
			uint count = (uint)list.Count;
			Vector3[] array2 = new Vector3[4]
			{
				vector - vector2 - vector3,
				vector + vector2 - vector3,
				vector + vector2 + vector3,
				vector - vector2 + vector3
			};
			foreach (Vector3 position in array2)
			{
				list.Add(new MeshVertex(position, vector));
			}
			list2.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[6]
			{
				count,
				count + 1,
				count + 2,
				count,
				count + 2,
				count + 3
			}));
		}
		return new MeshAsset("Synthetic / cube", "synthetic-v1", new MeshPart[1]
		{
			new MeshPart("Cube", 1u, list.ToArray(), list2.ToArray())
		}, new Bounds3(new Vector3(-1f), new Vector3(1f)), "Generated in code", 0.0);
	}
}
