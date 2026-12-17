// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Terrain;

public sealed class TerrainBase
{
	public const float Step = 0.5f;

	public const int Samples = 257;

	public const int Quads = 128;

	public const int QuadSamples = 2;

	public required TerrainCell Cell { get; init; }

	public required float[] Visual { get; init; }

	public float[]? Collision { get; init; }

	public required bool[] Covered { get; init; }

	public required float UvSpan { get; init; }

	public required TerrainPaintLayers Paint { get; init; }

	public required string[] LayerNames { get; init; }

	public static int Index(int x, int y)
	{
		return y * 257 + x;
	}

	public float VisualAt(int x, int y)
	{
		float num = Visual[Index(x, y)];
		if (float.IsNaN(num))
		{
			float[] collision = Collision;
			if (collision != null)
			{
				return collision[Index(x, y)];
			}
		}
		return num;
	}

	public float CollisionAt(int x, int y)
	{
		float[] collision = Collision;
		if (collision == null)
		{
			return VisualAt(x, y);
		}
		return collision[Index(x, y)];
	}
}
