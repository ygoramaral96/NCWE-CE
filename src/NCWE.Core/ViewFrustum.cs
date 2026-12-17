// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public readonly struct ViewFrustum
{
	private readonly Vector4 _left;

	private readonly Vector4 _right;

	private readonly Vector4 _bottom;

	private readonly Vector4 _top;

	private readonly Vector4 _zero;

	private readonly Vector4 _one;

	public ViewFrustum(Matrix4x4 m)
	{
		Vector4 vector = new Vector4(m.M11, m.M21, m.M31, m.M41);
		Vector4 vector2 = new Vector4(m.M12, m.M22, m.M32, m.M42);
		Vector4 vector3 = new Vector4(m.M13, m.M23, m.M33, m.M43);
		Vector4 vector4 = new Vector4(m.M14, m.M24, m.M34, m.M44);
		_left = Normalize(vector4 + vector);
		_right = Normalize(vector4 - vector);
		_bottom = Normalize(vector4 + vector2);
		_top = Normalize(vector4 - vector2);
		_zero = Normalize(vector3);
		_one = Normalize(vector4 - vector3);
	}

	private static Vector4 Normalize(Vector4 p)
	{
		float num = new Vector3(p.X, p.Y, p.Z).Length();
		if (!(num > 0f))
		{
			return p;
		}
		return p / num;
	}

	public bool Intersects(InstanceBounds bounds, Vector3 origin)
	{
		Vector3 center = bounds.Center - origin;
		if (Inside(_left, center, bounds.Extents) && Inside(_right, center, bounds.Extents) && Inside(_bottom, center, bounds.Extents) && Inside(_top, center, bounds.Extents) && Inside(_zero, center, bounds.Extents))
		{
			return Inside(_one, center, bounds.Extents);
		}
		return false;
	}

	private static bool Inside(Vector4 p, Vector3 center, Vector3 extents)
	{
		return p.X * center.X + p.Y * center.Y + p.Z * center.Z + p.W + Math.Abs(p.X) * extents.X + Math.Abs(p.Y) * extents.Y + Math.Abs(p.Z) * extents.Z >= -0.0005f;
	}
}
