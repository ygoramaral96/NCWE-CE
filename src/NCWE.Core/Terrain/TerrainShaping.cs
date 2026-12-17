// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core.Terrain;

public static class TerrainShaping
{
	private const float Round = 0.6f;

	public static float Apply(TerrainShape shape, float ground, float distance, float roadHeight)
	{
		float num = roadHeight - 0.2f;
		float num2 = distance - shape.Inner;
		if (num2 <= 0f)
		{
			return num;
		}
		float num3 = num2 * shape.Tangent;
		if (!(ground < num))
		{
			return SmoothMin(ground, num + num3);
		}
		return SmoothMax(ground, num - num3);
	}

	private static float SmoothMin(float a, float b)
	{
		float num = MathF.Max(0.6f - MathF.Abs(a - b), 0f) / 0.6f;
		return MathF.Min(a, b) - num * num * 0.6f * 0.25f;
	}

	private static float SmoothMax(float a, float b)
	{
		return 0f - SmoothMin(0f - a, 0f - b);
	}

	public static float Reach(TerrainShape shape, float heightDifference)
	{
		return shape.Inner + Math.Min(150f, (MathF.Abs(heightDifference) + 0.2f + 0.6f) / shape.Tangent) + 1f;
	}

	public static ShapeField? Rasterize(TerrainShape shape, TerrainCell cell, float reach)
	{
		Vector3[] line = shape.Line;
		if (line.Length < 2)
		{
			return null;
		}
		Vector2 minimum = cell.Minimum;
		float[] array = null;
		float[] array2 = null;
		for (int i = 0; i + 1 < line.Length; i++)
		{
			Vector2 vector = new Vector2(line[i].X, line[i].Y);
			Vector2 vector2 = new Vector2(line[i + 1].X, line[i + 1].Y);
			Vector2 vector3 = Vector2.Min(vector, vector2) - new Vector2(reach) - minimum;
			Vector2 vector4 = Vector2.Max(vector, vector2) + new Vector2(reach) - minimum;
			int num = Math.Max(0, (int)MathF.Floor(vector3.X / 0.5f));
			int num2 = Math.Min(256, (int)MathF.Ceiling(vector4.X / 0.5f));
			int num3 = Math.Max(0, (int)MathF.Floor(vector3.Y / 0.5f));
			int num4 = Math.Min(256, (int)MathF.Ceiling(vector4.Y / 0.5f));
			if (num > num2 || num3 > num4)
			{
				continue;
			}
			Vector2 vector5 = vector2 - vector;
			float num5 = vector5.LengthSquared();
			for (int j = num3; j <= num4; j++)
			{
				for (int k = num; k <= num2; k++)
				{
					Vector2 vector6 = minimum + new Vector2((float)k * 0.5f, (float)j * 0.5f);
					float num6 = ((num5 < 1E-08f) ? 0f : Math.Clamp(Vector2.Dot(vector6 - vector, vector5) / num5, 0f, 1f));
					float num7 = Vector2.Distance(vector6, vector + vector5 * num6);
					if (!(num7 > reach))
					{
						if (array == null)
						{
							array = new float[66049];
							array2 = new float[66049];
							Array.Fill(array, float.PositiveInfinity);
							Array.Fill(array2, float.NaN);
						}
						int num8 = TerrainBase.Index(k, j);
						if (!(num7 >= array[num8]))
						{
							array[num8] = num7;
							array2[num8] = float.Lerp(line[i].Z, line[i + 1].Z, num6);
						}
					}
				}
			}
		}
		if (array != null)
		{
			return new ShapeField(shape, array, array2);
		}
		return null;
	}

	public static float Apply(IReadOnlyList<ShapeField> fields, int index, float ground)
	{
		foreach (ShapeField field in fields)
		{
			if (!float.IsNaN(field.Height[index]))
			{
				ground = Apply(field.Shape, ground, field.Distance[index], field.Height[index]);
			}
		}
		return ground;
	}

	public static bool ClearsPlants(IReadOnlyList<ShapeField> fields, int index)
	{
		foreach (ShapeField field in fields)
		{
			if (field.Shape.ClearPlants && field.Distance[index] <= field.Shape.HalfWidth + 0.5f)
			{
				return true;
			}
		}
		return false;
	}
}
