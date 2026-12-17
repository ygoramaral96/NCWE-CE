// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public sealed class SceneCamera
{
	private double _x;

	private double _y;

	private double _z;

	public const float DefaultFieldOfView = 45f;

	public const float MinFieldOfView = 10f;

	public const float MaxFieldOfView = 120f;

	private float _fieldOfView = 45f;

	private Vector3 Anchor
	{
		get
		{
			return new Vector3((float)_x, (float)_y, (float)_z);
		}
		set
		{
			_x = value.X;
			_y = value.Y;
			_z = value.Z;
		}
	}

	public bool IsFlying { get; private set; }

	public Vector3 Target
	{
		get
		{
			if (!IsFlying)
			{
				return Anchor;
			}
			return Anchor - Offset;
		}
		set
		{
			Anchor = (IsFlying ? (value + Offset) : value);
		}
	}

	public float Distance { get; set; } = 5f;

	public float Yaw { get; set; } = 0.7f;

	public float Pitch { get; set; } = 0.3f;

	public float Radius { get; private set; } = 1f;

	public float FieldOfView
	{
		get
		{
			return _fieldOfView;
		}
		set
		{
			_fieldOfView = (float.IsFinite(value) ? Math.Clamp(value, 10f, 120f) : 45f);
		}
	}

	private float HalfFieldOfView => FieldOfView * (float)Math.PI / 360f;

	private Vector3 Offset => Distance * new Vector3(MathF.Cos(Pitch) * MathF.Sin(Yaw), MathF.Sin(Pitch), MathF.Cos(Pitch) * MathF.Cos(Yaw));

	public Vector3 Eye
	{
		get
		{
			if (!IsFlying)
			{
				return Anchor + Offset;
			}
			return Anchor;
		}
	}

	public Vector3 Forward => -Vector3.Normalize(Offset);

	public Vector3 StreamingCenter
	{
		get
		{
			if (!IsFlying)
			{
				return Target;
			}
			return Eye;
		}
	}

	public Matrix4x4 View => GetFrame(1f, cameraRelative: false).View;

	public CameraFrame GetFrame(float aspect, bool cameraRelative = true)
	{
		Vector3 vector = (cameraRelative ? Anchor : Vector3.Zero);
		Vector3 vector2 = Anchor - vector;
		Vector3 cameraPosition = (IsFlying ? vector2 : (vector2 + Offset));
		Vector3 cameraTarget = (IsFlying ? (vector2 + Forward) : vector2);
		return new CameraFrame(vector, Matrix4x4.CreateLookAt(cameraPosition, cameraTarget, Vector3.UnitY), Projection(aspect));
	}

	public void SetFlying(bool flying)
	{
		if (flying != IsFlying)
		{
			Vector3 vector = Offset * (flying ? 1 : (-1));
			_x += vector.X;
			_y += vector.Y;
			_z += vector.Z;
			IsFlying = flying;
		}
	}

	public void SetEye(Vector3 eye)
	{
		if (!float.IsFinite(eye.X) || !float.IsFinite(eye.Y) || !float.IsFinite(eye.Z))
		{
			throw new ArgumentOutOfRangeException("eye");
		}
		Anchor = (IsFlying ? eye : (eye - Offset));
	}

	public void Move(Vector3 input, float seconds, float speed)
	{
		if (IsFlying)
		{
			if (!float.IsFinite(seconds) || !float.IsFinite(speed) || speed < 0f || !float.IsFinite(input.LengthSquared()))
			{
				throw new ArgumentOutOfRangeException("input");
			}
			Vector3 value = Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY)) * input.X + Vector3.UnitY * input.Y + Forward * input.Z;
			if (value.LengthSquared() > 1f)
			{
				value = Vector3.Normalize(value);
			}
			double num = (double)speed * (double)Math.Clamp(seconds, 0f, 0.1f);
			_x += (double)value.X * num;
			_y += (double)value.Y * num;
			_z += (double)value.Z * num;
		}
	}

	public void Frame(Bounds3 bounds)
	{
		Radius = bounds.Radius;
		Distance = Radius * 3.2f;
		Target = bounds.Center;
	}

	public void Fit(Bounds3 bounds, float aspect, bool anyYaw = false, float margin = 1.1f)
	{
		Frame(bounds);
		float num = MathF.Tan(HalfFieldOfView) / Math.Min(1f, aspect);
		float num2 = num * aspect;
		Vector3 vector = bounds.Size * 0.5f;
		float yaw = Yaw;
		float x = 0f;
		for (int i = 0; i < ((!anyYaw) ? 1 : 16); i++)
		{
			Yaw = yaw + (float)i * (float)Math.PI / 8f;
			Vector3 forward = Forward;
			Vector3 vector2 = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
			Vector3 vector3 = Vector3.Cross(vector2, forward);
			for (int j = 0; j < 8; j++)
			{
				Vector3 vector4 = new Vector3(((j & 1) == 0) ? (0f - vector.X) : vector.X, ((j & 2) == 0) ? (0f - vector.Y) : vector.Y, ((j & 4) == 0) ? (0f - vector.Z) : vector.Z);
				float num3 = MathF.Abs(Vector3.Dot(vector4, vector2));
				float num4 = MathF.Abs(Vector3.Dot(vector4, vector3));
				float num5 = Vector3.Dot(vector4, forward);
				x = MathF.Max(x, MathF.Max(num3 / num2, num4 / num) * margin - num5);
			}
		}
		Yaw = yaw;
		Distance = MathF.Max(x, Radius * 0.05f);
	}

	public void Orbit(float x, float y)
	{
		Yaw += x;
		Pitch = Math.Clamp(Pitch + y, -1.5f, 1.5f);
	}

	public void Zoom(float delta)
	{
		Distance = Math.Clamp(Distance * MathF.Exp((0f - delta) * 0.12f), Radius * 0.02f, Radius * 1000f);
	}

	public void Pan(float x, float y)
	{
		Vector3 forward = Forward;
		Vector3 vector = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
		Vector3 vector2 = Vector3.Cross(vector, forward);
		Vector3 vector3 = (vector * x + vector2 * y) * Distance * 0.0015f;
		_x += vector3.X;
		_y += vector3.Y;
		_z += vector3.Z;
	}

	public Matrix4x4 Projection(float aspect)
	{
		if (!float.IsFinite(aspect) || aspect <= 0f)
		{
			throw new ArgumentOutOfRangeException("aspect");
		}
		float num = (IsFlying ? 0.01f : Math.Max(Radius * 0.001f, 0.0001f));
		float num2 = Math.Max(Distance + Radius * 100f, IsFlying ? 10000f : (num * 1000f));
		float num3 = Math.Min(1f, aspect) / MathF.Tan(HalfFieldOfView);
		return new Matrix4x4(num3 / aspect, 0f, 0f, 0f, 0f, num3, 0f, 0f, 0f, 0f, num / (num2 - num), -1f, 0f, 0f, num * num2 / (num2 - num), 0f);
	}
}
