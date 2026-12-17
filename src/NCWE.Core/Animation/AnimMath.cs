// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Animation;

public static class AnimMath
{
	public static Quaternion Rotation(Matrix4x4 m)
	{
		Vector3 vector = new Vector3(m.M11, m.M12, m.M13);
		Vector3 vector2 = new Vector3(m.M21, m.M22, m.M23);
		Vector3 vector3 = new Vector3(m.M31, m.M32, m.M33);
		float num = vector.Length();
		float num2 = vector2.Length();
		float num3 = vector3.Length();
		if (num < 1E-12f || num2 < 1E-12f || num3 < 1E-12f)
		{
			return Quaternion.Identity;
		}
		vector /= num;
		vector2 /= num2;
		vector3 /= num3;
		if (Vector3.Dot(Vector3.Cross(vector, vector2), vector3) < 0f)
		{
			vector3 = -vector3;
		}
		return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(vector.X, vector.Y, vector.Z, 0f, vector2.X, vector2.Y, vector2.Z, 0f, vector3.X, vector3.Y, vector3.Z, 0f, 0f, 0f, 0f, 1f)));
	}

	public static Vector3 Position(Matrix4x4 m)
	{
		return new Vector3(m.M41, m.M42, m.M43);
	}

	public static Quaternion Between(Vector3 from, Vector3 to)
	{
		from = Vector3.Normalize(from);
		to = Vector3.Normalize(to);
		float num = Math.Clamp(Vector3.Dot(from, to), -1f, 1f);
		if (num > 0.9999999f)
		{
			return Quaternion.Identity;
		}
		if (num < -0.9999999f)
		{
			return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(from, (MathF.Abs(from.X) < 0.8f) ? Vector3.UnitX : Vector3.UnitY)), (float)Math.PI);
		}
		return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + num));
	}

	public static Quaternion FromEuler(Vector3 degrees)
	{
		Vector3 vector = degrees * ((float)Math.PI / 180f);
		return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, vector.Z) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, vector.Y) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, vector.X));
	}

	public static Vector3 ToEuler(Quaternion q)
	{
		q = Quaternion.Normalize(q);
		float num = 2f * (q.W * q.Y - q.Z * q.X);
		float y = ((MathF.Abs(num) >= 1f) ? MathF.CopySign((float)Math.PI / 2f, num) : MathF.Asin(num));
		float x = MathF.Atan2(2f * (q.W * q.X + q.Y * q.Z), 1f - 2f * (q.X * q.X + q.Y * q.Y));
		float z = MathF.Atan2(2f * (q.W * q.Z + q.X * q.Y), 1f - 2f * (q.Y * q.Y + q.Z * q.Z));
		return new Vector3(x, y, z) * (180f / (float)Math.PI);
	}

	public static Quaternion Nlerp(Quaternion a, Quaternion b, float t)
	{
		if (Quaternion.Dot(a, b) < 0f)
		{
			b = -b;
		}
		return Quaternion.Normalize(Quaternion.Lerp(a, b, t));
	}
}
