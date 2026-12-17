// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace NCWE.Core;

public static class EdgeAlignment
{
	public readonly record struct Neighbour(Bounds3 Local, Matrix4x4 Model, int Rank = 2);

	public readonly record struct Result(Vector3 Shift, float Turn, int Neighbour, int Edges);

	private const float Contact = 0.01f;

	public static PlacementTransform Apply(PlacementTransform transform, Result result)
	{
		return transform with
		{
			Position = transform.Position + Coordinates.ViewToGame(result.Shift),
			Rotation = ((result.Turn == 0f) ? transform.Rotation : Quaternion.Normalize(Quaternion.Concatenate(transform.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, result.Turn))))
		};
	}

	public static Result? Align(Bounds3 local, Matrix4x4 model, IReadOnlyList<Neighbour> neighbours, bool turn = true)
	{
		Result? result = null;
		float num = float.PositiveInfinity;
		for (int i = 0; i < neighbours.Count; i++)
		{
			Neighbour neighbour = neighbours[i];
			Vector3? vector = HorizontalAxis(neighbour.Model);
			if (!vector.HasValue)
			{
				continue;
			}
			Vector3 valueOrDefault = vector.GetValueOrDefault();
			Vector3 vector2 = Vector3.Cross(Vector3.UnitY, valueOrDefault);
			Matrix4x4 model2 = model;
			float num2 = 0f;
			if (turn)
			{
				vector = HorizontalAxis(model);
				if (vector.HasValue)
				{
					Vector3 valueOrDefault2 = vector.GetValueOrDefault();
					num2 = MathF.Atan2(Vector3.Dot(Vector3.Cross(valueOrDefault2, valueOrDefault), Vector3.UnitY), Vector3.Dot(valueOrDefault2, valueOrDefault));
					num2 -= MathF.Round(num2 / ((float)Math.PI / 2f)) * ((float)Math.PI / 2f);
					if (MathF.Abs(num2) < 0.0002f)
					{
						num2 = 0f;
					}
					else
					{
						model2 = model * Matrix4x4.CreateTranslation(-model.Translation) * Matrix4x4.CreateFromAxisAngle(Vector3.UnitY, num2) * Matrix4x4.CreateTranslation(model.Translation);
					}
				}
			}
			var (vector3, vector4) = Extents(local, model2, valueOrDefault, vector2);
			var (vector5, vector6) = Extents(neighbour.Local, neighbour.Model, valueOrDefault, vector2);
			if (vector3.X >= vector5.X + 0.01f && vector3.Y >= vector5.Y + 0.01f && vector3.Z >= vector5.Z + 0.01f && vector4.X <= vector6.X - 0.01f && vector4.Y <= vector6.Y - 0.01f && vector4.Z <= vector6.Z - 0.01f)
			{
				continue;
			}
			Vector3 vector7 = vector4 - vector3;
			float num3 = Math.Clamp(0.35f * MathF.Max(vector7.X, vector7.Z), 0.25f, 1.5f);
			float num4 = Math.Clamp(0.5f * vector7.Y, 0.25f, 1f);
			bool flag = MathF.Abs(vector6.Y - vector3.Y) <= 0.05f && Overlap(vector3, vector4, vector5, vector6, 0) > 0.01f && Overlap(vector3, vector4, vector5, vector6, 2) > 0.01f;
			for (int j = (flag ? 1 : 0); j < (flag ? 2 : 3); j++)
			{
				float num5 = Touch(vector3, vector4, vector5, vector6, j, (j == 1) ? num4 : num3);
				if (float.IsNaN(num5))
				{
					continue;
				}
				Vector3 vector8 = Set(Vector3.Zero, j, num5);
				int num6 = 1;
				int num7 = ((j != 1) ? 1 : 0);
				bool flag2 = false;
				for (int k = 0; k < 3; k++)
				{
					if (k == j)
					{
						continue;
					}
					float num8 = Nearest(Get(vector5, k) - Get(vector3, k), Get(vector6, k) - Get(vector4, k), (k == 1) ? num4 : num3);
					if (float.IsNaN(num8) && k != 1 && j != 1)
					{
						num8 = Touch(vector3, vector4, vector5, vector6, k, num3);
						flag2 = !float.IsNaN(num8);
					}
					if (!float.IsNaN(num8))
					{
						vector8 = Set(vector8, k, num8);
						num6++;
						if (k != 1)
						{
							num7++;
						}
					}
				}
				if (num7 == 0)
				{
					continue;
				}
				Vector3 lo = vector3 + vector8;
				Vector3 hi = vector4 + vector8;
				if (!(Gap(lo, hi, vector5, vector6, 0) > 0.01f) && !(Gap(lo, hi, vector5, vector6, 1) > 0.01f) && !(Gap(lo, hi, vector5, vector6, 2) > 0.01f))
				{
					float num9 = (float)(neighbour.Rank * 1000 + (2 - num7) * 100 + (flag2 ? 50 : 0)) + vector8.Length() + MathF.Abs(num2);
					if (!(num9 >= num))
					{
						num = num9;
						result = new Result(valueOrDefault * vector8.X + Vector3.UnitY * vector8.Y + vector2 * vector8.Z, num2, i, num6);
					}
				}
			}
		}
		if (result.HasValue)
		{
			Result valueOrDefault3 = result.GetValueOrDefault();
			if (valueOrDefault3.Shift.Length() > 0.0001f || valueOrDefault3.Turn != 0f)
			{
				return valueOrDefault3;
			}
		}
		return null;
	}

	private static Vector3? HorizontalAxis(Matrix4x4 model)
	{
		InlineArray3<Vector3> buffer = default;
		buffer[0] = Vector3.TransformNormal(Vector3.UnitX, model);
		buffer[1] = Vector3.TransformNormal(Vector3.UnitY, model);
		buffer[2] = Vector3.TransformNormal(Vector3.UnitZ, model);
		ReadOnlySpan<Vector3> readOnlySpan = buffer;
		int num = -1;
		float num2 = 0.996f;
		for (int i = 0; i < 3; i++)
		{
			float num3 = readOnlySpan[i].Length();
			if (num3 < 1E-06f)
			{
				return null;
			}
			float num4 = MathF.Abs(readOnlySpan[i].Y) / num3;
			if (num4 > num2)
			{
				num2 = num4;
				num = i;
			}
		}
		if (num < 0)
		{
			return null;
		}
		Vector3 vector = readOnlySpan[(num + 1) % 3];
		vector.Y = 0f;
		Vector3 value = vector;
		if (!(value.LengthSquared() < 1E-10f))
		{
			return Vector3.Normalize(value);
		}
		return null;
	}

	private static (Vector3 Lo, Vector3 Hi) Extents(Bounds3 local, Matrix4x4 model, Vector3 u, Vector3 v)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		for (int i = 0; i < 8; i++)
		{
			Vector3 vector3 = Vector3.Transform(new Vector3(((i & 1) == 0) ? local.Min.X : local.Max.X, ((i & 2) == 0) ? local.Min.Y : local.Max.Y, ((i & 4) == 0) ? local.Min.Z : local.Max.Z), model);
			Vector3 value = new Vector3(Vector3.Dot(vector3, u), vector3.Y, Vector3.Dot(vector3, v));
			vector = Vector3.Min(vector, value);
			vector2 = Vector3.Max(vector2, value);
		}
		return (Lo: vector, Hi: vector2);
	}

	private static float Touch(Vector3 lo, Vector3 hi, Vector3 nLo, Vector3 nHi, int axis, float pull)
	{
		float num = Get(lo, axis);
		float num2 = Get(hi, axis);
		float num3 = Get(nLo, axis);
		float num4 = Get(nHi, axis);
		bool flag = num < num4 - 0.01f && num2 > num3 + 0.01f;
		return Nearest(num4 - num, num3 - num2, flag ? Math.Clamp(0.5f * (num2 - num) + 0.1f, 0.25f, (axis == 1) ? 1f : 3f) : pull);
	}

	private static float Nearest(float first, float second, float reach)
	{
		float num = ((MathF.Abs(first) <= MathF.Abs(second)) ? first : second);
		if (!(MathF.Abs(num) <= reach))
		{
			return float.NaN;
		}
		return num;
	}

	private static float Overlap(Vector3 lo, Vector3 hi, Vector3 nLo, Vector3 nHi, int axis)
	{
		return MathF.Min(Get(hi, axis), Get(nHi, axis)) - MathF.Max(Get(lo, axis), Get(nLo, axis));
	}

	private static float Gap(Vector3 lo, Vector3 hi, Vector3 nLo, Vector3 nHi, int axis)
	{
		return 0f - Overlap(lo, hi, nLo, nHi, axis);
	}

	private static float Get(Vector3 v, int axis)
	{
		return axis switch
		{
			0 => v.X, 
			1 => v.Y, 
			_ => v.Z, 
		};
	}

	private static Vector3 Set(Vector3 v, int axis, float value)
	{
		switch (axis)
		{
		case 0:
		{
			Vector3 result = v;
			result.X = value;
			return result;
		}
		case 1:
		{
			Vector3 result = v;
			result.Y = value;
			return result;
		}
		default:
		{
			Vector3 result = v;
			result.Z = value;
			return result;
		}
		}
	}
}
