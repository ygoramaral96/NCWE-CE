// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace NCWE.Core;

public sealed record MeshAsset(string ResourcePath, string SourceHash, MeshPart[] Parts, Bounds3 Bounds, string SourceArchive, double LoadMilliseconds)
{
	private sealed record Measures(long Bytes, uint[] Lods, int Triangles);

	public byte ObjectType { get; init; }

	public IReadOnlyDictionary<string, Vector4[]>? AppearanceColors { get; init; }

	public IReadOnlyList<SurfaceTexture?>? PartTextures { get; init; }

	public long CpuBytes => Measured.GetValue(Parts, Measure).Bytes;

	public uint[] LodMasks => Measured.GetValue(Parts, Measure).Lods;

	public int TriangleCount => Measured.GetValue(Parts, Measure).Triangles;

	public const byte StaticObject = 0;

	public const byte TerrainObject = 1;

	public const byte RoadObject = 2;

	private static readonly ConditionalWeakTable<MeshPart[], Measures> Measured = new ConditionalWeakTable<MeshPart[], Measures>();

	public static bool IsDynamicObject(byte type)
	{
		if (type <= 15)
		{
			if (type >= 12)
			{
				goto IL_001f;
			}
		}
		else if (type >= 27 || (uint)(type - 20) <= 1u || (uint)(type - 24) <= 1u)
		{
			goto IL_001f;
		}
		return false;
		IL_001f:
		return true;
	}

	private static Measures Measure(MeshPart[] parts)
	{
		long num = 0L;
		int num2 = 0;
		foreach (MeshPart meshPart in parts)
		{
			num += meshPart.CpuBytes;
			num2 += meshPart.Indices.Length / 3;
		}
		return new Measures(num, parts.Select((MeshPart p) => p.LodMask).Distinct().Order()
			.ToArray(), num2);
	}
}
