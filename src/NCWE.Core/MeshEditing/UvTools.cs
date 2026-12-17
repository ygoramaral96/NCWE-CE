// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.MeshEditing;

public static class UvTools
{
	public static IEnumerable<int> Corners(IEnumerable<int> faces)
	{
		foreach (int f in faces)
		{
			yield return f * 3;
			yield return f * 3 + 1;
			yield return f * 3 + 2;
		}
	}

	public static void FixOrientation(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv)
	{
		double num = 0.0;
		foreach (int face in faces)
		{
			num += (double)(map.AreaUv(face, uv) * (float)map.FaceWinding[face]);
		}
		if (num * (double)map.Orientation >= 0.0)
		{
			return;
		}
		(Vector2, Vector2) tuple = UvMap.Bounds(from c in Corners(faces)
			select uv[c]);
		float num2 = (tuple.Item1.X + tuple.Item2.X) / 2f;
		foreach (int item in Corners(faces))
		{
			uv[item] = new Vector2(2f * num2 - uv[item].X, uv[item].Y);
		}
	}

	public static void ScaleToDensity(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, float density)
	{
		float num = map.Density(faces, uv);
		if (num < 1E-09f || density <= 0f)
		{
			return;
		}
		float num2 = density / num;
		(Vector2, Vector2) tuple = UvMap.Bounds(from c in Corners(faces)
			select uv[c]);
		Vector2 vector = (tuple.Item1 + tuple.Item2) / 2f;
		foreach (int item in Corners(faces))
		{
			uv[item] = vector + (uv[item] - vector) * num2;
		}
	}

	public static void MoveTo(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, Vector2 min)
	{
		(Vector2, Vector2) tuple = UvMap.Bounds(from c in Corners(faces)
			select uv[c]);
		foreach (int item in Corners(faces))
		{
			uv[item] += min - tuple.Item1;
		}
	}

	public static void Transform(IEnumerable<int> corners, Vector2[] uv, Matrix3x2 matrix)
	{
		foreach (int corner in corners)
		{
			uv[corner] = Vector2.Transform(uv[corner], matrix);
		}
	}

	public static void FitToTile(IEnumerable<int> corners, Vector2[] uv, bool preserveAspect = true, float margin = 0f)
	{
		int[] array = corners.Distinct().ToArray();
		if (array.Length != 0)
		{
			if (!float.IsFinite(margin) || margin < 0f || margin >= 0.5f)
			{
				throw new ArgumentOutOfRangeException("margin");
			}
			(Vector2, Vector2) tuple = UvMap.Bounds(array.Select((int c) => uv[c]));
			Vector2 vector = tuple.Item2 - tuple.Item1;
			if (MathF.Max(vector.X, vector.Y) < 1E-10f)
			{
				throw new InvalidOperationException("The UVs have no area. Project or unwrap them first.");
			}
			Vector2 vector2 = (preserveAspect ? new Vector2((1f - 2f * margin) / MathF.Max(vector.X, vector.Y)) : new Vector2((vector.X > 1E-10f) ? ((1f - 2f * margin) / vector.X) : 1f, (vector.Y > 1E-10f) ? ((1f - 2f * margin) / vector.Y) : 1f));
			Vector2 vector3 = (tuple.Item1 + tuple.Item2) / 2f;
			int[] array2 = array;
			foreach (int num2 in array2)
			{
				uv[num2] = (uv[num2] - vector3) * vector2 + new Vector2(0.5f);
			}
		}
	}

	public static Vector2 Center(IEnumerable<int> corners, Vector2[] uv)
	{
		(Vector2, Vector2) tuple = UvMap.Bounds(corners.Select((int c) => uv[c]));
		return (tuple.Item1 + tuple.Item2) / 2f;
	}

	public static Vector3 Normal(UvMap map, int f)
	{
		Vector3 value = Vector3.Cross(map.Position[f * 3 + 1] - map.Position[f * 3], map.Position[f * 3 + 2] - map.Position[f * 3]) * map.FaceWinding[f];
		if (!(value.LengthSquared() > 1E-20f))
		{
			return Vector3.UnitY;
		}
		return Vector3.Normalize(value);
	}

	public static void Planar(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, Vector3? along = null, float density = 1f)
	{
		Vector3 value = along ?? faces.Aggregate(Vector3.Zero, (Vector3 s, int f) => s + Normal(map, f) * map.Area3D(f));
		if (value.LengthSquared() < 1E-12f)
		{
			value = Vector3.UnitZ;
		}
		value = Vector3.Normalize(value);
		var (vector, vector2) = Axes(value);
		foreach (int item in Corners(faces))
		{
			uv[item] = new Vector2(Vector3.Dot(map.Position[item], vector), Vector3.Dot(map.Position[item], vector2)) * density;
		}
		FixOrientation(map, faces, uv);
	}

