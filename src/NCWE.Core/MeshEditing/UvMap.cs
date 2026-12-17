// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.MeshEditing;

public sealed class UvMap
{
	public readonly record struct FaceRef(int Part, int Face);

	public const int DefaultOrientation = -1;

	public FaceRef[] Faces { get; }

	public Vector2[] Uv { get; }

	public Vector3[] Position { get; }

	public int[] UvVertex { get; }

	public int[] PositionVertex { get; }

	public int UvVertexCount { get; }

	public int PositionVertexCount { get; }

	public int[] Island { get; }

	public int IslandCount { get; }

	public int Channel { get; }

	public int[] FaceWinding { get; }

	public int Orientation { get; }

	public int[][] CornersOf { get; }

	public HashSet<((long, long, long), (long, long, long))> Seams { get; }

	public HashSet<(long, long, long)> Pins { get; }

	public int FaceCount => Faces.Length;

	public int CornerCount => Faces.Length * 3;

	public UvMap(EditableMesh mesh, IEnumerable<(int Part, int Face)>? faces = null, int channel = 0)
	{
		Channel = ((channel == 1) ? 1 : 0);
		Seams = mesh.Seams;
		Pins = mesh.Pins;
		List<FaceRef> list = new List<FaceRef>();
		foreach (var (num, num2) in faces ?? MeshSelection.AllFaces(mesh))
		{
			if (num >= 0 && num < mesh.Parts.Count && num2 >= 0 && num2 < mesh.Parts[num].TriangleCount)
			{
				list.Add(new FaceRef(num, num2));
			}
		}
		Faces = list.Distinct().ToArray();
		int num3 = Faces.Length * 3;
		Uv = new Vector2[num3];
		Position = new Vector3[num3];
		UvVertex = new int[num3];
		PositionVertex = new int[num3];
		Dictionary<((long, long, long), long, long), int> dictionary = new Dictionary<((long, long, long), long, long), int>();
		Dictionary<(long, long, long), int> dictionary2 = new Dictionary<(long, long, long), int>();
		(int, int)[][] array = new (int, int)[mesh.Parts.Count][];
		int num4 = 0;
		while (num4 < Faces.Length)
		{
			EditablePart editablePart = mesh.Parts[Faces[num4].Part];
			List<Vector2> list2;
			if (Channel == 1)
			{
				List<Vector2> uv = editablePart.Uv1;
				if (uv != null)
				{
					list2 = uv;
					goto IL_0160;
				}
			}
			list2 = editablePart.Uv0;
			goto IL_0160;
			IL_0160:
			List<Vector2> list3 = list2;
			(int, int)[][] array2 = array;
			int part = Faces[num4].Part;
			(int, int)[] array3 = array2[part] ?? (array2[part] = NewKnown(editablePart.VertexCount));
			for (int i = 0; i < 3; i++)
			{
				int num5 = num4 * 3 + i;
				int num6 = editablePart.Indices[Faces[num4].Face * 3 + i];
				Uv[num5] = list3[num6];
				Position[num5] = editablePart.Positions[num6];
				if (array3[num6].Item2 >= 0)
				{
					PositionVertex[num5] = array3[num6].Item1;
					UvVertex[num5] = array3[num6].Item2;
					continue;
				}
				(long, long, long) tuple2 = MeshEditor.Weld(Position[num5]);
				if (!dictionary2.TryGetValue(tuple2, out var value))
				{
					value = (dictionary2[tuple2] = dictionary2.Count);
				}
				PositionVertex[num5] = value;
				((long, long, long), long, long) key = (tuple2, (long)MathF.Round(Uv[num5].X * 100000f), (long)MathF.Round(Uv[num5].Y * 100000f));
				if (!dictionary.TryGetValue(key, out var value2))
				{
					value2 = (dictionary[key] = dictionary.Count);
				}
				UvVertex[num5] = value2;
				array3[num6] = (value, value2);
			}
			num4++;
			static (int, int)[] NewKnown(int num16)
			{
				(int, int)[] array5 = new (int, int)[num16];
				Array.Fill(array5, (-1, -1));
				return array5;
			}
		}
		UvVertexCount = dictionary.Count;
		PositionVertexCount = dictionary2.Count;
		Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
		FaceWinding = new int[Faces.Length];
		double num7 = 0.0;
		for (int j = 0; j < Faces.Length; j++)
		{
			if (!dictionary3.TryGetValue(Faces[j].Part, out var value3))
			{
				value3 = (dictionary3[Faces[j].Part] = mesh.Parts[Faces[j].Part].WindingSign());
			}
			FaceWinding[j] = value3;
			num7 += (double)(AreaUv(j) * (float)value3);
		}
		Orientation = ((num7 > 1E-12) ? 1 : ((num7 < -1E-12) ? (-1) : (-1)));
		int[] array4 = new int[UvVertexCount];
		for (int k = 0; k < num3; k++)
		{
			array4[UvVertex[k]]++;
		}
		CornersOf = new int[UvVertexCount][];
		for (int l = 0; l < UvVertexCount; l++)
		{
			CornersOf[l] = new int[array4[l]];
		}
		Array.Clear(array4);
		for (int m = 0; m < num3; m++)
		{
			int num9 = UvVertex[m];
			CornersOf[num9][array4[num9]++] = m;
		}
		int[] parent = Enumerable.Range(0, Faces.Length).ToArray();
		Dictionary<long, int> dictionary4 = new Dictionary<long, int>(num3, MixedKeys.Instance);
		for (int n = 0; n < Faces.Length; n++)
		{
			for (int num10 = 0; num10 < 3; num10++)
			{
				var (num11, num12) = EdgeKey(UvVertex[n * 3 + num10], UvVertex[n * 3 + (num10 + 1) % 3]);
				if (num11 == num12)
				{
					continue;
				}
				long key2 = ((long)num11 << 32) | (uint)num12;
				if (dictionary4.TryGetValue(key2, out var value4))
				{
					int num13 = Find(n);
					int num14 = Find(value4);
					if (num13 != num14)
					{
						parent[num13] = num14;
					}
				}
				else
				{
					dictionary4[key2] = n;
				}
			}
		}
		Island = new int[Faces.Length];
		Dictionary<int, int> dictionary5 = new Dictionary<int, int>();
		for (int num15 = 0; num15 < Faces.Length; num15++)
		{
			int key3 = Find(num15);
			if (!dictionary5.TryGetValue(key3, out var value5))
			{
				value5 = (dictionary5[key3] = dictionary5.Count);
			}
			Island[num15] = value5;
		}
		IslandCount = dictionary5.Count;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				x = (parent[x] = parent[parent[x]]);
			}
			return x;
		}
	}

	public static (int, int) EdgeKey(int a, int b)
	{
		if (a >= b)
		{
			return (b, a);
		}
		return (a, b);
	}

	public bool IsSeam(int cornerA, int cornerB)
	{
		if (Seams.Count > 0)
		{
			return Seams.Contains(MeshEditor.SeamKey(Position[cornerA], Position[cornerB]));
		}
		return false;
	}

	public bool IsPinned(int corner)
	{
		if (Pins.Count > 0)
		{
			return Pins.Contains(MeshEditor.Weld(Position[corner]));
		}
		return false;
	}

	public float Area3D(int face)
	{
		return Vector3.Cross(Position[face * 3 + 1] - Position[face * 3], Position[face * 3 + 2] - Position[face * 3]).Length();
	}

	public float AreaUv(int face, Vector2[]? uv = null)
	{
		if (uv == null)
		{
			uv = Uv;
		}
		Vector2 vector = uv[face * 3];
		Vector2 vector2 = uv[face * 3 + 1] - vector;
		Vector2 vector3 = uv[face * 3 + 2] - vector;
		return vector2.X * vector3.Y - vector2.Y * vector3.X;
	}

	public Dictionary<(int, int), List<(int Face, int K)>> Edges()
	{
		Dictionary<(int, int), List<(int, int)>> dictionary = new Dictionary<(int, int), List<(int, int)>>();
		for (int i = 0; i < Faces.Length; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				(int, int) key = EdgeKey(UvVertex[i * 3 + j], UvVertex[i * 3 + (j + 1) % 3]);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<(int, int)>());
				}
				value.Add((i, j));
			}
		}
		return dictionary;
	}

	public float Density(IEnumerable<int> faces, Vector2[]? uv = null)
	{
		double num = 0.0;
		double num2 = 0.0;
		foreach (int face in faces)
		{
			num += (double)Area3D(face);
			num2 += (double)MathF.Abs(AreaUv(face, uv));
		}
		if (!(num > 1E-12))
		{
			return 0f;
		}
		return (float)Math.Sqrt(num2 / num);
	}

	public (float Area, float Angle) Stretch(int face, float density, Vector2[]? uv = null)
	{
		if (uv == null)
		{
			uv = Uv;
		}
		float num = Area3D(face);
		float num2 = MathF.Abs(AreaUv(face, uv));
		float num3 = ((num > 1E-12f && density > 0f) ? (num2 / (num * density * density)) : 1f);
		float item = ((num3 > 0f) ? MathF.Min(1f, MathF.Abs(MathF.Log(num3)) / MathF.Log(4f)) : 1f);
		float num4 = 0f;
		for (int i = 0; i < 3; i++)
		{
			int num5 = face * 3 + i;
			int num6 = face * 3 + (i + 1) % 3;
			int num7 = face * 3 + (i + 2) % 3;
			float num8 = Angle(Position[num6] - Position[num5], Position[num7] - Position[num5]);
			float num9 = Angle2(uv[num6] - uv[num5], uv[num7] - uv[num5]);
			num4 = MathF.Max(num4, MathF.Abs(num8 - num9));
		}
		return (Area: item, Angle: MathF.Min(1f, num4 / ((float)Math.PI / 2f)));
	}

	private static float Angle(Vector3 a, Vector3 b)
	{
		float num = a.Length();
		float num2 = b.Length();
		if (!(num < 1E-12f) && !(num2 < 1E-12f))
		{
			return MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / (num * num2), -1f, 1f));
		}
		return 0f;
	}

	private static float Angle2(Vector2 a, Vector2 b)
	{
		float num = a.Length();
		float num2 = b.Length();
		if (!(num < 1E-12f) && !(num2 < 1E-12f))
		{
			return MathF.Acos(Math.Clamp(Vector2.Dot(a, b) / (num * num2), -1f, 1f));
		}
		return 0f;
	}

	public UvCornersOp? ToOp(Vector2[] uv, string label, IEnumerable<int>? faces = null)
	{
		IEnumerable<int> enumerable2;
		if (faces != null)
		{
			IEnumerable<int> enumerable = faces.Distinct().Order();
			enumerable2 = enumerable;
		}
		else
		{
			enumerable2 = Enumerable.Range(0, Faces.Length);
		}
		SortedDictionary<int, (List<int>, List<Vector2>)> sortedDictionary = new SortedDictionary<int, (List<int>, List<Vector2>)>();
		foreach (int item in enumerable2)
		{
			if (!(uv[item * 3] == Uv[item * 3]) || !(uv[item * 3 + 1] == Uv[item * 3 + 1]) || !(uv[item * 3 + 2] == Uv[item * 3 + 2]))
			{
				if (!sortedDictionary.TryGetValue(Faces[item].Part, out var value))
				{
					value = (sortedDictionary[Faces[item].Part] = (new List<int>(), new List<Vector2>()));
				}
				value.Item1.Add(Faces[item].Face);
				value.Item2.Add(uv[item * 3]);
				value.Item2.Add(uv[item * 3 + 1]);
				value.Item2.Add(uv[item * 3 + 2]);
			}
		}
		if (sortedDictionary.Count == 0)
		{
			return null;
		}
		return new UvCornersOp(ImmutableCollectionsMarshal.AsImmutableArray(sortedDictionary.Select((KeyValuePair<int, (List<int> Faces, List<Vector2> Uvs)> e) => new UvFaceCorners(e.Key, ImmutableCollectionsMarshal.AsImmutableArray(e.Value.Faces.ToArray()), ImmutableCollectionsMarshal.AsImmutableArray(e.Value.Uvs.ToArray()))).ToArray()), Channel, label);
	}

	public static IEnumerable<int> FacesOfCorners(IEnumerable<int> corners)
	{
		return corners.Select((int c) => c / 3).Distinct();
	}

	public HashSet<int> Sticky(IEnumerable<int> corners)
	{
		HashSet<int> hashSet = new HashSet<int>();
		foreach (int corner in corners)
		{
			int[] array = CornersOf[UvVertex[corner]];
			foreach (int item in array)
			{
				hashSet.Add(item);
			}
		}
		return hashSet;
	}

	public HashSet<int> IslandFaces(IEnumerable<int> faces)
	{
		HashSet<int> hashSet = faces.Select((int f) => Island[f]).ToHashSet();
		HashSet<int> hashSet2 = new HashSet<int>();
		for (int num = 0; num < Faces.Length; num++)
		{
			if (hashSet.Contains(Island[num]))
			{
				hashSet2.Add(num);
			}
		}
		return hashSet2;
	}

	public IEnumerable<int> FacesOfIsland(int island)
	{
		for (int f = 0; f < Faces.Length; f++)
		{
			if (Island[f] == island)
			{
				yield return f;
			}
		}
	}

	public static (Vector2 Min, Vector2 Max) Bounds(IEnumerable<Vector2> points)
	{
		Vector2 vector = new Vector2(float.PositiveInfinity);
		Vector2 vector2 = new Vector2(float.NegativeInfinity);
		foreach (Vector2 point in points)
		{
			vector = Vector2.Min(vector, point);
			vector2 = Vector2.Max(vector2, point);
		}
		if (!float.IsFinite(vector.X))
		{
			return (Min: Vector2.Zero, Max: Vector2.Zero);
		}
		return (Min: vector, Max: vector2);
	}

	public ImmutableArray<PartIndices> MeshFaces(IEnumerable<int> faces)
	{
		return MeshSelection.Group(faces.Select((int f) => (Part: Faces[f].Part, Face: Faces[f].Face)));
	}
}
