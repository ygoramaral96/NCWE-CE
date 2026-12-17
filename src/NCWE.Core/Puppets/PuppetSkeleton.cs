// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Puppets;

public sealed class PuppetSkeleton
{
	public PuppetBone[] Bones { get; }

	public IReadOnlyDictionary<string, int> ByName { get; }

	public Matrix4x4[] InverseBind { get; }

	public PuppetSkeleton(IEnumerable<PuppetBone> bones)
	{
		Bones = bones.Select((PuppetBone b) => b with
		{
			Rest = b.Rest.Validated()
		}).ToArray();
		int num = Bones.Length;
		if ((num < 1 || num > 2048) ? true : false)
		{
			throw new InvalidDataException("Invalid puppet bone count.");
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		Matrix4x4[] array = new Matrix4x4[Bones.Length];
		InverseBind = new Matrix4x4[Bones.Length];
		for (int num2 = 0; num2 < Bones.Length; num2++)
		{
			PuppetBone puppetBone = Bones[num2];
			if (string.IsNullOrWhiteSpace(puppetBone.Name) || !dictionary.TryAdd(puppetBone.Name, num2) || puppetBone.Parent < -1 || puppetBone.Parent >= num2)
			{
				throw new InvalidDataException("Puppet bones must be unique and ordered before their children.");
			}
			array[num2] = puppetBone.Rest.Matrix * ((puppetBone.Parent < 0) ? Matrix4x4.Identity : array[puppetBone.Parent]);
			if (!Matrix4x4.Invert(array[num2], out InverseBind[num2]))
			{
				throw new InvalidDataException("Puppet bind pose is singular.");
			}
		}
		ByName = dictionary;
	}
}
