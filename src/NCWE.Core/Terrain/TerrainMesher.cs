// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Terrain;

public static class TerrainMesher
{
	public sealed record Chunk(Vector3[] Positions, ushort[] Indices);

	public const int Grid = 129;

	public const int ChunkQuads = 64;

	public static float[] Heights(TerrainBase @base, TerrainCellEdit? edit)
	{
		float[] array = new float[16641];
		for (int i = 0; i < 129; i++)
		{
			for (int j = 0; j < 129; j++)
			{
				int x = j * 2;
				int y = i * 2;
				float num = @base.VisualAt(x, y);
				if (float.IsNaN(num))
				{
					num = Nearest(@base, x, y);
				}
				float[] array2 = edit?.Height;
				if (array2 != null)
				{
					num += array2[TerrainBase.Index(x, y)];
				}
				array[i * 129 + j] = num;
			}
		}
		return array;
	}

	private static float Nearest(TerrainBase @base, int x, int y)
	{
		for (int i = 1; i < 16; i++)
		{
			for (int j = -i; j <= i; j++)
			{
				for (int k = -i; k <= i; k++)
				{
					int num = x + k;
					int num2 = y + j;
					if (num >= 0 && num2 >= 0 && num < 257 && num2 < 257)
					{
						float num3 = @base.VisualAt(num, num2);
						if (!float.IsNaN(num3))
						{
							return num3;
						}
					}
				}
			}
		}
		return 0f;
	}

	public static bool Drawn(TerrainBase @base, TerrainCellEdit? edit, int qx, int qy)
	{
		int num = qy * 128 + qx;
		if (@base.Covered[num])
		{
			if (edit == null)
			{
				return true;
			}
			bool[]? holes = edit.Holes;
			return ((holes != null) ? new bool?(holes[num]) : ((bool?)null)) != true;
		}
		return false;
	}

	public static IReadOnlyList<Chunk> Build(TerrainBase @base, TerrainCellEdit? edit, bool keepVertices = false)
	{
		float[] heights = Heights(@base, edit);
		List<Chunk> list = new List<Chunk>();
		int cy;
		for (cy = 0; cy < 128; cy += 64)
		{
			int cx;
			for (cx = 0; cx < 128; cx += 64)
			{
				int[] remap = new int[4225];
				Array.Fill(remap, -1);
				List<Vector3> positions = new List<Vector3>();
				List<ushort> list2 = new List<ushort>();
				if (keepVertices)
				{
					bool flag = false;
					for (int i = cy; i < cy + 64; i++)
					{
						if (flag)
						{
							break;
						}
						for (int j = cx; j < cx + 64; j++)
						{
							if (flag)
							{
								break;
							}
							flag = @base.Covered[i * 128 + j];
						}
					}
					if (!flag)
					{
						continue;
					}
					for (int k = cy; k <= cy + 64; k++)
					{
						for (int l = cx; l <= cx + 64; l++)
						{
							Vertex(l, k);
						}
					}
				}
				for (int m = cy; m < cy + 64; m++)
				{
					for (int n = cx; n < cx + 64; n++)
					{
						if (Drawn(@base, edit, n, m))
						{
							ushort num = Vertex(n, m);
							ushort num2 = Vertex(n + 1, m);
							ushort num3 = Vertex(n, m + 1);
							ushort num4 = Vertex(n + 1, m + 1);
							list2.AddRange(new _003C_003Ez__ReadOnlyArray<ushort>(new ushort[6] { num, num3, num2, num2, num3, num4 }));
						}
					}
				}
				if (list2.Count > 0 || (keepVertices && positions.Count > 0))
				{
					if (list2.Count == 0)
					{
						list2.AddRange(new _003C_003Ez__ReadOnlyArray<ushort>(new ushort[3]));
					}
					list.Add(new Chunk(positions.ToArray(), list2.ToArray()));
				}
				ushort Vertex(int num7, int num6)
				{
					int num5 = (num6 - cy) * 65 + (num7 - cx);
					if (remap[num5] < 0)
					{
						remap[num5] = positions.Count;
						positions.Add(new Vector3((float)num7 - 64f, (float)num6 - 64f, heights[num6 * 129 + num7]));
					}
					return (ushort)remap[num5];
				}
			}
		}
		return list;
	}

	public static Vector3 Normal(float[] heights, int i, int j)
	{
		float num = heights[j * 129 + Math.Max(0, i - 1)];
		float num2 = heights[j * 129 + Math.Min(128, i + 1)];
		float num3 = heights[Math.Max(0, j - 1) * 129 + i];
		float num4 = heights[Math.Min(128, j + 1) * 129 + i];
		float num5 = (num2 - num) / ((float)(Math.Min(128, i + 1) - Math.Max(0, i - 1)) * 1f);
		float num6 = (num4 - num3) / ((float)(Math.Min(128, j + 1) - Math.Max(0, j - 1)) * 1f);
		return Vector3.Normalize(new Vector3(0f - num5, 0f - num6, 1f));
	}

	public static MeshAsset Preview(TerrainBase @base, TerrainCellEdit? edit, string resourcePath, int generation, bool keepVertices = false)
	{
		float[] heights = Heights(@base, edit);
		List<MeshPart> list = new List<MeshPart>();
		foreach (Chunk item2 in Build(@base, edit, keepVertices))
		{
			MeshVertex[] array = new MeshVertex[item2.Positions.Length];
			for (int i = 0; i < array.Length; i++)
			{
				Vector3 p = item2.Positions[i];
				int i2 = (int)MathF.Round(p.X + 64f);
				int j = (int)MathF.Round(p.Y + 64f);
				Vector3 p2 = Normal(heights, i2, j);
				array[i] = new MeshVertex(Coordinates.GameToView(p), Coordinates.GameToView(p2));
			}
			MeshPart item = new MeshPart($"Terrain chunk {list.Count}", 1u, array, ((IEnumerable<ushort>)item2.Indices).Select((Func<ushort, uint>)((ushort result) => result)).ToArray());
			list.Add(item);
		}
		if (list.Count == 0)
		{
			Vector3 position = Coordinates.GameToView(new Vector3(0f, 0f, -10000f));
			list.Add(new MeshPart("Terrain (all cut)", 1u, new MeshVertex[3]
			{
				new MeshVertex(position, Vector3.UnitY),
				new MeshVertex(position, Vector3.UnitY),
				new MeshVertex(position, Vector3.UnitY)
			}, new uint[3] { 0u, 1u, 2u }));
		}
		Bounds3 bounds = Bounds3.From(from v in list.SelectMany((MeshPart meshPart) => meshPart.Vertices)
			select v.Position);
		Vector4 element = new Vector4(0.34f, 0.27f, 0.19f, 1f);
		return new MeshAsset(resourcePath, $"terrain-edit:{@base.Cell}:{generation}", list.ToArray(), bounds, "NCWE terrain edit", 0.0)
		{
			AppearanceColors = new Dictionary<string, Vector4[]> { ["default"] = Enumerable.Repeat(element, list.Count).ToArray() }
		};
	}
}
