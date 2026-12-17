// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public static class UvPack
{
	public static void Pack(UvMap map, IReadOnlyList<List<int>> islands, Vector2[] uv, float margin = 0.005f, bool rotate = true)
	{
		if (islands.Count == 0)
		{
			return;
		}
		margin = Math.Clamp(margin, 0f, 0.2f);
		List<(List<int> Faces, Vector2 Size)> boxes = new List<(List<int>, Vector2)>();
		foreach (List<int> island in islands)
		{
			int[] array = CornersOf(island).ToArray();
			int[] array2;
			if (rotate)
			{
				float num = MinimumRectangleAngle(array.Select((int c) => uv[c]).ToList());
				(Vector2, Vector2) tuple = UvMap.Bounds(array.Select((int c) => uv[c]));
				Vector2 centerPoint = (tuple.Item1 + tuple.Item2) / 2f;
				Matrix3x2 matrix = Matrix3x2.CreateRotation(0f - num, centerPoint);
				array2 = array;
				foreach (int num3 in array2)
				{
					uv[num3] = Vector2.Transform(uv[num3], matrix);
				}
				(Vector2, Vector2) tuple2 = UvMap.Bounds(array.Select((int c) => uv[c]));
				if (tuple2.Item2.Y - tuple2.Item1.Y > tuple2.Item2.X - tuple2.Item1.X)
				{
					Matrix3x2 matrix2 = Matrix3x2.CreateRotation((float)Math.PI / 2f, (tuple2.Item1 + tuple2.Item2) / 2f);
					array2 = array;
					foreach (int num4 in array2)
					{
						uv[num4] = Vector2.Transform(uv[num4], matrix2);
					}
				}
			}
			(Vector2, Vector2) tuple3 = UvMap.Bounds(array.Select((int c) => uv[c]));
			array2 = array;
			foreach (int num5 in array2)
			{
				uv[num5] -= tuple3.Item1;
			}
			boxes.Add((island, Vector2.Max(tuple3.Item2 - tuple3.Item1, new Vector2(1E-06f))));
		}
		int[] order = (from i in Enumerable.Range(0, boxes.Count)
			orderby boxes[i].Size.Y descending, boxes[i].Size.X descending
			select i).ToArray();
		float num6 = boxes.Max(((List<int> Faces, Vector2 Size) b) => MathF.Max(b.Size.X, b.Size.Y));
		float num7 = 0f;
		float num8 = (1f - margin) / num6;
		Vector2[] array3 = null;
		for (int num9 = 0; num9 < 40; num9++)
		{
			float num10 = ((num9 == 0) ? num8 : ((num7 + num8) / 2f));
			Vector2[] array4 = Place(boxes, order, num10, margin);
			if (array4 != null)
			{
				num7 = num10;
				array3 = array4;
				if (num9 == 0)
				{
					break;
				}
			}
			else
			{
				num8 = num10;
			}
		}
		if (array3 == null)
		{
			num7 = MathF.Max(num7, 0.0001f);
			array3 = Place(boxes, order, num7, margin) ?? new Vector2[boxes.Count];
		}
		for (int num11 = 0; num11 < boxes.Count; num11++)
		{
			foreach (int item in CornersOf(boxes[num11].Faces))
			{
				uv[item] = uv[item] * num7 + array3[num11];
			}
		}
	}

	private static IEnumerable<int> CornersOf(IEnumerable<int> faces)
	{
		foreach (int f in faces)
		{
			yield return f * 3;
			yield return f * 3 + 1;
			yield return f * 3 + 2;
		}
	}

	private static Vector2[]? Place(List<(List<int> Faces, Vector2 Size)> boxes, int[] order, float s, float margin)
	{
		Vector2[] array = new Vector2[boxes.Count];
		float num = margin;
		float num2 = margin;
		float num3 = 0f;
		foreach (int num4 in order)
		{
			Vector2 vector = boxes[num4].Size * s;
			if (num + vector.X + margin > 1.000001f)
			{
				num = margin;
				num2 += num3 + margin;
				num3 = 0f;
			}
			if (num + vector.X + margin > 1.000001f || num2 + vector.Y + margin > 1.000001f)
			{
				return null;
			}
			array[num4] = new Vector2(num, num2);
			num += vector.X + margin;
			num3 = MathF.Max(num3, vector.Y);
		}
		return array;
	}

	public static float MinimumRectangleAngle(List<Vector2> points)
	{
		List<Vector2> list = ConvexHull(points);
		if (list.Count < 3)
		{
			return 0f;
		}
		float num = float.PositiveInfinity;
		float result = 0f;
		for (int i = 0; i < list.Count; i++)
		{
			Vector2 vector = list[(i + 1) % list.Count] - list[i];
			if (vector.LengthSquared() < 1E-14f)
			{
				continue;
			}
			float num2 = MathF.Atan2(vector.Y, vector.X);
			Matrix3x2 matrix = Matrix3x2.CreateRotation(0f - num2);
			Vector2 value = new Vector2(float.PositiveInfinity);
			Vector2 value2 = new Vector2(float.NegativeInfinity);
			foreach (Vector2 item in list)
			{
				Vector2 value3 = Vector2.Transform(item, matrix);
				value = Vector2.Min(value, value3);
				value2 = Vector2.Max(value2, value3);
			}
			float num3 = (value2.X - value.X) * (value2.Y - value.Y);
			if (num3 < num - 1E-09f)
			{
				num = num3;
				result = num2;
			}
		}
		return result;
	}

	public static List<Vector2> ConvexHull(List<Vector2> points)
	{
		List<Vector2> list = (from v in points.Distinct()
			orderby v.X, v.Y
			select v).ToList();
		if (list.Count < 3)
		{
			return list;
		}
		List<Vector2> list2 = new List<Vector2>();
		foreach (Vector2 item in list)
		{
			while (list2.Count >= 2)
			{
				if (!(Cross(list2[list2.Count - 2], list2[list2.Count - 1], item) <= 0f))
				{
					break;
				}
				list2.RemoveAt(list2.Count - 1);
			}
			list2.Add(item);
		}
		int num = list2.Count + 1;
		for (int num2 = list.Count - 2; num2 >= 0; num2--)
		{
			while (list2.Count >= num)
			{
				if (!(Cross(list2[list2.Count - 2], list2[list2.Count - 1], list[num2]) <= 0f))
				{
					break;
				}
				list2.RemoveAt(list2.Count - 1);
			}
			list2.Add(list[num2]);
		}
		list2.RemoveAt(list2.Count - 1);
		return list2;
		static float Cross(Vector2 o, Vector2 a, Vector2 b)
		{
			return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
		}
	}
}
