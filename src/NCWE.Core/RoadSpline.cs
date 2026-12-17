// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class RoadSpline
{
	public static Vector3[] Sample(ImmutableArray<Vector3> points, float step = 0.25f)
	{
		if (points.IsDefault || points.Length == 0)
		{
			return Array.Empty<Vector3>();
		}
		if (points.Length == 1)
		{
			return new Vector3[1] { points[0] };
		}
		List<Vector3> list = new List<Vector3> { points[0] };
		for (int i = 0; i + 1 < points.Length; i++)
		{
			Vector3 vector = points[i];
			Vector3 vector2 = points[i + 1];
			Vector3 p = ((i > 0) ? points[i - 1] : (2f * vector - vector2));
			Vector3 p2 = ((i + 2 < points.Length) ? points[i + 2] : (2f * vector2 - vector));
			int num = Math.Clamp((int)MathF.Ceiling(Vector3.Distance(vector, vector2) / step), 1, 4096);
			for (int j = 1; j <= num; j++)
			{
				list.Add(CatmullRom(p, vector, vector2, p2, (float)j / (float)num));
			}
		}
		return list.ToArray();
	}

	public static List<(int Segment, Vector3 Point)> SampleSegments(ImmutableArray<Vector3> points, float step = 0.25f)
	{
		List<(int, Vector3)> list = new List<(int, Vector3)>();
		if (points.IsDefault || points.Length < 2)
		{
			return list;
		}
		list.Add((0, points[0]));
		for (int i = 0; i + 1 < points.Length; i++)
		{
			Vector3 vector = points[i];
			Vector3 vector2 = points[i + 1];
			Vector3 p = ((i > 0) ? points[i - 1] : (2f * vector - vector2));
			Vector3 p2 = ((i + 2 < points.Length) ? points[i + 2] : (2f * vector2 - vector));
			int num = Math.Clamp((int)MathF.Ceiling(Vector3.Distance(vector, vector2) / step), 1, 4096);
			for (int j = 1; j <= num; j++)
			{
				list.Add((i, CatmullRom(p, vector, vector2, p2, (float)j / (float)num)));
			}
		}
		return list;
	}

	public static Vector3 StartDirection(ImmutableArray<Vector3> points)
	{
		return EndDirection(ImmutableCollectionsMarshal.AsImmutableArray(points.Take(3).Reverse().ToArray())) * -1f;
	}

	public static Vector3 EndDirection(ImmutableArray<Vector3> points)
	{
		if (points.IsDefault || points.Length < 2)
		{
			return Vector3.UnitY;
		}
		Vector3[] array = Sample(ImmutableCollectionsMarshal.AsImmutableArray(points.Skip(Math.Max(0, points.Length - 3)).ToArray()), 0.5f);
		Vector3 value = array[^1] - array[Math.Max(0, array.Length - 3)];
		if (!(value.LengthSquared() < 1E-08f))
		{
			return Vector3.Normalize(value);
		}
		return Vector3.UnitY;
	}

	public static float Length(IReadOnlyList<Vector3> polyline)
	{
		float num = 0f;
		for (int i = 1; i < polyline.Count; i++)
		{
			num += Vector3.Distance(polyline[i - 1], polyline[i]);
		}
		return num;
	}

	public static float TightestRadius(ImmutableArray<Vector3> points, float spacing = 2f)
	{
		Vector3[] array = Sample(points);
		List<Vector2> list = new List<Vector2>();
		float num = float.MaxValue;
		for (int i = 0; i < array.Length; i++)
		{
			if (i > 0)
			{
				num += Vector2.Distance(new Vector2(array[i - 1].X, array[i - 1].Y), new Vector2(array[i].X, array[i].Y));
			}
			if (num >= spacing)
			{
				list.Add(new Vector2(array[i].X, array[i].Y));
				num = 0f;
			}
		}
		if (array.Length > 1 && num >= spacing / 2f)
		{
			list.Add(new Vector2(array[^1].X, array[^1].Y));
		}
		float num2 = float.PositiveInfinity;
		for (int j = 1; j + 1 < list.Count; j++)
		{
			Vector2 vector = list[j - 1];
			Vector2 vector2 = list[j];
			Vector2 vector3 = list[j + 1];
			float num3 = MathF.Abs((vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector2.Y - vector.Y) * (vector3.X - vector.X));
			if (!(num3 < 1E-06f))
			{
				num2 = MathF.Min(num2, Vector2.Distance(vector, vector2) * Vector2.Distance(vector2, vector3) * Vector2.Distance(vector3, vector) / (2f * num3));
			}
		}
		return num2;
	}

	private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
	{
		float num = 0f;
		float num2 = Knot(num, p0, p1);
		float num3 = Knot(num2, p1, p2);
		float num4 = Knot(num3, p2, p3);
		float num5 = num2 + (num3 - num2) * u;
		Vector3 vector = (num2 - num5) / (num2 - num) * p0 + (num5 - num) / (num2 - num) * p1;
		Vector3 vector2 = (num3 - num5) / (num3 - num2) * p1 + (num5 - num2) / (num3 - num2) * p2;
		Vector3 vector3 = (num4 - num5) / (num4 - num3) * p2 + (num5 - num3) / (num4 - num3) * p3;
		Vector3 vector4 = (num3 - num5) / (num3 - num) * vector + (num5 - num) / (num3 - num) * vector2;
		Vector3 vector5 = (num4 - num5) / (num4 - num2) * vector2 + (num5 - num2) / (num4 - num2) * vector3;
		return (num3 - num5) / (num3 - num2) * vector4 + (num5 - num2) / (num3 - num2) * vector5;
		static float Knot(float t, Vector3 a, Vector3 b)
		{
			return t + MathF.Max(MathF.Sqrt(Vector3.Distance(a, b)), 0.0001f);
		}
	}
}
