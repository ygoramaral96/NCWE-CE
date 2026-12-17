// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace NCWE.Core.Terrain;

public sealed class TerrainPaintEdit
{
	public required int Width { get; init; }

	public required int Height { get; init; }

	public required float Span { get; init; }

	public required byte[]?[] Layers { get; set; }

	public TerrainPaintLayers Resolve(TerrainBase @base)
	{
		TerrainPaintLayers terrainPaintLayers = ((Layers.Length >= @base.Paint.Count && Array.TrueForAll(Layers, (byte[] l) => l != null)) ? null : @base.Paint.Resample(Width, Height));
		if (terrainPaintLayers == null)
		{
			return new TerrainPaintLayers
			{
				Width = Width,
				Height = Height,
				Span = Span,
				Layers = Layers.Select((byte[] l) => l).ToArray()
			};
		}
		int num = Math.Max(Layers.Length, terrainPaintLayers.Count);
		byte[][] array = new byte[num][];
		int num3;
		object obj;
		for (int num2 = 0; num2 < num; array[num3] = (byte[])obj, num2++)
		{
			num3 = num2;
			if (num2 < Layers.Length)
			{
				byte[] array2 = Layers[num2];
				if (array2 != null)
				{
					obj = array2;
					continue;
				}
			}
			obj = ((num2 < terrainPaintLayers.Count) ? terrainPaintLayers.Layers[num2] : new byte[Width * Height]);
		}
		return new TerrainPaintLayers
		{
			Width = Width,
			Height = Height,
			Span = Span,
			Layers = array
		};
	}
}
