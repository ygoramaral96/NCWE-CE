// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core;

public static class ScenePicking
{
	public static Ray3 ViewRay(Vector2 pixel, Vector2 size, Matrix4x4 view, Matrix4x4 projection)
	{
		if (!Matrix4x4.Invert(view * projection, out var result))
		{
			throw new InvalidOperationException("Camera matrix is singular.");
		}
		float x = pixel.X / size.X * 2f - 1f;
		float y = 1f - pixel.Y / size.Y * 2f;
		Vector4 vector = Vector4.Transform(new Vector4(x, y, 1f, 1f), result);
		Vector4 vector2 = Vector4.Transform(new Vector4(x, y, 0f, 1f), result);
		Vector3 vector3 = new Vector3(vector.X, vector.Y, vector.Z) / vector.W;
		Vector3 vector4 = new Vector3(vector2.X, vector2.Y, vector2.Z) / vector2.W;
		return new Ray3(vector3, Vector3.Normalize(vector4 - vector3));
	}

	public static float? Intersect(Ray3 ray, MeshAsset mesh, Matrix4x4 model, uint? lod = null, bool frontOnly = false)
	{
		return IntersectPart(ray, mesh, model, lod, frontOnly)?.Distance;
	}

	public static (float Distance, int Part)? IntersectPart(Ray3 ray, MeshAsset mesh, Matrix4x4 model, uint? lod = null, bool frontOnly = false)
	{
		if (!Matrix4x4.Invert(model, out var result))
		{
			return null;
		}
		bool flag = frontOnly && model.GetDeterminant() < 0f;
		Ray3 ray2 = new Ray3(Vector3.Transform(ray.Origin, result), Vector3.TransformNormal(ray.Direction, result));
		if (!Bounds(ray2, mesh.Bounds))
		{
			return null;
		}
		float num = float.PositiveInfinity;
		int item = -1;
		uint num2 = lod ?? mesh.LodMasks[0];
		for (int i = 0; i < mesh.Parts.Length; i++)
		{
			MeshPart meshPart = mesh.Parts[i];
			if (meshPart.LodMask != num2)
			{
				continue;
			}
			bool flag2 = frontOnly && meshPart.OneSided;
			for (int j = 0; j < meshPart.Indices.Length; j += 3)
			{
				Vector3 position = meshPart.Vertices[meshPart.Indices[j]].Position;
				Vector3 vector = meshPart.Vertices[meshPart.Indices[j + 1]].Position - position;
				Vector3 vector2 = meshPart.Vertices[meshPart.Indices[j + 2]].Position - position;
				Vector3 vector3 = Vector3.Cross(ray2.Direction, vector2);
				float num3 = Vector3.Dot(vector, vector3);
				if (Math.Abs(num3) < 1E-08f || (flag2 && num3 > 0f != flag))
				{
					continue;
				}
				Vector3 vector4 = ray2.Origin - position;
				float num4 = Vector3.Dot(vector4, vector3) / num3;
				if (num4 < 0f || num4 > 1f)
				{
					continue;
				}
				Vector3 vector5 = Vector3.Cross(vector4, vector);
				float num5 = Vector3.Dot(ray2.Direction, vector5) / num3;
				if (!(num5 < 0f) && !(num4 + num5 > 1f))
				{
					float num6 = Vector3.Dot(vector2, vector5) / num3;
					if (num6 >= 0f && num6 < num)
					{
						num = num6;
						item = i;
					}
				}
			}
		}
		if (!float.IsFinite(num))
		{
			return null;
		}
		return (num, item);
	}

	public static float? Enter(Ray3 ray, Vector3 center, Vector3 extents)
	{
		float num = 0f;
		float num2 = float.PositiveInfinity;
		for (int i = 0; i < 3; i++)
		{
			float num3 = ray.Origin[i];
			float num4 = ray.Direction[i];
			float num5 = center[i] - extents[i];
			float num6 = center[i] + extents[i];
			if (Math.Abs(num4) < 1E-10f)
			{
				if (num3 < num5 || num3 > num6)
				{
					return null;
				}
				continue;
			}
			float val = (num5 - num3) / num4;
			float val2 = (num6 - num3) / num4;
			num = Math.Max(num, Math.Min(val, val2));
			num2 = Math.Min(num2, Math.Max(val, val2));
			if (num2 < num)
			{
				return null;
			}
		}
		return num;
	}

	public static (int Index, float Distance)? Nearest(List<(int Index, float Enter)> boxes, Func<int, float?> exact)
	{
		boxes.Sort(((int Index, float Enter) a, (int Index, float Enter) b) => a.Enter.CompareTo(b.Enter));
		float num = float.PositiveInfinity;
		int num2 = -1;
		foreach (var box in boxes)
		{
			var (num3, _) = box;
			if (box.Enter > num)
			{
				break;
			}
			float? num4 = exact(num3);
			if (num4.HasValue)
			{
				float valueOrDefault = num4.GetValueOrDefault();
				if (valueOrDefault < num)
				{
					num = valueOrDefault;
					num2 = num3;
				}
			}
		}
		if (num2 < 0)
		{
			return null;
		}
		return (num2, num);
	}

	private static bool Bounds(Ray3 ray, Bounds3 bounds)
	{
		float num = 0f;
		float num2 = float.PositiveInfinity;
		for (int i = 0; i < 3; i++)
		{
			float num3 = ray.Origin[i];
			float num4 = ray.Direction[i];
			if (Math.Abs(num4) < 1E-10f)
			{
				if (num3 < bounds.Min[i] || num3 > bounds.Max[i])
				{
					return false;
				}
				continue;
			}
			float val = (bounds.Min[i] - num3) / num4;
			float val2 = (bounds.Max[i] - num3) / num4;
			num = Math.Max(num, Math.Min(val, val2));
			num2 = Math.Min(num2, Math.Max(val, val2));
			if (num2 < num)
			{
				return false;
			}
		}
		return true;
	}
}
