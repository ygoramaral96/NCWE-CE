// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public static class FaceBuilder
{
	public static AddTrianglesOp FromSelection(EditableMesh mesh, ImmutableArray<PartIndices> selected, int targetPart = -1)
	{
		(int, int)[] array = (from v in MeshSelection.Flatten(selected)
			where v.Part >= 0 && v.Part < mesh.Parts.Count && v.Index >= 0 && v.Index < mesh.Parts[v.Part].VertexCount
			select v).ToArray();
		Vector3[] points = array.Select(((int Part, int Index) v) => mesh.Parts[v.Part].Positions[v.Index]).DistinctBy((Vector3 p) => ((long)MathF.Round(p.X * 100000f), (long)MathF.Round(p.Y * 100000f), (long)MathF.Round(p.Z * 100000f))).ToArray();
		int num = points.Length;
		if ((num < 3 || num > 256) ? true : false)
		{
			throw new InvalidOperationException("Select 3 to 256 distinct vertices to create a face.");
		}
		if (targetPart < 0)
		{
			targetPart = array[0].Item1;
		}
		if (targetPart >= mesh.Parts.Count)
		{
			throw new InvalidOperationException("Choose a material part for the new face.");
		}
		Vector3 centre = points.Aggregate(Vector3.Zero, (Vector3 vector3, Vector3 vector4) => vector3 + vector4) / points.Length;
		Vector3 normal = Vector3.Zero;
		for (int num2 = 1; num2 < points.Length - 1; num2++)
		{
			for (int num3 = num2 + 1; num3 < points.Length; num3++)
			{
				Vector3 vector = Vector3.Cross(points[num2] - points[0], points[num3] - points[0]);
				if (vector.LengthSquared() > normal.LengthSquared())
				{
					normal = vector;
				}
			}
		}
		if (normal.LengthSquared() < 1E-12f)
		{
			throw new InvalidOperationException("The selected vertices form a line, not a face.");
		}
		normal = Vector3.Normalize(normal);
		Vector3 vector2 = array.Aggregate(Vector3.Zero, (Vector3 n, (int Part, int Index) v) => n + mesh.Parts[v.Part].Normals[v.Index]);
		if (Vector3.Dot(normal, vector2) < 0f)
		{
			normal = -normal;
		}
		float radius = points.Max((Vector3 p) => Vector3.Distance(p, centre));
		if (points.Any((Vector3 p) => MathF.Abs(Vector3.Dot(p - centre, normal)) > MathF.Max(0.001f, radius * 0.001f)))
		{
			throw new InvalidOperationException("The selected vertices are not on one plane. Create smaller faces.");
		}
		Vector3 u = Vector3.Normalize(points.OrderByDescending((Vector3 p) => Vector3.DistanceSquared(p, centre)).First() - centre);
		Vector3 vAxis = Vector3.Normalize(Vector3.Cross(normal, u));
		Vector2[] projected = points.Select((Vector3 p) => new Vector2(Vector3.Dot(p - centre, u), Vector3.Dot(p - centre, vAxis))).ToArray();
		List<int> list = (from i in Enumerable.Range(0, points.Length)
			orderby MathF.Atan2(projected[i].Y, projected[i].X), projected[i].LengthSquared()
			select i).ToList();
		float epsilon = MathF.Max(1E-10f, radius * radius * 1E-07f);
		ImmutableArray<Vector3>.Builder builder = ImmutableArray.CreateBuilder<Vector3>();
		while (list.Count > 3)
		{
			bool flag = false;
			for (int num4 = 0; num4 < list.Count; num4++)
			{
				int a = list[(num4 + list.Count - 1) % list.Count];
				int b = list[num4];
				int c = list[(num4 + 1) % list.Count];
				if (!(Cross(projected[a], projected[b], projected[c]) <= epsilon) && !list.Any((int i) => i != a && i != b && i != c && Cross(projected[a], projected[b], projected[i]) >= 0f - epsilon && Cross(projected[b], projected[c], projected[i]) >= 0f - epsilon && Cross(projected[c], projected[a], projected[i]) >= 0f - epsilon))
				{
					builder.Add(points[a]);
					builder.Add(points[b]);
					builder.Add(points[c]);
					list.RemoveAt(num4);
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				throw new InvalidOperationException("These vertices do not form a simple face. Select its boundary vertices.");
			}
		}
		if (Cross(projected[list[0]], projected[list[1]], projected[list[2]]) <= epsilon)
		{
			throw new InvalidOperationException("These vertices do not form a face with an area.");
		}
		builder.AddRange(list.Select((int i) => points[i]));
		return new AddTrianglesOp(targetPart, builder.ToImmutable(), normal);
		static float Cross(Vector2 vector4, Vector2 vector3, Vector2 vector5)
		{
			return (vector3.X - vector4.X) * (vector5.Y - vector4.Y) - (vector3.Y - vector4.Y) * (vector5.X - vector4.X);
		}
	}
}
