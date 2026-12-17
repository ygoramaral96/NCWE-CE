// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace NCWE.Core;

public static class RoadCollision
{
	private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C);

	private const float Step = 0.5f;

	private const float Thickness = 0.5f;

	private const float Tolerance = 0.05f;

	private const float Probe = 8f;

	private const float Overlap = 0.03f;

	private static readonly float[] Rows = new float[3] { 0.15f, 0.5f, 0.85f };

	public static ImmutableArray<CollisionShape> Shapes(MeshAsset bent, IReadOnlyList<Matrix4x4> frames)
	{
		Triangle[] array = Triangles(bent);
		if (array.Length == 0 || frames.Count < 2)
		{
			return ImmutableArray<CollisionShape>.Empty;
		}
		ImmutableArray<CollisionShape>.Builder shapes = ImmutableArray.CreateBuilder<CollisionShape>();
		for (int i = 0; i + 1 < frames.Count; i++)
		{
			Vector3 p0 = frames[i].Translation;
			Vector3 vector = frames[i + 1].Translation - p0;
			float num = vector.Length();
			if (num < 0.05f)
			{
				continue;
			}
			Vector3 y = vector / num;
			Vector3 vector2 = Row(frames[i], 0) + Row(frames[i + 1], 0);
			vector2 -= y * Vector3.Dot(vector2, y);
			if (vector2.LengthSquared() < 1E-08f)
			{
				continue;
			}
			Vector3 x = Vector3.Normalize(vector2);
			Vector3 z = Vector3.Cross(x, y);
			if (z.Z < 0f)
			{
				x = -x;
				z = -z;
			}
			Vector3 x2 = Width(frames[i], x);
			Vector3 x3 = Width(frames[i + 1], x);
			Vector3 p1 = frames[i + 1].Translation;
			List<Triangle> list = new List<Triangle>();
			float wMin = float.MaxValue;
			float wMax = float.MinValue;
			Triangle[] array2 = array;
			for (int j = 0; j < array2.Length; j++)
			{
				Triangle item = array2[j];
				float x4 = Vector3.Dot(item.A - p0, y);
				float x5 = Vector3.Dot(item.B - p0, y);
				float y2 = Vector3.Dot(item.C - p0, y);
				if (!(MathF.Max(x4, MathF.Max(x5, y2)) < -1f) && !(MathF.Min(x4, MathF.Min(x5, y2)) > num + 1f))
				{
					list.Add(item);
					InlineArray3<Vector3> buffer = default;
					buffer[0] = item.A;
					buffer[1] = item.B;
					buffer[2] = item.C;
					ReadOnlySpan<Vector3> readOnlySpan = buffer;
					for (int k = 0; k < readOnlySpan.Length; k++)
					{
						float y3 = Vector3.Dot(readOnlySpan[k] - p0, x);
						wMin = MathF.Min(wMin, y3);
						wMax = MathF.Max(wMax, y3);
					}
				}
			}
			if (list.Count == 0 || wMax - wMin < 0.5f)
			{
				continue;
			}
			int num2 = (int)MathF.Ceiling((wMax - wMin) / 0.5f);
			float?[] array3 = new float?[num2];
			for (int l = 0; l < num2; l++)
			{
				float num3 = MathF.Min(wMin + ((float)l + 0.5f) * 0.5f, wMax - 0.05f);
				float[] rows = Rows;
				foreach (float num4 in rows)
				{
					float? num5 = Hit(list, p0 + y * (num * num4) + x * num3 + z * 8f, -z);
					if (num5.HasValue)
					{
						float valueOrDefault = num5.GetValueOrDefault();
						if (valueOrDefault < 16f)
						{
							array3[l] = MathF.Max(array3[l] ?? float.MinValue, 8f - valueOrDefault);
						}
					}
				}
			}
			float lowest = (from h in array3
				where h.HasValue
				select h.Value).DefaultIfEmpty(0f).Min();
			Quaternion rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f)));
			int num6 = -1;
			float num7 = 0f;
			float num8 = 0f;
			for (int num9 = 0; num9 <= num2; num9++)
			{
				float? num10 = ((num9 < num2) ? array3[num9] : ((float?)null));
				if (num6 >= 0 && (!num10.HasValue || MathF.Abs(num10.Value - num8) > 0.05f || MathF.Abs(num10.Value - num7) > 0.05f))
				{
					Box(num6, num9 - 1, num7);
					num6 = -1;
				}
				if (num10.HasValue)
				{
					float valueOrDefault2 = num10.GetValueOrDefault();
					if (num6 < 0)
					{
						num6 = num9;
						num7 = (num8 = valueOrDefault2);
						continue;
					}
				}
				if (num10.HasValue)
				{
					float valueOrDefault3 = num10.GetValueOrDefault();
					num7 = MathF.Max(num7, valueOrDefault3);
					num8 = MathF.Min(num8, valueOrDefault3);
				}
			}
			void Box(int first, int last, float top)
			{
				float num11 = wMin + (float)first * 0.5f;
				float num12 = MathF.Min(wMin + (float)(last + 1) * 0.5f, wMax);
				float num13 = MathF.Min(Vector3.Dot(x2 * num11, y), Vector3.Dot(x2 * num12, y)) - 0.03f;
				float num14 = MathF.Max(Vector3.Dot(p1 + x3 * num11 - p0, y), Vector3.Dot(p1 + x3 * num12 - p0, y)) + 0.03f;
				if (!(num12 - num11 < 0.02f) && !(num14 - num13 < 0.02f))
				{
					Vector3 position = p0 + y * ((num13 + num14) / 2f) + x * ((num11 + num12) / 2f) + z * (top - 0.25f);
					shapes.Add(new CollisionShape(CollisionShapeKind.Box, position, rotation, new Vector3((num12 - num11) / 2f, (num14 - num13) / 2f, 0.25f))
					{
						Material = ((top > lowest + 0.08f) ? "concrete.physmat" : "asphalt.physmat")
					});
				}
			}
		}
		return shapes.ToImmutable();
	}

	private static Triangle[] Triangles(MeshAsset mesh)
	{
		if (mesh.Parts.Length == 0)
		{
			return Array.Empty<Triangle>();
		}
		uint best = mesh.Parts.Min((MeshPart p) => (p.LodMask != 0) ? (p.LodMask & (~p.LodMask + 1)) : uint.MaxValue);
		List<Triangle> list = new List<Triangle>();
		foreach (MeshPart item in mesh.Parts.Where((MeshPart p) => p.LodMask == 0 || (p.LodMask & best) != 0))
		{
			for (int num = 0; num + 2 < item.Indices.Length; num += 3)
			{
				list.Add(new Triangle(Coordinates.ViewToGame(item.Vertices[item.Indices[num]].Position), Coordinates.ViewToGame(item.Vertices[item.Indices[num + 1]].Position), Coordinates.ViewToGame(item.Vertices[item.Indices[num + 2]].Position)));
			}
		}
		return list.ToArray();
	}

	private static float? Hit(List<Triangle> triangles, Vector3 origin, Vector3 direction)
	{
		float? num = null;
		foreach (Triangle triangle in triangles)
		{
			Vector3 vector = triangle.B - triangle.A;
			Vector3 vector2 = triangle.C - triangle.A;
			Vector3 vector3 = Vector3.Cross(direction, vector2);
			float num2 = Vector3.Dot(vector, vector3);
			if (MathF.Abs(num2) < 1E-09f)
			{
				continue;
			}
			float num3 = 1f / num2;
			Vector3 vector4 = origin - triangle.A;
			float num4 = Vector3.Dot(vector4, vector3) * num3;
			if (num4 < 0f || num4 > 1f)
			{
				continue;
			}
			Vector3 vector5 = Vector3.Cross(vector4, vector);
			float num5 = Vector3.Dot(direction, vector5) * num3;
			if (!(num5 < 0f) && !(num4 + num5 > 1f))
			{
				float num6 = Vector3.Dot(vector2, vector5) * num3;
				if (num6 > 0f && (!num.HasValue || num6 < num))
				{
					num = num6;
				}
			}
		}
		return num;
	}

	private static Vector3 Width(Matrix4x4 frame, Vector3 along)
	{
		Vector3 value = Row(frame, 0);
		if (value.LengthSquared() < 1E-10f)
		{
			return along;
		}
		value = Vector3.Normalize(value);
		if (!(Vector3.Dot(value, along) < 0f))
		{
			return value;
		}
		return -value;
	}

	private static Vector3 Row(Matrix4x4 m, int row)
	{
		return row switch
		{
			1 => new Vector3(m.M21, m.M22, m.M23), 
			0 => new Vector3(m.M11, m.M12, m.M13), 
			_ => new Vector3(m.M31, m.M32, m.M33), 
		};
	}
}