	public static (Vector3 U, Vector3 V) Axes(Vector3 n)
	{
		Vector3 vector = ((MathF.Abs(n.Y) < 0.95f) ? Vector3.UnitY : Vector3.UnitZ);
		Vector3 vector2 = Vector3.Normalize(Vector3.Cross(vector, n));
		Vector3 vector3 = Vector3.Normalize(Vector3.Cross(n, vector2));
		if (Vector3.Dot(vector3, vector) > 0f)
		{
			vector3 = -vector3;
		}
		return (U: vector2, V: vector3);
	}

	public static void Cube(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, float size = 1f, Vector3 center = default(Vector3))
	{
		float num = ((size > 1E-06f) ? (1f / size) : 1f);
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		foreach (int face in faces)
		{
			Vector3 value = Normal(map, face);
			Vector3 vector = Vector3.Abs(value);
			int key;
			if (vector.X >= vector.Y && vector.X >= vector.Z)
			{
				key = ((!(value.X >= 0f)) ? 1 : 0);
			}
			else if (vector.Y >= vector.Z)
			{
				key = ((value.Y >= 0f) ? 2 : 3);
			}
			else
			{
				key = ((value.Z >= 0f) ? 4 : 5);
			}
			if (!dictionary.TryGetValue(key, out var value2))
			{
				value2 = (dictionary[key] = new List<int>());
			}
			value2.Add(face);
		}
		foreach (var (num3, faces2) in dictionary)
		{
			var (vector2, vector3) = Axes(num3 switch
			{
				0 => Vector3.UnitX, 
				1 => -Vector3.UnitX, 
				2 => Vector3.UnitY, 
				3 => -Vector3.UnitY, 
				4 => Vector3.UnitZ, 
				_ => -Vector3.UnitZ, 
			});
			foreach (int item in Corners(faces2))
			{
				Vector3 vector4 = map.Position[item] - center;
				uv[item] = new Vector2(Vector3.Dot(vector4, vector2), Vector3.Dot(vector4, vector3)) * num;
			}
			FixOrientation(map, faces2, uv);
		}
	}

	public static void Cylinder(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, Vector3 axis, Vector3 center, bool fit = false)
	{
		axis = ((axis.LengthSquared() > 1E-12f) ? Vector3.Normalize(axis) : Vector3.UnitY);
		Vector3 item = Axes(axis).U;
		Vector3 vector = Vector3.Cross(axis, item);
		float num = 0f;
		float num2 = float.PositiveInfinity;
		float num3 = float.NegativeInfinity;
		foreach (int item2 in Corners(faces))
		{
			Vector3 vector2 = map.Position[item2] - center;
			float num4 = Vector3.Dot(vector2, axis);
			num = MathF.Max(num, (vector2 - axis * num4).Length());
			num2 = MathF.Min(num2, num4);
			num3 = MathF.Max(num3, num4);
		}
		if (num < 1E-06f)
		{
			num = 1f;
		}
		float num5 = (fit ? (1f / (2f * (float)Math.PI)) : num);
		float num6 = ((fit && num3 > num2) ? (1f / (num3 - num2)) : 1f);
		foreach (int face in faces)
		{
			for (int i = 0; i < 3; i++)
			{
				int num7 = face * 3 + i;
				Vector3 vector3 = map.Position[num7] - center;
				float num8 = Vector3.Dot(vector3, axis);
				float num9 = MathF.Atan2(Vector3.Dot(vector3, vector), Vector3.Dot(vector3, item));
				uv[num7] = new Vector2(num9 * num5, (0f - (num8 - (fit ? num3 : 0f))) * num6);
			}
			Wrap(uv, face, (float)Math.PI * 2f * num5, 0);
		}
		FixOrientation(map, faces, uv);
	}

