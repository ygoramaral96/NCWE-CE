// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.Fx;

public sealed class VfxValue
{
	public FxValue.Mode Mode { get; set; }

	public float[] A { get; set; } = new float[4];

	public float[] B { get; set; } = new float[4];

	public List<VfxKey> Keys { get; set; } = new List<VfxKey>();

	public bool Uniform { get; set; }

	public bool PerChannel { get; set; } = true;

	public Vector4 VA => V(A);

	public Vector4 VB => V(B);

	public static VfxValue Of(float value)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.A = new float[4] { value, value, value, value };
		vfxValue.B = new float[4] { value, value, value, value };
		return vfxValue;
	}

	public static VfxValue Of(float x, float y, float z, float w = 0f)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.A = new float[4] { x, y, z, w };
		vfxValue.B = new float[4] { x, y, z, w };
		return vfxValue;
	}

	public static VfxValue Random(float min, float max)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.Mode = FxValue.Mode.Random;
		vfxValue.A = new float[4] { min, min, min, min };
		vfxValue.B = new float[4] { max, max, max, max };
		return vfxValue;
	}

	public static VfxValue Random(Vector3 min, Vector3 max)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.Mode = FxValue.Mode.Random;
		vfxValue.A = new float[4] { min.X, min.Y, min.Z, 0f };
		vfxValue.B = new float[4] { max.X, max.Y, max.Z, 0f };
		return vfxValue;
	}

	public static VfxValue Ramp(float start, float end)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.Mode = FxValue.Mode.StartEnd;
		vfxValue.A = new float[4] { start, start, start, start };
		vfxValue.B = new float[4] { end, end, end, end };
		return vfxValue;
	}

	public static VfxValue Ramp(Vector3 start, Vector3 end)
	{
		VfxValue vfxValue = new VfxValue();
		vfxValue.Mode = FxValue.Mode.StartEnd;
		vfxValue.A = new float[4] { start.X, start.Y, start.Z, 0f };
		vfxValue.B = new float[4] { end.X, end.Y, end.Z, 0f };
		return vfxValue;
	}

	public static VfxValue Curve(params (float Time, float Value)[] keys)
	{
		return new VfxValue
		{
			Mode = FxValue.Mode.Curve,
			Keys = keys.Select(((float Time, float Value) k) => new VfxKey(k.Time, k.Value, k.Value, k.Value, k.Value)).ToList()
		};
	}

	public static VfxValue Curve(params (float Time, Vector3 Value)[] keys)
	{
		return new VfxValue
		{
			Mode = FxValue.Mode.Curve,
			Keys = keys.Select(((float Time, Vector3 Value) k) => new VfxKey(k.Time, k.Value.X, k.Value.Y, k.Value.Z, 0f)).ToList()
		};
	}

	public VfxValue AsUniform()
	{
		Uniform = true;
		return this;
	}

	public VfxValue Clone()
	{
		return new VfxValue
		{
			Mode = Mode,
			A = (float[])A.Clone(),
			B = (float[])B.Clone(),
			Keys = Keys.Select((VfxKey k) => k.Clone()).ToList(),
			Uniform = Uniform,
			PerChannel = PerChannel
		};
	}

	private static Vector4 V(float[] a)
	{
		return new Vector4((a.Length != 0) ? a[0] : 0f, (a.Length > 1) ? a[1] : 0f, (a.Length > 2) ? a[2] : 0f, (a.Length > 3) ? a[3] : 0f);
	}

	public void Validate()
	{
		A = Four(A);
		B = Four(B);
		if (Keys == null)
		{
			List<VfxKey> list = (Keys = new List<VfxKey>());
		}
		Keys.RemoveAll((VfxKey k) => k == null);
		foreach (VfxKey key in Keys)
		{
			key.Time = VfxAsset.Clamp(key.Time, 0f, 1f, 0f);
			key.Value = Four(key.Value);
		}
		Keys.Sort((VfxKey a, VfxKey b) => a.Time.CompareTo(b.Time));
		if (Keys.Count > 64)
		{
			Keys.RemoveRange(64, Keys.Count - 64);
		}
		if (Mode == FxValue.Mode.Curve && Keys.Count == 0)
		{
			int num = 2;
			List<VfxKey> list3 = new List<VfxKey>(num);
			CollectionsMarshal.SetCount(list3, num);
			Span<VfxKey> span = CollectionsMarshal.AsSpan(list3);
			span[0] = new VfxKey(0f, A[0], A[1], A[2], A[3]);
			span[1] = new VfxKey(1f, B[0], B[1], B[2], B[3]);
			Keys = list3;
		}
	}

	private static float[] Four(float[]? v)
	{
		float[] array = new float[4];
		if (v != null)
		{
			for (int i = 0; i < 4; i++)
			{
				ref float reference = ref array[i];
				float num;
				if (i < v.Length && float.IsFinite(v[i]))
				{
					num = Math.Clamp(v[i], -1000000f, 1000000f);
				}
				else
				{
					num = ((i > 0 && v.Length != 0 && i >= v.Length) ? array[i - 1] : 0f);
				}
				reference = num;
			}
		}
		return array;
	}

	public FxValue ToFx(int channels)
	{
		int freeAxes = (Uniform ? 1 : Math.Clamp(channels, 1, 4));
		switch (Mode)
		{
		case FxValue.Mode.Random:
			return new FxValue
			{
				Kind = FxValue.Mode.Random,
				A = VA,
				B = VB,
				FreeAxes = freeAxes,
				PerChannel = PerChannel,
				LockX = Uniform,
				LockY = Uniform,
				LockZ = Uniform,
				LockW = Uniform
			};
		case FxValue.Mode.StartEnd:
			return new FxValue
			{
				Kind = FxValue.Mode.StartEnd,
				A = VA,
				B = VB,
				FreeAxes = freeAxes
			};
		case FxValue.Mode.Curve:
		{
			if (Keys.Count == 0)
			{
				return new FxValue
				{
					Kind = FxValue.Mode.Constant,
					A = VA,
					FreeAxes = freeAxes
				};
			}
			float[] array = Keys.Select((VfxKey k) => k.Time).ToArray();
			float[][] array2 = new float[4][];
			int c;
			for (c = 0; c < 4; c++)
			{
				array2[c] = Keys.Select((VfxKey k) => k.Value[c]).ToArray();
			}
			return new FxValue
			{
				Kind = FxValue.Mode.Curve,
				Times = new float[4][] { array, array, array, array },
				Values = array2,
				FreeAxes = freeAxes
			};
		}
		default:
			return new FxValue
			{
				Kind = FxValue.Mode.Constant,
				A = VA,
				FreeAxes = freeAxes
			};
		}
	}

	public static VfxValue FromFx(FxValue v, int channels)
	{
		Vector4 a = v.A;
		Vector4 b = v.B;
		VfxValue vfxValue = new VfxValue();
		vfxValue.Mode = v.Kind;
		vfxValue.A = new float[4] { a.X, a.Y, a.Z, a.W };
		vfxValue.B = new float[4] { b.X, b.Y, b.Z, b.W };
		vfxValue.PerChannel = v.PerChannel;
		vfxValue.Uniform = channels > 1 && v.FreeAxes <= 1 && v.Spill;
		VfxValue vfxValue2 = vfxValue;
		if (v.Kind == FxValue.Mode.Curve)
		{
			List<float> list = (from t in v.Times.SelectMany((float[] t) => t).Where(float.IsFinite)
				select MathF.Round(t, 5)).Distinct().Order().Take(64)
				.ToList();
			if (list.Count == 0)
			{
				list.Add(0f);
			}
			foreach (float item in list)
			{
				Vector4 vector = v.Evaluate(item, new Vector4(0.5f));
				vfxValue2.Keys.Add(new VfxKey(item, vector.X, vector.Y, vector.Z, vector.W));
			}
		}
		if (vfxValue2.Uniform)
		{
			vfxValue2.A = new float[4] { a.X, a.X, a.X, a.X };
			vfxValue2.B = new float[4] { b.X, b.X, b.X, b.X };
			foreach (VfxKey key in vfxValue2.Keys)
			{
				key.Value = new float[4]
				{
					key.Value[0],
					key.Value[0],
					key.Value[0],
					key.Value[0]
				};
			}
		}
		vfxValue2.Validate();
		return vfxValue2;
	}

	public float Magnitude(int channels)
	{
		float num = 0f;
		int num2 = Math.Clamp(channels, 1, 4);
		for (int i = 0; i < num2; i++)
		{
			num = MathF.Max(num, MathF.Abs(A[i]));
			if (Mode != FxValue.Mode.Constant)
			{
				num = MathF.Max(num, MathF.Abs(B[i]));
			}
			if (Mode != FxValue.Mode.Curve)
			{
				continue;
			}
			foreach (VfxKey key in Keys)
			{
				num = MathF.Max(num, MathF.Abs(key.Value[i]));
			}
		}
		return num;
	}
}
