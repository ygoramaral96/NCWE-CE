// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NCWE.Core.Terrain;

public static class TerrainTextures
{
	public static TextureData Rgba8(int width, int height, byte[] rgba, bool srgb = false)
	{
		List<byte[]> list = new List<byte[]> { rgba };
		List<int> list2 = new List<int> { width * 4 };
		int num = width;
		int num2 = height;
		while (num > 1 || num2 > 1)
		{
			int num3 = Math.Max(1, num / 2);
			int num4 = Math.Max(1, num2 / 2);
			byte[] array = list[list.Count - 1];
			byte[] array2 = new byte[num3 * num4 * 4];
			for (int i = 0; i < num4; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					int num5 = Math.Min(j * 2, num - 1);
					int num6 = Math.Min(j * 2 + 1, num - 1);
					int num7 = Math.Min(i * 2, num2 - 1);
					int num8 = Math.Min(i * 2 + 1, num2 - 1);
					for (int k = 0; k < 4; k++)
					{
						array2[(i * num3 + j) * 4 + k] = (byte)((array[(num7 * num + num5) * 4 + k] + array[(num7 * num + num6) * 4 + k] + array[(num8 * num + num5) * 4 + k] + array[(num8 * num + num6) * 4 + k] + 2) / 4);
					}
				}
			}
			list.Add(array2);
			list2.Add(num3 * 4);
			num = num3;
			num2 = num4;
		}
		return new TextureData(width, height, TextureEncoding.Rgba8, srgb, list.ToArray(), list2.ToArray());
	}

	public static MaskData Mask(TerrainPaintLayers layers)
	{
		byte[] array = new byte[layers.Width * layers.Height * layers.Count];
		for (int i = 0; i < layers.Count; i++)
		{
			layers.Layers[i].CopyTo(array, i * layers.Width * layers.Height);
		}
		return new MaskData(layers.Width, layers.Height, layers.Count, array);
	}
}
