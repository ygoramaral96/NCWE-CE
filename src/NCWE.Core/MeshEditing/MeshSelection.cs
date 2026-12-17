// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.MeshEditing;

public static class MeshSelection
{
	public static ImmutableArray<PartIndices> Group(IEnumerable<(int Part, int Index)> items)
	{
		return ImmutableCollectionsMarshal.AsImmutableArray((from i in items.Distinct()
			group i by i.Part into g
			orderby g.Key
			select new PartIndices(g.Key, ImmutableCollectionsMarshal.AsImmutableArray(g.Select(((int Part, int Index) i) => i.Index).Order().ToArray()))).ToArray());
	}

	public static IEnumerable<(int Part, int Index)> Flatten(ImmutableArray<PartIndices> selection)
	{
		if (selection.IsDefault)
		{
			yield break;
		}
		foreach (PartIndices s in selection)
		{
			if (!s.Indices.IsDefault)
			{
				foreach (int index in s.Indices)
				{
					yield return (Part: s.Part, Index: index);
				}
			}
		}
	}

	public static int Count(ImmutableArray<PartIndices> selection)
	{
		if (!selection.IsDefault)
		{
			return selection.Sum((PartIndices s) => (!s.Indices.IsDefault) ? s.Indices.Length : 0);
		}
		return 0;
	}