	public static void Sphere(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, Vector3 axis, Vector3 center)
	{
		axis = ((axis.LengthSquared() > 1E-12f) ? Vector3.Normalize(axis) : Vector3.UnitY);
		Vector3 item = Axes(axis).U;
		Vector3 vector = Vector3.Cross(axis, item);
		foreach (int face in faces)
		{
			for (int i = 0; i < 3; i++)
			{
				int num = face * 3 + i;
				Vector3 vector2 = map.Position[num] - center;
				float num2 = vector2.Length();
				float num3 = ((num2 > 1E-09f) ? MathF.Acos(Math.Clamp(Vector3.Dot(vector2, axis) / num2, -1f, 1f)) : 0f);
				float num4 = MathF.Atan2(Vector3.Dot(vector2, vector), Vector3.Dot(vector2, item));
				uv[num] = new Vector2(num4 / ((float)Math.PI * 2f) + 0.5f, num3 / (float)Math.PI);
			}
			Wrap(uv, face, 1f, 0);
		}
		FixOrientation(map, faces, uv);
	}

	private static void Wrap(Vector2[] uv, int f, float period, int axis)
	{
		float num = MathF.Min(uv[f * 3].X, MathF.Min(uv[f * 3 + 1].X, uv[f * 3 + 2].X));
		float num2 = MathF.Max(uv[f * 3].X, MathF.Max(uv[f * 3 + 1].X, uv[f * 3 + 2].X));
		if (num2 - num <= period / 2f)
		{
			return;
		}
		for (int i = 0; i < 3; i++)
		{
			if (uv[f * 3 + i].X < (num + num2) / 2f)
			{
				uv[f * 3 + i].X += period;
			}
		}
	}

	public static void FromView(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, Matrix4x4 meshToClip, bool bounds)
	{
		foreach (int item in Corners(faces))
		{
			Vector4 vector = Vector4.Transform(new Vector4(map.Position[item], 1f), meshToClip);
			float num = ((MathF.Abs(vector.W) > 1E-09f) ? vector.W : 1E-09f);
			uv[item] = new Vector2(vector.X / num * 0.5f + 0.5f, 0.5f - vector.Y / num * 0.5f);
		}
		if (!bounds)
		{
			return;
		}
		(Vector2, Vector2) tuple = UvMap.Bounds(from c in Corners(faces)
			select uv[c]);
		Vector2 vector2 = Vector2.Max(tuple.Item2 - tuple.Item1, new Vector2(1E-09f));
		foreach (int item2 in Corners(faces))
		{
			uv[item2] = (uv[item2] - tuple.Item1) / vector2;
		}
	}

	public static void Reset(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv)
	{
		faces.ToHashSet();
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		Dictionary<(int, int), List<int>> dictionary2 = new Dictionary<(int, int), List<int>>();
		foreach (int face in faces)
		{
			int num = 0;
			float num2 = -1f;
			for (int i = 0; i < 3; i++)
			{
				float num3 = Vector3.DistanceSquared(map.Position[face * 3 + i], map.Position[face * 3 + (i + 1) % 3]);
				if (num3 > num2)
				{
					num2 = num3;
					num = i;
				}
			}
			dictionary[face] = num;
			(int, int) key = UvMap.EdgeKey(map.PositionVertex[face * 3 + num], map.PositionVertex[face * 3 + (num + 1) % 3]);
			if (!dictionary2.TryGetValue(key, out var value))
			{
				value = (dictionary2[key] = new List<int>());
			}
			value.Add(face);
		}
		HashSet<int> done = new HashSet<int>();
		foreach (int f in faces)
		{
			if (done.Contains(f))
			{
				continue;
			}
			int num4 = dictionary[f];
			int num5 = f * 3 + num4;
			int num6 = f * 3 + (num4 + 1) % 3;
			int num7 = f * 3 + (num4 + 2) % 3;
			(int, int) key2 = UvMap.EdgeKey(map.PositionVertex[num5], map.PositionVertex[num6]);
			int num8 = dictionary2[key2].FirstOrDefault((int g) => g != f && !done.Contains(g), -1);
			uv[num7] = new Vector2(0f, 0f);
			uv[num5] = new Vector2(1f, 0f);
			uv[num6] = new Vector2(0f, 1f);
			done.Add(f);
			if (num8 >= 0)
			{
				done.Add(num8);
				for (int num9 = 0; num9 < 3; num9++)
				{
					int num10 = num8 * 3 + num9;
					ref Vector2 reference = ref uv[num10];
					Vector2 vector;
					if (map.PositionVertex[num10] == map.PositionVertex[num5])
					{
						vector = new Vector2(1f, 0f);
					}
					else
					{
						vector = ((map.PositionVertex[num10] == map.PositionVertex[num6]) ? new Vector2(0f, 1f) : new Vector2(1f, 1f));
					}
					reference = vector;
				}
				FixOrientation(map, new _003C_003Ez__ReadOnlyArray<int>(new int[2] { f, num8 }), uv);
			}
			else
			{
				FixOrientation(map, new _003C_003Ez__ReadOnlySingleElementList<int>(f), uv);
			}
		}
	}

