// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed class EditablePart
{
	public string Name = "";

	public int Chunk;

	public uint LodMask = 1u;

	public bool OneSided;

	public List<Vector3> Positions = new List<Vector3>();

	public List<Vector3> Normals = new List<Vector3>();

	public List<Vector4>? Tangents;

	public List<Vector2> Uv0 = new List<Vector2>();

	public List<Vector2>? Uv1;

	public List<Vector4>? Colors;

	public List<int> Indices = new List<int>();

	public int VertexCount => Positions.Count;

	public int TriangleCount => Indices.Count / 3;

	public EditablePart Clone()
	{
		return new EditablePart
		{
			Name = Name,
			Chunk = Chunk,
			LodMask = LodMask,
			OneSided = OneSided,
			Positions = Positions.ToList(),
			Normals = Normals.ToList(),
			Tangents = ((Tangents == null) ? null : Tangents.ToList()),
			Uv0 = Uv0.ToList(),
			Uv1 = ((Uv1 == null) ? null : Uv1.ToList()),
			Colors = ((Colors == null) ? null : Colors.ToList()),
			Indices = Indices.ToList()
		};
	}

	public int AddCopy(int v)
	{
		Positions.Add(Positions[v]);
		Normals.Add(Normals[v]);
		Tangents?.Add(Tangents[v]);
		Uv0.Add(Uv0[v]);
		Uv1?.Add(Uv1[v]);
		Colors?.Add(Colors[v]);
		return Positions.Count - 1;
	}

	public int AddLerp(int a, int b, float t)
	{
		Positions.Add(Vector3.Lerp(Positions[a], Positions[b], t));
		Normals.Add(SafeNormalize(Vector3.Lerp(Normals[a], Normals[b], t), Normals[a]));
		if (Tangents != null)
		{
			Vector4 vector = Tangents[a];
			Vector4 vector2 = Tangents[b];
			Vector3 value = SafeNormalize(Vector3.Lerp(new Vector3(vector.X, vector.Y, vector.Z), new Vector3(vector2.X, vector2.Y, vector2.Z), t), new Vector3(vector.X, vector.Y, vector.Z));
			Tangents.Add(new Vector4(value, vector.W));
		}
		Uv0.Add(Vector2.Lerp(Uv0[a], Uv0[b], t));
		Uv1?.Add(Vector2.Lerp(Uv1[a], Uv1[b], t));
		Colors?.Add(Vector4.Lerp(Colors[a], Colors[b], t));
		return Positions.Count - 1;
	}

	public int AddVertex(Vector3 position, Vector3 normal, Vector3 tangent, Vector2 uv, int model = -1)
	{
		Positions.Add(position);
		Normals.Add(normal);
		Tangents?.Add(new Vector4(tangent, (model >= 0) ? Tangents[model].W : 1f));
		Uv0.Add(uv);
		Uv1?.Add((model >= 0) ? Uv1[model] : uv);
		Colors?.Add((model >= 0) ? Colors[model] : Vector4.One);
		return Positions.Count - 1;
	}

	public (int A, int B, int C) Triangle(int face)
	{
		return (A: Indices[face * 3], B: Indices[face * 3 + 1], C: Indices[face * 3 + 2]);
	}

	public Vector3 FaceCross(int face)
	{
		var (index, index2, index3) = Triangle(face);
		return Vector3.Cross(Positions[index2] - Positions[index], Positions[index3] - Positions[index]);
	}

	public Vector3 FaceCenter(int face)
	{
		var (index, index2, index3) = Triangle(face);
		return (Positions[index] + Positions[index2] + Positions[index3]) / 3f;
	}

	public int WindingSign()
	{
		double num = 0.0;
		for (int i = 0; i < TriangleCount; i++)
		{
			(int A, int B, int C) tuple = Triangle(i);
			int item = tuple.A;
			int item2 = tuple.B;
			int item3 = tuple.C;
			num += (double)Vector3.Dot(FaceCross(i), Normals[item] + Normals[item2] + Normals[item3]);
		}
		if (!(num < 0.0))
		{
			return 1;
		}
		return -1;
	}

	public float TexelDensity()
	{
		double num = 0.0;
		double num2 = 0.0;
		for (int i = 0; i < TriangleCount; i++)
		{
			(int A, int B, int C) tuple = Triangle(i);
			int item = tuple.A;
			int item2 = tuple.B;
			int item3 = tuple.C;
			num += (double)FaceCross(i).Length();
			Vector2 vector = Uv0[item2] - Uv0[item];
			Vector2 vector2 = Uv0[item3] - Uv0[item];
			num2 += (double)Math.Abs(vector.X * vector2.Y - vector.Y * vector2.X);
		}
		if (!(num > 1E-09) || !(num2 > 1E-12))
		{
			return 1f;
		}
		return (float)Math.Sqrt(num2 / num);
	}

	public static Vector3 Unit(Vector3 v)
	{
		if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
		{
			return Vector3.UnitY;
		}
		return SafeNormalize(v, Vector3.UnitY);
	}

	internal static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
	{
		float num = v.Length();
		if (!(num > 1E-12f))
		{
			return fallback;
		}
		return v / num;
	}
}
