// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Animation;

public sealed class SourceSkeleton
{
	public SourceBone[] Bones { get; }

	public IReadOnlyDictionary<string, int> ByName { get; }

	public SourceSkeleton(IEnumerable<SourceBone> bones)
	{
		Bones = bones.ToArray();
		int num = Bones.Length;
		if ((num < 1 || num > 4096) ? true : false)
		{
			throw new InvalidDataException("A skeleton needs 1 to 4096 bones.");
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		for (int i = 0; i < Bones.Length; i++)
		{
			SourceBone sourceBone = Bones[i];
			if (sourceBone.Parent >= i || sourceBone.Parent < -1)
			{
				throw new InvalidDataException("The skeleton is not in parent-first order.");
			}
			if (!dictionary.TryAdd(sourceBone.Name, i))
			{
				throw new InvalidDataException("Two bones are named " + sourceBone.Name + ".");
			}
			if (!Finite(sourceBone.Rest))
			{
				throw new InvalidDataException("The rest pose of " + sourceBone.Name + " is not a number.");
			}
		}
		ByName = dictionary;
	}

	internal static bool Finite(Matrix4x4 m)
	{
		return float.IsFinite(m.M11 + m.M12 + m.M13 + m.M14 + m.M21 + m.M22 + m.M23 + m.M24 + m.M31 + m.M32 + m.M33 + m.M34 + m.M41 + m.M42 + m.M43 + m.M44);
	}

	public Matrix4x4[] World(Func<int, Matrix4x4> local)
	{
		Matrix4x4[] array = new Matrix4x4[Bones.Length];
		for (int i = 0; i < Bones.Length; i++)
		{
			array[i] = ((Bones[i].Parent >= 0) ? (local(i) * array[Bones[i].Parent]) : local(i));
		}
		return array;
	}

	public Matrix4x4[] RestWorld()
	{
		return World((int i) => Bones[i].Rest);
	}

	public int Depth(int bone)
	{
		int num = 0;
		for (int parent = Bones[bone].Parent; parent >= 0; parent = Bones[parent].Parent)
		{
			num++;
		}
		return num;
	}

	public bool IsAncestor(int ancestor, int bone)
	{
		for (int parent = Bones[bone].Parent; parent >= 0; parent = Bones[parent].Parent)
		{
			if (parent == ancestor)
			{
				return true;
			}
		}
		return false;
	}
}