	public static void Smart(UvMap map, IReadOnlyCollection<int> faces, Vector2[] uv, float angleDegrees = 66f, float margin = 0.005f)
	{
		float cos = MathF.Cos(Math.Clamp(angleDegrees, 1f, 89f) * (float)Math.PI / 180f);
		List<int> list = faces.OrderByDescending((int f) => map.Area3D(f)).ToList();
		List<List<int>> list2 = new List<List<int>>();
		while (list.Count > 0)
		{
			Vector3 direction = Normal(map, list[0]);
			for (int num = 0; num < 2; num++)
			{
				Vector3 zero = Vector3.Zero;
				foreach (int item in list)
				{
					Vector3 vector = Normal(map, item);
					if (Vector3.Dot(vector, direction) >= cos)
					{
						zero += vector * map.Area3D(item);
					}
				}
				if (zero.LengthSquared() > 1E-20f)
				{
					direction = Vector3.Normalize(zero);
				}
			}
			List<int> list3 = list.Where((int f) => Vector3.Dot(Normal(map, f), direction) >= cos).ToList();
			if (list3.Count == 0)
			{
				int num2 = 1;
				List<int> list4 = new List<int>(num2);
				CollectionsMarshal.SetCount(list4, num2);
				CollectionsMarshal.AsSpan(list4)[0] = list[0];
				list3 = list4;
			}
			HashSet<int> hashSet = list3.ToHashSet();
			list.RemoveAll(hashSet.Contains);
			var (vector2, vector3) = Axes(direction);
			foreach (int item2 in Corners(list3))
			{
				uv[item2] = new Vector2(Vector3.Dot(map.Position[item2], vector2), Vector3.Dot(map.Position[item2], vector3));
			}
			foreach (List<int> item3 in Connected(map, list3))
			{
				FixOrientation(map, item3, uv);
				list2.Add(item3);
			}
		}
		UvPack.Pack(map, list2, uv, margin);
	}

	public static List<List<int>> Connected(UvMap map, IReadOnlyCollection<int> faces)
	{
		Dictionary<int, int> parent = faces.ToDictionary((int f) => f, (int f) => f);
		Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
		foreach (int face in faces)
		{
			for (int num = 0; num < 3; num++)
			{
				(int, int) key = UvMap.EdgeKey(map.PositionVertex[face * 3 + num], map.PositionVertex[face * 3 + (num + 1) % 3]);
				if (dictionary.TryGetValue(key, out var value))
				{
					int num2 = Find(face);
					int num3 = Find(value);
					if (num2 != num3)
					{
						parent[num2] = num3;
					}
				}
				else
				{
					dictionary[key] = face;
				}
			}
		}
		return (from g in faces.GroupBy(Find)
			select g.ToList()).ToList();
		int Find(int x)
		{
			while (parent[x] != x)
			{
				int num4 = (parent[x] = parent[parent[x]]);
				x = num4;
			}
			return x;
		}
	}

	public static List<List<int>> Islands(UvMap map, IEnumerable<int> faces)
	{
		HashSet<int> hashSet = faces.Select((int f) => map.Island[f]).ToHashSet();
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		for (int num = 0; num < map.FaceCount; num++)
		{
			if (hashSet.Contains(map.Island[num]))
			{
				if (!dictionary.TryGetValue(map.Island[num], out var value))
				{
					value = (dictionary[map.Island[num]] = new List<int>());
				}
				value.Add(num);
			}
		}
		return dictionary.Values.ToList();
	}

	public static void AverageScale(UvMap map, IReadOnlyList<List<int>> islands, Vector2[] uv)
	{
		float density = map.Density(islands.SelectMany((List<int> i) => i), uv);
		foreach (List<int> island in islands)
		{
			ScaleToDensity(map, island, uv, density);
		}
	}

	public static void SetDensity(UvMap map, IReadOnlyList<List<int>> islands, Vector2[] uv, float pixelsPerMetre, int textureSize)
	{
		if (pixelsPerMetre <= 0f || textureSize <= 0)
		{
			return;
		}
		foreach (List<int> island in islands)
		{
			ScaleToDensity(map, island, uv, pixelsPerMetre / (float)textureSize);
		}
	}

	public static float PixelsPerMetre(UvMap map, IEnumerable<int> faces, Vector2[] uv, int textureSize)
	{
		return map.Density(faces, uv) * (float)textureSize;
	}