	public static ImmutableArray<PartIndices> FacesInBox(EditableMesh mesh, Vector3 center, Quaternion rotation, Vector3 half)
	{
		Quaternion rotation2 = Quaternion.Conjugate(Quaternion.Normalize(rotation));
		List<(int, int)> list = new List<(int, int)>();
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			for (int j = 0; j < mesh.Parts[i].TriangleCount; j++)
			{
				Vector3 vector = Vector3.Abs(Vector3.Transform(mesh.Parts[i].FaceCenter(j) - center, rotation2));
				if (vector.X <= half.X && vector.Y <= half.Y && vector.Z <= half.Z)
				{
					list.Add((i, j));
				}
			}
		}
		return Group(list);
	}

	public static ImmutableArray<PartIndices> VerticesInBox(EditableMesh mesh, Vector3 center, Quaternion rotation, Vector3 half)
	{
		Quaternion rotation2 = Quaternion.Conjugate(Quaternion.Normalize(rotation));
		List<(int, int)> list = new List<(int, int)>();
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			foreach (int item in UsedVertices(mesh.Parts[i]))
			{
				Vector3 vector = Vector3.Abs(Vector3.Transform(mesh.Parts[i].Positions[item] - center, rotation2));
				if (vector.X <= half.X && vector.Y <= half.Y && vector.Z <= half.Z)
				{
					list.Add((i, item));
				}
			}
		}
		return Group(list);
	}

	public static ImmutableArray<PartIndices> FacesFacing(EditableMesh mesh, Vector3 direction, float maxDegrees, ImmutableArray<PartIndices> among = default(ImmutableArray<PartIndices>))
	{
		Vector3 vector = Vector3.Normalize(direction);
		float num = MathF.Cos(maxDegrees * (float)Math.PI / 180f);
		List<(int, int)> list = new List<(int, int)>();
		IEnumerable<(int, int)> enumerable2;
		if (!among.IsDefault)
		{
			IEnumerable<(int, int)> enumerable = Flatten(among);
			enumerable2 = enumerable;
		}
		else
		{
			IEnumerable<(int, int)> enumerable = AllFaces(mesh);
			enumerable2 = enumerable;
		}
		foreach (var item3 in enumerable2)
		{
			int item = item3.Item1;
			int item2 = item3.Item2;
			EditablePart editablePart = mesh.Parts[item];
			if (item2 < editablePart.TriangleCount)
			{
				Vector3 value = editablePart.FaceCross(item2) * editablePart.WindingSign();
				if (value.LengthSquared() > 0f && Vector3.Dot(Vector3.Normalize(value), vector) >= num)
				{
					list.Add((item, item2));
				}
			}
		}
		return Group(list);
	}

	public static IEnumerable<(int Part, int Face)> AllFaces(EditableMesh mesh)
	{
		for (int p = 0; p < mesh.Parts.Count; p++)
		{
			for (int f = 0; f < mesh.Parts[p].TriangleCount; f++)
			{
				yield return (Part: p, Face: f);
			}
		}
	}

	public static IEnumerable<int> UsedVertices(EditablePart part)
	{
		HashSet<int> seen = new HashSet<int>();
		foreach (int index in part.Indices)
		{
			if (seen.Add(index))
			{
				yield return index;
			}
		}
	}

	public static (int Part, int Face, float Distance)? Raycast(EditableMesh mesh, Vector3 origin, Vector3 direction)
	{
		(int, int, float)? result = null;
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			EditablePart editablePart = mesh.Parts[i];
			for (int j = 0; j < editablePart.TriangleCount; j++)
			{
				(int A, int B, int C) tuple = editablePart.Triangle(j);
				int item = tuple.A;
				int item2 = tuple.B;
				int item3 = tuple.C;
				float? num = Intersect(origin, direction, editablePart.Positions[item], editablePart.Positions[item2], editablePart.Positions[item3]);
				if (num.HasValue)
				{
					float valueOrDefault = num.GetValueOrDefault();
					if (!result.HasValue || valueOrDefault < result.Value.Item3)
					{
						result = (i, j, valueOrDefault);
					}
				}
			}
		}
		return result;
	}

	public static float? Intersect(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
	{
		Vector3 vector = b - a;
		Vector3 vector2 = c - a;
		Vector3 vector3 = Vector3.Cross(direction, vector2);
		float num = Vector3.Dot(vector, vector3);
		if (MathF.Abs(num) < 1E-12f)
		{
			return null;
		}
		Vector3 vector4 = origin - a;
		float num2 = Vector3.Dot(vector4, vector3) / num;
		if (num2 < 0f || num2 > 1f)
		{
			return null;
		}
		Vector3 vector5 = Vector3.Cross(vector4, vector);
		float num3 = Vector3.Dot(direction, vector5) / num;
		if (num3 < 0f || num2 + num3 > 1f)
		{
			return null;
		}
		float num4 = Vector3.Dot(vector2, vector5) / num;
		if (!(num4 >= 0f))
		{
			return null;
		}
		return num4;
	}

	public static ImmutableArray<PartIndices> Linked(EditableMesh mesh, ImmutableArray<PartIndices> seeds)
	{
		return Grow(mesh, seeds, (EditablePart _, int _, int _) => true);
	}

	public static ImmutableArray<PartIndices> Coplanar(EditableMesh mesh, ImmutableArray<PartIndices> seeds, float maxDegrees = 2f, float maxDistance = 0.01f)
	{
		float cos = MathF.Cos(maxDegrees * (float)Math.PI / 180f);
		return Grow(mesh, seeds, (EditablePart part, int seed, int f) =>
		{
			Vector3 vector = Vector3.Normalize(part.FaceCross(seed));
			Vector3 value = part.FaceCross(f);
			if (value.LengthSquared() < 1E-14f)
			{
				return true;
			}
			value = Vector3.Normalize(value);
			return Vector3.Dot(vector, value) >= cos && MathF.Abs(Vector3.Dot(part.FaceCenter(f) - part.FaceCenter(seed), vector)) <= maxDistance;
		});
	}

	private static ImmutableArray<PartIndices> Grow(EditableMesh mesh, ImmutableArray<PartIndices> seeds, Func<EditablePart, int, int, bool> accept)
	{
		List<(int, int)> list = new List<(int, int)>();
		foreach (PartIndices item in seeds.IsDefault ? ImmutableArray<PartIndices>.Empty : seeds)
		{
			if (item.Part < 0 || item.Part >= mesh.Parts.Count)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[item.Part];
			Dictionary<((long, long, long), (long, long, long)), List<int>> dictionary = new Dictionary<((long, long, long), (long, long, long)), List<int>>();
			for (int i = 0; i < editablePart.TriangleCount; i++)
			{
				foreach (var item2 in Edges(editablePart, i))
				{
					if (!dictionary.TryGetValue(item2, out var value))
					{
						value = (dictionary[item2] = new List<int>());
					}
					value.Add(i);
				}
			}
			HashSet<int> hashSet = new HashSet<int>();
			foreach (int index in item.Indices)
			{
				if (index < 0 || index >= editablePart.TriangleCount || !hashSet.Add(index))
				{
					continue;
				}
				Queue<int> queue = new Queue<int>();
				queue.Enqueue(index);
				list.Add((item.Part, index));
				int result;
				while (queue.TryDequeue(out result))
				{
					foreach (var item3 in Edges(editablePart, result))
					{
						foreach (int item4 in dictionary[item3])
						{
							if (!hashSet.Contains(item4) && accept(editablePart, index, item4))
							{
								hashSet.Add(item4);
								list.Add((item.Part, item4));
								queue.Enqueue(item4);
							}
						}
					}
				}
			}
		}
		return Group(list);
	}

	private static IEnumerable<((long, long, long), (long, long, long))> Edges(EditablePart part, int f)
	{
		for (int k = 0; k < 3; k++)
		{
			(long, long, long) tuple = MeshEditor.Weld(part.Positions[part.Indices[f * 3 + k]]);
			(long, long, long) tuple2 = MeshEditor.Weld(part.Positions[part.Indices[f * 3 + (k + 1) % 3]]);
			yield return (tuple.CompareTo(tuple2) <= 0) ? (tuple, tuple2) : (tuple2, tuple);
		}
	}

	public static ImmutableArray<PartIndices> VerticesOfFaces(EditableMesh mesh, ImmutableArray<PartIndices> faces)
	{
		List<(int, int)> list = new List<(int, int)>();
		foreach (var (num, num2) in Flatten(faces))
		{
			if (num < mesh.Parts.Count && num2 < mesh.Parts[num].TriangleCount)
			{
				var (item, item2, item3) = mesh.Parts[num].Triangle(num2);
				list.Add((num, item));
				list.Add((num, item2));
				list.Add((num, item3));
			}
		}
		return Group(list);
	}

	public static ImmutableArray<PartIndices> Coincident(EditableMesh mesh, ImmutableArray<PartIndices> vertices)
	{
		HashSet<(long, long, long)> hashSet = new HashSet<(long, long, long)>();
		foreach (var (num, num2) in Flatten(vertices))
		{
			if (num < mesh.Parts.Count && num2 < mesh.Parts[num].VertexCount)
			{
				hashSet.Add(MeshEditor.Weld(mesh.Parts[num].Positions[num2]));
			}
		}
		List<(int, int)> list = new List<(int, int)>();
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			foreach (int item in UsedVertices(mesh.Parts[i]))
			{
				if (hashSet.Contains(MeshEditor.Weld(mesh.Parts[i].Positions[item])))
				{
					list.Add((i, item));
				}
			}
		}
		return Group(list);
	}

	public static Vector3? Center(EditableMesh mesh, ImmutableArray<PartIndices> vertices)
	{
		Vector3 vector = default;
		int num = 0;
		foreach (var (num2, num3) in Flatten(vertices))
		{
			if (num2 < mesh.Parts.Count && num3 < mesh.Parts[num2].VertexCount)
			{
				vector += mesh.Parts[num2].Positions[num3];
				num++;
			}
		}
		if (num <= 0)
		{
			return null;
		}
		return vector / num;
	}
}
