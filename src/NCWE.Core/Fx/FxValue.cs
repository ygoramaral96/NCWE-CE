// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxValue
{
	public enum Mode
	{
		Constant,
		Random,
		StartEnd,
		Curve
	}

	public static readonly FxValue Zero = Constant(0f);

	public static readonly FxValue One = Constant(1f);

	public Mode Kind { get; init; }

	public Vector4 A { get; init; }

	public Vector4 B { get; init; }

	public float[][] Times { get; init; } = Array.Empty<float[]>();

	public float[][] Values { get; init; } = Array.Empty<float[]>();

	public int FreeAxes { get; init; } = 4;

	public bool Spill { get; init; } = true;

	public bool LockX { get; init; }

	public bool LockY { get; init; }

	public bool LockZ { get; init; }

	public bool LockW { get; init; }

	public bool PerChannel { get; init; } = true;

	public bool IsConstant => Kind == Mode.Constant;

	public bool Varies
	{
		get
		{
			Mode kind = Kind;
			if ((uint)(kind - 2) <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	public static FxValue Constant(float value)
	{
		return new FxValue
		{
			Kind = Mode.Constant,
			A = new Vector4(value)
		};
	}

	public static FxValue Constant(Vector4 value)
	{
		return new FxValue
		{
			Kind = Mode.Constant,
			A = value
		};
	}

	public Vector4 Evaluate(float t, Vector4 random)
	{
		Vector4 result;
		switch (Kind)
		{
		case Mode.Random:
			if (!PerChannel)
			{
				random = new Vector4(random.X);
			}
			else
			{
				float num;
				if (LockX)
				{
					num = random.X;
				}
				else if (LockY)
				{
					num = random.Y;
				}
				else
				{
					num = (LockZ ? random.Z : random.W);
				}
				if (LockX)
				{
					random.X = num;
				}
				if (LockY)
				{
					random.Y = num;
				}
				if (LockZ)
				{
					random.Z = num;
				}
				if (LockW)
				{
					random.W = num;
				}
			}
			result = A + (B - A) * random;
			break;
		case Mode.StartEnd:
			result = Vector4.Lerp(A, B, Math.Clamp(t, 0f, 1f));
			break;
		case Mode.Curve:
			result = new Vector4(Sample(0, t), Sample(1, t), Sample(2, t), Sample(3, t));
			break;
		default:
			result = A;
			break;
		}
		if (Spill && FreeAxes < 4)
		{
			float num2;
			if (FreeAxes <= 1)
			{
				num2 = result.X;
			}
			else
			{
				num2 = ((FreeAxes == 2) ? result.Y : result.Z);
			}
			if (FreeAxes <= 1)
			{
				result.Y = num2;
			}
			if (FreeAxes <= 2)
			{
				result.Z = num2;
			}
			result.W = num2;
		}
		return result;
	}

	public float Float(float t, float random)
	{
		return Evaluate(t, new Vector4(random)).X;
	}

	private float Sample(int channel, float t)
	{
		if (Times.Length == 0)
		{
			return 0f;
		}
		int num = Math.Min(channel, Times.Length - 1);
		float[] array = Times[num];
		float[] array2 = Values[num];
		int num2 = Math.Min(array.Length, array2.Length);
		if (num2 == 0)
		{
			return 0f;
		}
		if (t <= array[0])
		{
			return array2[0];
		}
		if (t >= array[num2 - 1])
		{
			return array2[num2 - 1];
		}
		int num3 = 0;
		int num4 = num2 - 1;
		while (num4 - num3 > 1)
		{
			int num5 = num3 + num4 >> 1;
			if (array[num5] <= t)
			{
				num3 = num5;
			}
			else
			{
				num4 = num5;
			}
		}
		float num6 = array[num4] - array[num3];
		if (!(num6 <= 1E-07f))
		{
			return array2[num3] + (array2[num4] - array2[num3]) * ((t - array[num3]) / num6);
		}
		return array2[num4];
	}

	public float Magnitude()
	{
		float m = 0f;
		if (Kind == Mode.Curve)
		{
			float[][] values = Values;
			foreach (float[] array in values)
			{
				foreach (float x in array)
				{
					m = MathF.Max(m, MathF.Abs(x));
				}
			}
		}
		else
		{
			Take(A);
			if (Kind != Mode.Constant)
			{
				Take(B);
			}
		}
		return m;
		void Take(Vector4 v)
		{
			m = MathF.Max(m, MathF.Max(MathF.Max(MathF.Abs(v.X), MathF.Abs(v.Y)), MathF.Max(MathF.Abs(v.Z), MathF.Abs(v.W))));
		}
	}
}