	public static void Align(IReadOnlyCollection<int> corners, Vector2[] uv, UvAlign mode)
	{
		if (corners.Count == 0)
		{
			return;
		}
		(Vector2, Vector2) tuple = UvMap.Bounds(corners.Select((int c) => uv[c]));
		float num = mode switch
		{
			UvAlign.Left => tuple.Item1.X, 
			UvAlign.Right => tuple.Item2.X, 
			UvAlign.Top => tuple.Item1.Y, 
			UvAlign.Bottom => tuple.Item2.Y, 
			UvAlign.CenterU => corners.Average((int c) => uv[c].X), 
			_ => corners.Average((int c) => uv[c].Y), 
		};
		bool flag = (((uint)mode <= 1u || mode == UvAlign.CenterU) ? true : false);
		bool flag2 = flag;
		foreach (int corner in corners)
		{
			uv[corner] = (flag2 ? new Vector2(num, uv[corner].Y) : new Vector2(uv[corner].X, num));
		}
	}

	public static void Weld(IReadOnlyCollection<int> corners, Vector2[] uv)
	{
		if (corners.Count == 0)
		{
			return;
		}
		Vector2 vector = corners.Aggregate(Vector2.Zero, (Vector2 s, int c) => s + uv[c]) / corners.Count;
		foreach (int corner in corners)
		{
			uv[corner] = vector;
		}
	}

