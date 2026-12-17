// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record JunctionArm(string RoadId, bool Forward, float Station, Vector2 Direction, RoadProfile Profile, bool Trimmed, float Cut, ImmutableArray<Vector3> Line)
{
	public Vector3 PointAt(float t)
	{
		if (Line.IsDefaultOrEmpty)
		{
			return default;
		}
		float num = Math.Clamp(t, 0f, Line.Length - 1);
		int num2 = Math.Min((int)num, Line.Length - 2);
		if (num2 >= 0)
		{
			return Vector3.Lerp(Line[num2], Line[num2 + 1], num - (float)num2);
		}
		return Line[0];
	}

	public float HeightAt(float t)
	{
		return PointAt(t).Z;
	}

	public Vector2 TangentAt(float t)
	{
		Vector3 vector = PointAt(MathF.Max(0f, t - 0.75f));
		Vector3 vector2 = PointAt(t + 0.75f);
		Vector2 value = new Vector2(vector2.X - vector.X, vector2.Y - vector.Y);
		if (!(value.LengthSquared() < 1E-08f))
		{
			return Vector2.Normalize(value);
		}
		return Direction;
	}

	public Vector2 Edge(float t, float offset)
	{
		Vector3 vector = PointAt(t);
		Vector2 vector2 = TangentAt(t);
		return new Vector2(vector.X, vector.Y) + new Vector2(0f - vector2.Y, vector2.X) * offset;
	}
}
