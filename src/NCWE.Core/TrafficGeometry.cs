// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core;

public static class TrafficGeometry
{
	public static float Length(IReadOnlyList<Vector3> points)
	{
		float num = 0f;
		for (int i = 1; i < points.Count; i++)
		{
			num += Vector3.Distance(points[i - 1], points[i]);
		}
		return num;
	}

	public static float[] Accumulated(IReadOnlyList<Vector3> points)
	{
		float[] array = new float[Math.Max(0, points.Count - 1)];
		float num = 0f;
		for (int i = 1; i < points.Count; i++)
		{
			num = (array[i - 1] = num + Vector3.Distance(points[i - 1], points[i]));
		}
		return array;
	}

	private static Vector2 Left(Vector2 direction)
	{
		return new Vector2(0f - direction.Y, direction.X);
	}

	private static Vector2 Direction(IReadOnlyList<Vector3> points, int i)
	{
		Vector2 vector = ((i > 0) ? (Flat(points[i]) - Flat(points[i - 1])) : Vector2.Zero);
		Vector2 vector2 = ((i < points.Count - 1) ? (Flat(points[i + 1]) - Flat(points[i])) : Vector2.Zero);
		if (vector.LengthSquared() > 1E-08f)
		{
			vector = Vector2.Normalize(vector);
		}
		if (vector2.LengthSquared() > 1E-08f)
		{
			vector2 = Vector2.Normalize(vector2);
		}
		Vector2 value = vector + vector2;
		if (!(value.LengthSquared() > 1E-08f))
		{
			if (!(vector2.LengthSquared() > 0f))
			{
				if (!(vector.LengthSquared() > 0f))
				{
					return Vector2.UnitX;
				}
				return vector;
			}
			return vector2;
		}
		return Vector2.Normalize(value);
		static Vector2 Flat(Vector3 v)
		{
			return new Vector2(v.X, v.Y);
		}
	}

	public static Vector2[] Polygon(IReadOnlyList<Vector3> points, float width)
	{
		int count = points.Count;
		Vector2[] array = new Vector2[2 * count];
		for (int i = 0; i < count; i++)
		{
			Vector2 vector = Left(Direction(points, i)) * (width / 2f);
			Vector2 vector2 = new Vector2(points[i].X, points[i].Y);
			array[i] = vector2 + vector;
			array[2 * count - 1 - i] = vector2 - vector;
		}
		return array;
	}

	public static float Station(IReadOnlyList<Vector3> points, Vector3 target)
	{
		float num = float.MaxValue;
		float result = 0f;
		float num2 = 0f;
		for (int i = 1; i < points.Count; i++)
		{
			Vector3 vector = points[i - 1];
			Vector3 vector2 = points[i] - vector;
			float num3 = vector2.Length();
			float num4 = ((num3 < 1E-06f) ? 0f : Math.Clamp(Vector3.Dot(target - vector, vector2) / (num3 * num3), 0f, 1f));
			float num5 = Vector3.DistanceSquared(vector + vector2 * num4, target);
			if (num5 < num)
			{
				num = num5;
				result = num2 + num4 * num3;
			}
			num2 += num3;
		}
		return result;
	}

	public static Vector3[] Offset(IReadOnlyList<Vector3> points, float left)
	{
		Vector3[] array = new Vector3[points.Count];
		for (int i = 0; i < points.Count; i++)
		{
			Vector2 vector = Left(Direction(points, i)) * left;
			array[i] = points[i] + new Vector3(vector.X, vector.Y, 0f);
		}
		return array;
	}

	public static Vector3[] Resample(IReadOnlyList<Vector3> points, float step)
	{
		List<Vector3> list = new List<Vector3> { points[0] };
		float num = 0f;
		for (int i = 1; i < points.Count; i++)
		{
			num += Vector3.Distance(points[i - 1], points[i]);
			if (num >= step && i < points.Count - 1)
			{
				list.Add(points[i]);
				num = 0f;
			}
		}
		if (points.Count > 1)
		{
			list.Add(points[points.Count - 1]);
		}
		return list.ToArray();
	}

	public static Vector2 StartDirection(IReadOnlyList<Vector3> points)
	{
		return Direction(points, 0);
	}

	public static Vector2 EndDirection(IReadOnlyList<Vector3> points)
	{
		return Direction(points, points.Count - 1);
	}
}
