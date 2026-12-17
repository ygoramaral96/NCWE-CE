// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.Numerics;

namespace NCWE.Core;

public sealed class ModalTransform
{
	private Vector2 _pointerStart;

	private Vector2 _pointer;

	private Vector2 _anglePointer;

	private float _angle;

	private Vector3 _lastMove;

	public ModalKind Kind { get; private set; }

	public int Axis { get; private set; } = -1;

	public bool Plane { get; private set; }

	public bool Local { get; private set; }

	public string Typed { get; private set; } = "";

	public Matrix4x4 Start { get; }

	public Vector3 GameDelta { get; private set; }

	public float Degrees { get; private set; }

	public float Factor { get; private set; } = 1f;

	public Vector2? PivotOnScreen { get; private set; }

	public Vector2 Pointer => _pointer;

	public float? TypedValue
	{
		get
		{
			bool flag = Typed.Length > 0;
			float result = default;
			if (flag)
			{
				bool flag2;
				switch (Typed)
				{
				case "-":
				case ".":
				case "-.":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = float.TryParse(flag2 ? "0" : Typed, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
			}
			if (!flag || !float.IsFinite(result))
			{
				return null;
			}
			return result;
		}
	}

	public ModalTransform(ModalKind kind, Matrix4x4 pivot, Vector2 pointer)
	{
		Kind = kind;
		Start = pivot;
		_pointerStart = (_pointer = (_anglePointer = pointer));
	}

	public void SetKind(ModalKind kind)
	{
		if (kind != Kind)
		{
			Kind = kind;
			Typed = "";
			_pointerStart = (_anglePointer = _pointer);
			_angle = 0f;
			_lastMove = default;
			Axis = -1;
			bool plane = (Local = false);
			Plane = plane;
		}
	}

	public void PressAxis(int axis, bool plane)
	{
		if ((axis < 0 || axis > 2) ? true : false)
		{
			return;
		}
		bool flag = Axis == axis && Plane == plane;
		if (Kind == ModalKind.Scale)
		{
			if (flag)
			{
				Axis = -1;
				Plane = false;
			}
			else
			{
				Axis = axis;
				Plane = plane;
			}
			Local = Axis >= 0;
		}
		else if (!flag)
		{
			Axis = axis;
			Plane = plane;
			Local = false;
		}
		else if (!Local)
		{
			Local = true;
		}
		else
		{
			Axis = -1;
			bool plane2 = (Local = false);
			Plane = plane2;
		}
		_lastMove = default;
	}

	public bool Type(char c)
	{
		if (c == ',')
		{
			c = '.';
		}
		if (c == '-')
		{
			Typed = (Typed.StartsWith('-') ? Typed.Substring(1) : ("-" + Typed));
			return true;
		}
		bool flag;
		if (c == '.')
		{
			flag = Typed.Contains('.');
		}
		else
		{
			bool flag2 = ((c < '0' || c > '9') ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return false;
		}
		if (Typed.TrimStart('-').Length >= 9)
		{
			return false;
		}
		Typed += c;
		return true;
	}

	public bool Backspace()
	{
		if (Typed.Length == 0)
		{
			return false;
		}
		string typed = Typed;
		Typed = typed.Substring(0, typed.Length - 1);
		return true;
	}

	public static Vector3 GameAxis(int axis)
	{
		return axis switch
		{
			0 => Vector3.UnitX, 
			1 => -Vector3.UnitZ, 
			_ => Vector3.UnitY, 
		};
	}

	public Vector3 Direction(int axis)
	{
		if (!Local && Kind != ModalKind.Scale)
		{
			return GameAxis(axis);
		}
		Vector3 value = Vector3.TransformNormal(GameAxis(axis), Start);
		if (!(value.LengthSquared() > 1E-12f))
		{
			return GameAxis(axis);
		}
		return Vector3.Normalize(value);
	}

	public Matrix4x4 Update(CameraFrame frame, Vector2 viewport, Vector2 delta, bool precise = false, float? step = null)
	{
		_pointer += delta * (precise ? 0.1f : 1f);
		Vector3 vector = Start.Translation - frame.Origin;
		Matrix4x4 viewProjection = frame.ViewProjection;
		Vector2 vector2 = (PivotOnScreen = Project(vector, viewProjection, viewport)) ?? (viewport / 2f);
		Vector2 vector4 = _anglePointer - vector2;
		Vector2 to = _pointer - vector2;
		if (vector4.LengthSquared() > 4f && to.LengthSquared() > 4f)
		{
			_angle += ScreenAngle(vector4, to);
		}
		_anglePointer = _pointer;
		return Kind switch
		{
			ModalKind.Rotate => Rotated(frame, viewport, vector, viewProjection, vector2, step), 
			ModalKind.Scale => Scaled(vector2, step), 
			_ => Moved(frame, viewport, vector, step), 
		};
	}

	private Matrix4x4 Moved(CameraFrame frame, Vector2 viewport, Vector3 pivot, float? step)
	{
		float? typedValue = TypedValue;
		Vector3 vector;
		if (typedValue.HasValue)
		{
			float valueOrDefault = typedValue.GetValueOrDefault();
			int axis = ((Axis >= 0) ? ((!Plane) ? Axis : ((Axis == 0) ? 1 : 0)) : 0);
			vector = Direction(axis) * valueOrDefault;
			goto IL_0240;
		}
		Ray3 ray = ScenePicking.ViewRay(_pointerStart, viewport, frame.View, frame.Projection);
		Ray3 ray2 = ScenePicking.ViewRay(_pointer, viewport, frame.View, frame.Projection);
		Vector3? vector3;
		if (Axis >= 0 && !Plane)
		{
			Vector3 vector2 = Direction(Axis);
			typedValue = Along(ray2, pivot, vector2);
			if (typedValue.HasValue)
			{
				float valueOrDefault2 = typedValue.GetValueOrDefault();
				typedValue = Along(ray, pivot, vector2);
				if (typedValue.HasValue)
				{
					float valueOrDefault3 = typedValue.GetValueOrDefault();
					vector3 = vector2 * Snapped(valueOrDefault2 - valueOrDefault3, step);
					goto IL_010a;
				}
			}
			vector3 = null;
			goto IL_010a;
		}
		Vector3 normal = ((Axis >= 0) ? Direction(Axis) : ScenePicking.ViewRay(viewport / 2f, viewport, frame.View, frame.Projection).Direction);
		Vector3? vector4 = OnPlane(ray2, pivot, normal);
		Vector3? vector5;
		if (vector4.HasValue)
		{
			Vector3 valueOrDefault4 = vector4.GetValueOrDefault();
			vector4 = OnPlane(ray, pivot, normal);
			if (vector4.HasValue)
			{
				Vector3 valueOrDefault5 = vector4.GetValueOrDefault();
				vector5 = valueOrDefault4 - valueOrDefault5;
				goto IL_01aa;
			}
		}
		vector5 = null;
		goto IL_01aa;
		IL_010a:
		Vector3? vector6 = vector3;
		goto IL_0223;
		IL_0240:
		_lastMove = vector;
		GameDelta = Coordinates.ViewToGame(vector);
		Matrix4x4 start = Start;
		start.Translation += vector;
		return start;
		IL_01aa:
		vector6 = vector5;
		if (vector6.HasValue)
		{
			Vector3 valueOrDefault6 = vector6.GetValueOrDefault();
			if (step.HasValue)
			{
				float valueOrDefault7 = step.GetValueOrDefault();
				if (valueOrDefault7 > 0f && !Local)
				{
					vector6 = new Vector3(MathF.Round(valueOrDefault6.X / valueOrDefault7) * valueOrDefault7, MathF.Round(valueOrDefault6.Y / valueOrDefault7) * valueOrDefault7, MathF.Round(valueOrDefault6.Z / valueOrDefault7) * valueOrDefault7);
				}
			}
		}
		goto IL_0223;
		IL_0223:
		vector = vector6 ?? _lastMove;
		goto IL_0240;
	}

	private Matrix4x4 Rotated(CameraFrame frame, Vector2 viewport, Vector3 pivot, Matrix4x4 viewProjection, Vector2 anchor, float? step)
	{
		Ray3 ray = ScenePicking.ViewRay(viewport / 2f, viewport, frame.View, frame.Projection);
		Vector3 direction = ray.Direction;
		Vector3 axis = ((Axis >= 0) ? Direction(Axis) : (-direction));
		float? typedValue = TypedValue;
		float num;
		if (typedValue.HasValue)
		{
			float valueOrDefault = typedValue.GetValueOrDefault();
			num = valueOrDefault * (float)Math.PI / 180f;
		}
		else
		{
			num = _angle * ScreenSense(axis, direction, pivot, MathF.Max(0.05f, (pivot - ray.Origin).Length() * 0.05f), viewProjection, viewport, anchor);
			if (step.HasValue)
			{
				float valueOrDefault2 = step.GetValueOrDefault();
				if (valueOrDefault2 > 0f)
				{
					float num2 = valueOrDefault2 * (float)Math.PI / 180f;
					num = MathF.Round(num / num2) * num2;
				}
			}
		}
		Degrees = num * 180f / (float)Math.PI;
		Vector3 translation = Start.Translation;
		return Start * Matrix4x4.CreateTranslation(-translation) * Matrix4x4.CreateFromAxisAngle(axis, num) * Matrix4x4.CreateTranslation(translation);
	}

	private Matrix4x4 Scaled(Vector2 anchor, float? step)
	{
		float? typedValue = TypedValue;
		float num;
		if (typedValue.HasValue)
		{
			float valueOrDefault = typedValue.GetValueOrDefault();
			num = MathF.Abs(valueOrDefault);
		}
		else
		{
			float num2 = MathF.Max((_pointerStart - anchor).Length(), 30f);
			num = 1f + ((_pointer - anchor).Length() - (_pointerStart - anchor).Length()) / num2;
			if (step.HasValue)
			{
				float valueOrDefault2 = step.GetValueOrDefault();
				if (valueOrDefault2 > 0f)
				{
					num = MathF.Round(num / valueOrDefault2) * valueOrDefault2;
				}
			}
		}
		num = (Factor = Math.Clamp(float.IsFinite(num) ? num : 1f, 0.01f, 1000f));
		Vector3 vector = Vector3.One;
		for (int i = 0; i < 3; i++)
		{
			if (Axis < 0 || Axis == i != Plane)
			{
				Vector3 vector3;
				switch (i)
				{
				case 0:
				{
					Vector3 vector2 = vector;
					vector2.X = num;
					vector3 = vector2;
					break;
				}
				case 1:
				{
					Vector3 vector2 = vector;
					vector2.Z = num;
					vector3 = vector2;
					break;
				}
				default:
				{
					Vector3 vector2 = vector;
					vector2.Y = num;
					vector3 = vector2;
					break;
				}
				}
				vector = vector3;
			}
		}
		return Matrix4x4.CreateScale(vector) * Start;
	}

	private static float Snapped(float value, float? step)
	{
		if (step.HasValue)
		{
			float valueOrDefault = step.GetValueOrDefault();
			if (valueOrDefault > 0f)
			{
				return MathF.Round(value / valueOrDefault) * valueOrDefault;
			}
		}
		return value;
	}

	private static float ScreenAngle(Vector2 from, Vector2 to)
	{
		return MathF.Atan2(from.X * to.Y - from.Y * to.X, Vector2.Dot(from, to));
	}

	private static float ScreenSense(Vector3 axis, Vector3 forward, Vector3 pivot, float reach, Matrix4x4 viewProjection, Vector2 viewport, Vector2 anchor)
	{
		Vector3 value = Vector3.Cross(axis, forward);
		if (value.LengthSquared() < 1E-06f)
		{
			value = Vector3.Cross(axis, (MathF.Abs(axis.Y) < 0.9f) ? Vector3.UnitY : Vector3.UnitX);
		}
		value = Vector3.Normalize(value) * reach;
		Vector3 vector = Vector3.Transform(value, Matrix4x4.CreateFromAxisAngle(axis, 0.05f));
		Vector2? vector2 = Project(pivot + value, viewProjection, viewport);
		if (vector2.HasValue)
		{
			Vector2 valueOrDefault = vector2.GetValueOrDefault();
			vector2 = Project(pivot + vector, viewProjection, viewport);
			if (vector2.HasValue)
			{
				Vector2 valueOrDefault2 = vector2.GetValueOrDefault();
				float x = ScreenAngle(valueOrDefault - anchor, valueOrDefault2 - anchor);
				if (MathF.Abs(x) > 1E-05f)
				{
					return MathF.Sign(x);
				}
			}
		}
		return (Vector3.Dot(axis, forward) > 0f) ? 1 : (-1);
	}

	public static Vector2? Project(Vector3 relative, Matrix4x4 viewProjection, Vector2 viewport)
	{
		Vector4 vector = Vector4.Transform(new Vector4(relative, 1f), viewProjection);
		if (vector.W <= 0.0001f)
		{
			return null;
		}
		return new Vector2((vector.X / vector.W * 0.5f + 0.5f) * viewport.X, (0.5f - vector.Y / vector.W * 0.5f) * viewport.Y);
	}

	private static Vector3? OnPlane(Ray3 ray, Vector3 point, Vector3 normal)
	{
		float num = Vector3.Dot(ray.Direction, normal);
		if (MathF.Abs(num) < 0.02f)
		{
			return null;
		}
		float num2 = Vector3.Dot(point - ray.Origin, normal) / num;
		if (!(num2 > 0f) || !(num2 < 20000f))
		{
			return null;
		}
		return ray.Origin + ray.Direction * num2;
	}

	private static float? Along(Ray3 ray, Vector3 point, Vector3 axis)
	{
		float num = Vector3.Dot(axis, ray.Direction);
		float num2 = 1f - num * num;
		if (num2 < 0.001f)
		{
			return null;
		}
		Vector3 vector = point - ray.Origin;
		float num3 = (num * Vector3.Dot(ray.Direction, vector) - Vector3.Dot(axis, vector)) / num2;
		if (!(MathF.Abs(num3) < 20000f))
		{
			return null;
		}
		return num3;
	}
}
