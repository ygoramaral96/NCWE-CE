// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public readonly record struct EulerAngles(float Yaw, float Pitch, float Roll)
{
	public Quaternion ToQuaternion()
	{
		Quaternion value = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Rad(Yaw));
		Quaternion value2 = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Rad(Pitch));
		return Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, Rad(Roll)), value2), value));
		static float Rad(float d)
		{
			return d * (float)Math.PI / 180f;
		}
	}

	public static EulerAngles FromQuaternion(Quaternion q)
	{
		Matrix4x4 matrix4x = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(q));
		float r = MathF.Asin(Math.Clamp(matrix4x.M23, -1f, 1f));
		float r2;
		float r3;
		if (MathF.Abs(matrix4x.M23) < 0.99999f)
		{
			r2 = MathF.Atan2(0f - matrix4x.M21, matrix4x.M22);
			r3 = MathF.Atan2(0f - matrix4x.M13, matrix4x.M33);
		}
		else
		{
			r2 = MathF.Atan2(matrix4x.M12, matrix4x.M11);
			r3 = 0f;
		}
		return new EulerAngles(Deg(r2), Deg(r), Deg(r3));
		static float Deg(float num2)
		{
			float num = num2 * 180f / (float)Math.PI;
			if (!(MathF.Abs(num) < 0.0001f))
			{
				return num;
			}
			return 0f;
		}
	}
}
