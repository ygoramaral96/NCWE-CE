// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Terrain;

public sealed class TerrainPaintLayers
{
	public required int Width { get; init; }

	public required int Height { get; init; }

	public required float Span { get; init; }

	public required byte[][] Layers { get; init; }

	public int Count => Layers.Length;

	public Vector2 PixelOf(Vector2 local)
	{
		return new Vector2((local.X / Span + 0.5f) * (float)Width - 0.5f, (0.5f - local.Y / Span) * (float)Height - 0.5f);
	}

	public Vector2 LocalOf(int x, int y)
	{
		return new Vector2((((float)x + 0.5f) / (float)Width - 0.5f) * Span, (0.5f - ((float)y + 0.5f) / (float)Height) * Span);
	}

	public TerrainPaintLayers Clone()
	{
		return new TerrainPaintLayers
		{
			Width = Width,
			Height = Height,
			Span = Span,
			Layers = Layers.Select((byte[] l) => (byte[])l.Clone()).ToArray()
		};
	}

	public TerrainPaintLayers Resample(int width, int height)
	{
		if (width == Width && height == Height)
		{
			return Clone();
		}
		byte[][] array = new byte[Layers.Length][];
		for (int i = 0; i < array.Length; i++)
		{
			byte[] array2 = Layers[i];
			byte[] array3 = (array[i] = new byte[width * height]);
			for (int j = 0; j < height; j++)
			{
				for (int k = 0; k < width; k++)
				{
					float num = ((float)k + 0.5f) * (float)Width / (float)width - 0.5f;
					float num2 = ((float)j + 0.5f) * (float)Height / (float)height - 0.5f;
					int num3 = Math.Clamp((int)MathF.Floor(num), 0, Width - 1);
					int num4 = Math.Clamp((int)MathF.Floor(num2), 0, Height - 1);
					int num5 = Math.Min(num3 + 1, Width - 1);
					int num6 = Math.Min(num4 + 1, Height - 1);
					float num7 = Math.Clamp(num - (float)num3, 0f, 1f);
					float num8 = Math.Clamp(num2 - (float)num4, 0f, 1f);
					float x = ((float)(int)array2[num4 * Width + num3] * (1f - num7) + (float)(int)array2[num4 * Width + num5] * num7) * (1f - num8) + ((float)(int)array2[num6 * Width + num3] * (1f - num7) + (float)(int)array2[num6 * Width + num5] * num7) * num8;
					array3[j * width + k] = (byte)Math.Clamp(MathF.Round(x), 0f, 255f);
				}
			}
		}
		return new TerrainPaintLayers
		{
			Width = width,
			Height = height,
			Span = Span,
			Layers = array
		};
	}

	public int Dominant(int x, int y)
	{
		int num = y * Width + x;
		float num2 = 1f;
		int result = 0;
		float num3 = -1f;
		for (int num4 = Layers.Length - 1; num4 >= 0; num4--)
		{
			float num5 = ((num4 == 0) ? 1f : ((float)(int)Layers[num4][num] / 255f));
			float num6 = num2 * num5;
			if (num6 > num3)
			{
				num3 = num6;
				result = num4;
			}
			num2 *= 1f - num5;
			if (num2 <= num3)
			{
				break;
			}
		}
		return result;
	}
}