	public static int MergeByDistance(IReadOnlyCollection<int> corners, Vector2[] uv, float distance)
	{
		List<int> list = corners.OrderBy((int c) => uv[c].X).ToList();
		Dictionary<int, int> parent = list.ToDictionary((int c) => c, (int c) => c);
		float num = distance * distance;
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			for (int num3 = num2 + 1; num3 < list.Count && uv[list[num3]].X - uv[list[num2]].X <= distance; num3++)
			{
				if (Vector2.DistanceSquared(uv[list[num2]], uv[list[num3]]) <= num)
				{
					int num4 = Find(list[num2]);
					int num5 = Find(list[num3]);
					if (num4 != num5)
					{
						parent[num4] = num5;
					}
				}
			}
		}
		int num6 = 0;
		foreach (IGrouping<int, int> item in list.GroupBy(Find))
		{
			List<int> list2 = item.ToList();
			Vector2 mean = list2.Aggregate(Vector2.Zero, (Vector2 s, int c) => s + uv[c]) / list2.Count;
			if (list2.Any((int c) => uv[c] != mean))
			{
				num6++;
			}
			foreach (int item2 in list2)
			{
				uv[item2] = mean;
			}
		}
		return num6;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				int num7 = (parent[x] = parent[parent[x]]);
				x = num7;
			}
			return x;
		}
	}

	public static int Stitch(UvMap map, IReadOnlyCollection<int> corners, Vector2[] uv, bool snap = true)
	{
		HashSet<int> hashSet = corners.ToHashSet();
		if (hashSet.Count == 0)
		{
			return 0;
		}
		int anchor = map.Island[hashSet.Min() / 3];
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		foreach (int item in hashSet)
		{
			if (!dictionary.TryGetValue(map.PositionVertex[item], out var value))
			{
				value = (dictionary[map.PositionVertex[item]] = new List<int>());
			}
			value.Add(item);
		}
		if (snap)
		{
			foreach (int island in (from c in hashSet
				select map.Island[c / 3] into i
				where i != anchor
				select i).Distinct().ToList())
			{
				List<(Vector2, Vector2)> list2 = new List<(Vector2, Vector2)>();
				foreach (List<int> value2 in dictionary.Values)
				{
					List<int> list3 = value2.Where((int c) => map.Island[c / 3] == island).ToList();
					List<int> list4 = value2.Where((int c) => map.Island[c / 3] == anchor).ToList();
					if (list3.Count > 0 && list4.Count > 0)
					{
						list2.Add((uv[list3[0]], uv[list4[0]]));
					}
				}
				if (list2.Count != 0)
				{
					Matrix3x2 matrix = Rigid(list2);
					Transform(Corners(map.FacesOfIsland(island)), uv, matrix);
				}
			}
		}
		int num = 0;
		foreach (List<int> value3 in dictionary.Values)
		{
			if (value3.Select((int c) => map.Island[c / 3]).Distinct().Count() >= 2 || value3.Select((int c) => map.UvVertex[c]).Distinct().Count() >= 2)
			{
				Weld(value3, uv);
				num++;
			}
		}
		return num;
	}

	public static Matrix3x2 Rigid(IReadOnlyList<(Vector2 From, Vector2 To)> pairs)
	{
		Vector2 vector = pairs.Aggregate(Vector2.Zero, (Vector2 s, (Vector2 From, Vector2 To) p) => s + p.From) / pairs.Count;
		Vector2 vector2 = pairs.Aggregate(Vector2.Zero, (Vector2 s, (Vector2 From, Vector2 To) p) => s + p.To) / pairs.Count;
		double num = 0.0;
		double num2 = 0.0;
		foreach (var pair in pairs)
		{
			Vector2 item = pair.From;
			Vector2 item2 = pair.To;
			Vector2 vector3 = item - vector;
			Vector2 vector4 = item2 - vector2;
			num += (double)(vector3.X * vector4.X + vector3.Y * vector4.Y);
			num2 += (double)(vector3.X * vector4.Y - vector3.Y * vector4.X);
		}
		float radians = ((pairs.Count > 1 && Math.Abs(num) + Math.Abs(num2) > 1E-12) ? ((float)Math.Atan2(num2, num)) : 0f);
		return Matrix3x2.CreateTranslation(-vector) * Matrix3x2.CreateRotation(radians) * Matrix3x2.CreateTranslation(vector2);
	}

	public static void Relax(UvMap map, IReadOnlyCollection<int> corners, Vector2[] uv, int iterations = 30)
	{
		HashSet<int> hashSet = map.Sticky(corners);
		List<int> list = UvMap.FacesOfCorners(hashSet).ToList();
		if (list.Count == 0)
		{
			return;
		}
		Dictionary<int, float> dictionary = new Dictionary<int, float>();
		foreach (IGrouping<int, int> item5 in from f in list
			group f by map.Island[f])
		{
			dictionary[item5.Key] = map.Density(item5, uv);
		}
		Dictionary<int, Vector2> dictionary2 = new Dictionary<int, Vector2>();
		foreach (int item6 in Corners(list))
		{
			dictionary2[map.UvVertex[item6]] = uv[item6];
		}
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (int item7 in Corners(list))
		{
			if (!hashSet.Contains(item7) || map.IsPinned(item7))
			{
				hashSet2.Add(map.UvVertex[item7]);
			}
		}
		List<(int, int, float)> list2 = new List<(int, int, float)>();
		HashSet<(int, int)> hashSet3 = new HashSet<(int, int)>();
		foreach (int item8 in list)
		{
			for (int num = 0; num < 3; num++)
			{
				int num2 = item8 * 3 + num;
				int num3 = item8 * 3 + (num + 1) % 3;
				(int, int) item = UvMap.EdgeKey(map.UvVertex[num2], map.UvVertex[num3]);
				if (item.Item1 != item.Item2 && hashSet3.Add(item))
				{
					list2.Add((map.UvVertex[num2], map.UvVertex[num3], Vector3.Distance(map.Position[num2], map.Position[num3]) * dictionary[map.Island[item8]]));
				}
			}
		}
		for (int num4 = 0; num4 < Math.Clamp(iterations, 1, 500); num4++)
		{
			Dictionary<int, (Vector2 Sum, int Count)> push = new Dictionary<int, (Vector2, int)>();
			foreach (var item9 in list2)
			{
				int item2 = item9.Item1;
				int item3 = item9.Item2;
				float item4 = item9.Item3;
				Vector2 vector = dictionary2[item3] - dictionary2[item2];
				float num5 = vector.Length();
				if (!(num5 < 1E-12f))
				{
					Vector2 vector2 = vector * ((num5 - item4) / num5 * 0.5f);
					Add(item2, vector2);
					Add(item3, -vector2);
				}
			}
			foreach (KeyValuePair<int, (Vector2, int)> item10 in push)
			{
				item10.Deconstruct(out var key, out var value);
				(Vector2, int) tuple = value;
				int num6 = key;
				var (vector3, num7) = tuple;
				if (!hashSet2.Contains(num6))
				{
					Dictionary<int, Vector2> dictionary3 = dictionary2;
					key = num6;
					dictionary3[key] += vector3 / num7 * 0.5f;
				}
			}
			void Add(int v, Vector2 vector4)
			{
				push.TryGetValue(v, out (Vector2, int) value2);
				push[v] = (value2.Item1 + vector4, value2.Item2 + 1);
			}
		}
		foreach (int item11 in Corners(list))
		{
			if (hashSet.Contains(item11))
			{
				uv[item11] = dictionary2[map.UvVertex[item11]];
			}
		}
	}

	public static void Mirror(IEnumerable<int> corners, Vector2[] uv, bool u, Vector2 pivot)
	{
		foreach (int corner in corners)
		{
			uv[corner] = (u ? new Vector2(2f * pivot.X - uv[corner].X, uv[corner].Y) : new Vector2(uv[corner].X, 2f * pivot.Y - uv[corner].Y));
		}
	}

	public static void Rotate(IEnumerable<int> corners, Vector2[] uv, float degrees, Vector2 pivot)
	{
		Transform(corners, uv, Matrix3x2.CreateRotation(degrees * (float)Math.PI / 180f, pivot));
	}

	public static void SnapToPixels(IEnumerable<int> corners, Vector2[] uv, int size, bool centers = false)
	{
		if (size <= 0)
		{
			return;
		}
		float num = size;
		float num2 = (centers ? 0.5f : 0f);
		foreach (int corner in corners)
		{
			uv[corner] = new Vector2((MathF.Round(uv[corner].X * num - num2) + num2) / num, (MathF.Round(uv[corner].Y * num - num2) + num2) / num);
		}
	}

	public static List<int> Flipped(UvMap map, Vector2[]? uv = null)
	{
		List<int> list = new List<int>();
		for (int i = 0; i < map.FaceCount; i++)
		{
			if (map.AreaUv(i, uv) * (float)map.FaceWinding[i] * (float)map.Orientation < 0f)
			{
				list.Add(i);
			}
		}
		return list;
	}

	public static List<int> Overlapping(UvMap map, Vector2[]? uv = null)
	{
		if (uv == null)
		{
			uv = map.Uv;
		}
		int faceCount = map.FaceCount;
		if (faceCount < 2)
		{
			return new List<int>();
		}
		(Vector2, Vector2) tuple = UvMap.Bounds(uv);
		Vector2 vector = Vector2.Max(tuple.Item2 - tuple.Item1, new Vector2(1E-06f));
		int grid = Math.Clamp((int)MathF.Sqrt((float)faceCount / 2f), 8, 1024);
		Vector2[] array = new Vector2[faceCount];
		Vector2[] array2 = new Vector2[faceCount];
		int[] array3 = new int[grid * grid + 1];
		for (int i = 0; i < faceCount; i++)
		{
			array[i] = Vector2.Min(uv[i * 3], Vector2.Min(uv[i * 3 + 1], uv[i * 3 + 2]));
			array2[i] = Vector2.Max(uv[i * 3], Vector2.Max(uv[i * 3 + 1], uv[i * 3 + 2]));
			for (int j = Cell(array[i].Y, tuple.Item1.Y, vector.Y); j <= Cell(array2[i].Y, tuple.Item1.Y, vector.Y); j++)
			{
				for (int k = Cell(array[i].X, tuple.Item1.X, vector.X); k <= Cell(array2[i].X, tuple.Item1.X, vector.X); k++)
				{
					array3[j * grid + k + 1]++;
				}
			}
		}
		for (int l = 0; l < grid * grid; l++)
		{
			array3[l + 1] += array3[l];
		}
		int[] array4 = new int[array3[grid * grid]];
		int[] array5 = (int[])array3.Clone();
		for (int m = 0; m < faceCount; m++)
		{
			for (int n = Cell(array[m].Y, tuple.Item1.Y, vector.Y); n <= Cell(array2[m].Y, tuple.Item1.Y, vector.Y); n++)
			{
				for (int num = Cell(array[m].X, tuple.Item1.X, vector.X); num <= Cell(array2[m].X, tuple.Item1.X, vector.X); num++)
				{
					array4[array5[n * grid + num]++] = m;
				}
			}
		}
		bool[] array6 = new bool[faceCount];
		for (int num2 = 0; num2 < grid * grid; num2++)
		{
			int num3 = num2 % grid;
			int num4 = num2 / grid;
			for (int num5 = array3[num2]; num5 < array3[num2 + 1]; num5++)
			{
				for (int num6 = num5 + 1; num6 < array3[num2 + 1]; num6++)
				{
					int num7 = array4[num5];
					int num8 = array4[num6];
					if (!array6[num7] || !array6[num8])
					{
						Vector2 vector2 = Vector2.Max(array[num7], array[num8]);
						Vector2 vector3 = Vector2.Min(array2[num7], array2[num8]);
						if (!(vector2.X > vector3.X) && !(vector2.Y > vector3.Y) && Cell(vector2.X, tuple.Item1.X, vector.X) == num3 && Cell(vector2.Y, tuple.Item1.Y, vector.Y) == num4 && Overlap(uv, num7, num8))
						{
							array6[num7] = true;
							array6[num8] = true;
						}
					}
				}
			}
		}
		List<int> list = new List<int>();
		for (int num9 = 0; num9 < faceCount; num9++)
		{
			if (array6[num9])
			{
				list.Add(num9);
			}
		}
		return list;
		int Cell(float value, float origin, float extent)
		{
			return Math.Clamp((int)((value - origin) / extent * (float)grid), 0, grid - 1);
		}
	}

	private static bool Overlap(Vector2[] uv, int f, int g)
	{
		ReadOnlySpan<Vector2> readOnlySpan = uv.AsSpan(f * 3, 3);
		ReadOnlySpan<Vector2> readOnlySpan2 = uv.AsSpan(g * 3, 3);
		float num = Math.Abs(Cross(readOnlySpan[1] - readOnlySpan[0], readOnlySpan[2] - readOnlySpan[0]));
		float num2 = Math.Abs(Cross(readOnlySpan2[1] - readOnlySpan2[0], readOnlySpan2[2] - readOnlySpan2[0]));
		if (num < 1E-12f || num2 < 1E-12f)
		{
			return false;
		}
		float num3 = 1E-05f * MathF.Sqrt(MathF.Min(num, num2));
		for (int i = 0; i < 2; i++)
		{
			ReadOnlySpan<Vector2> readOnlySpan3 = ((i == 0) ? readOnlySpan : readOnlySpan2);
			for (int j = 0; j < 3; j++)
			{
				Vector2 vector = readOnlySpan3[(j + 1) % 3] - readOnlySpan3[j];
				Vector2 value = new Vector2(0f - vector.Y, vector.X);
				float num4 = float.PositiveInfinity;
				float num5 = float.NegativeInfinity;
				float num6 = float.PositiveInfinity;
				float num7 = float.NegativeInfinity;
				ReadOnlySpan<Vector2> readOnlySpan4 = readOnlySpan;
				for (int k = 0; k < readOnlySpan4.Length; k++)
				{
					float y = Vector2.Dot(readOnlySpan4[k], value);
					num4 = MathF.Min(num4, y);
					num5 = MathF.Max(num5, y);
				}
				ReadOnlySpan<Vector2> readOnlySpan5 = readOnlySpan2;
				for (int k = 0; k < readOnlySpan5.Length; k++)
				{
					float y2 = Vector2.Dot(readOnlySpan5[k], value);
					num6 = MathF.Min(num6, y2);
					num7 = MathF.Max(num7, y2);
				}
				if (num5 <= num6 + num3 * value.Length() || num7 <= num4 + num3 * value.Length())
				{
					return false;
				}
			}
		}
		return true;
	}

	private static float Cross(Vector2 a, Vector2 b)
	{
		return a.X * b.Y - a.Y * b.X;
	}

	public static List<UvSeam> SeamsFromIslands(UvMap map)
	{
		Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
		for (int i = 0; i < map.FaceCount; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				(int, int) key = UvMap.EdgeKey(map.PositionVertex[i * 3 + j], map.PositionVertex[i * 3 + (j + 1) % 3]);
				dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
			}
		}
		List<UvSeam> list = new List<UvSeam>();
		HashSet<((long, long, long), (long, long, long))> hashSet = new HashSet<((long, long, long), (long, long, long))>();
		foreach (var (_, list3) in map.Edges())
		{
			if (list3.Count != 1)
			{
				continue;
			}
			var (num, num2) = list3[0];
			if (dictionary[UvMap.EdgeKey(map.PositionVertex[num * 3 + num2], map.PositionVertex[num * 3 + (num2 + 1) % 3])] >= 2)
			{
				Vector3 a = map.Position[num * 3 + num2];
				Vector3 b = map.Position[num * 3 + (num2 + 1) % 3];
				if (hashSet.Add(MeshEditor.SeamKey(a, b)))
				{
					list.Add(new UvSeam(a, b));
				}
			}
		}
		return list;
	}

	public static List<UvSeam> SelectedEdges(UvMap map, IReadOnlySet<int> corners)
	{
		List<UvSeam> list = new List<UvSeam>();
		HashSet<((long, long, long), (long, long, long))> hashSet = new HashSet<((long, long, long), (long, long, long))>();
		for (int i = 0; i < map.FaceCount; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				int num = i * 3 + j;
				int num2 = i * 3 + (j + 1) % 3;
				if (corners.Contains(num) && corners.Contains(num2) && hashSet.Add(MeshEditor.SeamKey(map.Position[num], map.Position[num2])))
				{
					list.Add(new UvSeam(map.Position[num], map.Position[num2]));
				}
			}
		}
		return list;
	}
}
