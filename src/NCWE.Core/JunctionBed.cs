// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record JunctionBed(ImmutableArray<Vector3> Points, ImmutableArray<Vector3> Ups, float Half)
{
	public float? HeightAt(Vector2 p)
	{
		float num = float.MaxValue;
		Vector3 vector = default;
		Vector3 vector2 = Vector3.UnitZ;
		for (int i = 0; i + 1 < Points.Length; i++)
		{
			Vector2 vector3 = new Vector2(Points[i].X, Points[i].Y);
			Vector2 vector4 = new Vector2(Points[i + 1].X, Points[i + 1].Y) - vector3;
			float num2 = ((vector4.LengthSquared() < 1E-10f) ? 0f : Math.Clamp(Vector2.Dot(p - vector3, vector4) / vector4.LengthSquared(), 0f, 1f));
			float num3 = Vector2.DistanceSquared(p, vector3 + vector4 * num2);
			if (!(num3 >= num))
			{
				num = num3;
				vector = Vector3.Lerp(Points[i], Points[i + 1], num2);
				vector2 = ((Ups.Length == Points.Length) ? Vector3.Lerp(Ups[i], Ups[i + 1], num2) : Vector3.UnitZ);
			}
		}
		if (num == float.MaxValue || MathF.Sqrt(num) > Half + 0.3f || vector2.Z < 0.2f)
		{
			return null;
		}
		return vector.Z - (vector2.X * (p.X - vector.X) + vector2.Y * (p.Y - vector.Y)) / vector2.Z;
	}
}
