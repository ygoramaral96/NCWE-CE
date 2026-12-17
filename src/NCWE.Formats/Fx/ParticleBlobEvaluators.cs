// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Linq;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

internal static class ParticleBlobEvaluators
{
	private enum Kind
	{
		Float,
		Vector,
		Color
	}

	private static readonly float InverseByte = 1f / 255f;

	public static bool IsRandom(IEvaluator? evaluator)
	{
		if (evaluator is CEvaluatorFloatRandomUniform || evaluator is CEvaluatorVectorRandomUniform || evaluator is CEvaluatorColorRandom)
		{
			return true;
		}
		return false;
	}

	public static bool IsCurve(IEvaluator? evaluator)
	{
		if (evaluator is CEvaluatorFloatCurve || evaluator is CEvaluatorVectorCurve || evaluator is CEvaluatorColorCurve || evaluator is CEvaluatorVectorMultiCurve || evaluator is CEvaluatorColorMultiCurve)
		{
			return true;
		}
		return false;
	}

	public static int Axes(IEvaluator evaluator)
	{
		if (evaluator is IEvaluatorVector evaluatorVector)
		{
			return ((Enums.EFreeVectorAxes)evaluatorVector.FreeAxes) switch
			{
				Enums.EFreeVectorAxes.FVA_One => 1, 
				Enums.EFreeVectorAxes.FVA_Two => 2, 
				Enums.EFreeVectorAxes.FVA_Three => 3, 
				_ => 4, 
			};
		}
		return 4;
	}

	public static byte[] Block(IEvaluator? evaluator, int channels, float scale = 1f)
	{
		float[][] array = Rows(evaluator, channels, scale);
		ParticleBlobBytes particleBlobBytes = new ParticleBlobBytes().U16(array.Length).U16(4 + 4 * array.Length * channels);
		float[][] array2 = array;
		foreach (float[] array3 in array2)
		{
			foreach (float value in array3)
			{
				particleBlobBytes.F32(value);
			}
		}
		return particleBlobBytes.ToArray();
	}

	public static int LockByte(IEvaluator evaluator)
	{
		int num = ((Axes(evaluator) == 1) ? 1 : 0);
		if (evaluator is CEvaluatorVectorRandomUniform cEvaluatorVectorRandomUniform)
		{
			num |= (cEvaluatorVectorRandomUniform.LockX ? 2 : 0) | (cEvaluatorVectorRandomUniform.LockY ? 4 : 0) | (cEvaluatorVectorRandomUniform.LockZ ? 8 : 0) | (cEvaluatorVectorRandomUniform.LockW ? 16 : 0);
		}
		return num;
	}

	public static float[][] Rows(IEvaluator? evaluator, int channels, float scale = 1f)
	{
		if (evaluator != null)
		{
			if (!(evaluator is CEvaluatorFloatConst cEvaluatorFloatConst))
			{
				if (!(evaluator is CEvaluatorFloatRandomUniform cEvaluatorFloatRandomUniform))
				{
					if (!(evaluator is CEvaluatorFloatStartEnd cEvaluatorFloatStartEnd))
					{
						if (!(evaluator is CEvaluatorVectorConst cEvaluatorVectorConst))
						{
							if (!(evaluator is CEvaluatorVectorRandomUniform cEvaluatorVectorRandomUniform))
							{
								if (!(evaluator is CEvaluatorVectorStartEnd cEvaluatorVectorStartEnd))
								{
									if (!(evaluator is CEvaluatorColorConst cEvaluatorColorConst))
									{
										if (!(evaluator is CEvaluatorColorRandom cEvaluatorColorRandom))
										{
											if (!(evaluator is CEvaluatorColorStartEnd cEvaluatorColorStartEnd))
											{
												if (!(evaluator is CEvaluatorFloatCurve cEvaluatorFloatCurve))
												{
													if (!(evaluator is CEvaluatorVectorCurve cEvaluatorVectorCurve))
													{
														if (!(evaluator is CEvaluatorColorCurve cEvaluatorColorCurve))
														{
															if (!(evaluator is CEvaluatorVectorMultiCurve cEvaluatorVectorMultiCurve))
															{
																if (evaluator is CEvaluatorColorMultiCurve cEvaluatorColorMultiCurve)
																{
																	return MultiCurveRows(cEvaluatorColorMultiCurve, cEvaluatorColorMultiCurve.Curves, (int)(uint)cEvaluatorColorMultiCurve.NumberOfCurveSamples, channels, scale, color: true);
																}
																throw new ParticleBlobRefusal("unknown evaluator " + evaluator.GetType().Name);
															}
															return MultiCurveRows(cEvaluatorVectorMultiCurve, cEvaluatorVectorMultiCurve.Curves, (int)(uint)cEvaluatorVectorMultiCurve.NumberOfCurveSamples, channels, scale, color: false);
														}
														return CurveRows(cEvaluatorColorCurve, cEvaluatorColorCurve.Curves, (int)(uint)cEvaluatorColorCurve.NumberOfCurveSamples, channels, scale, Kind.Color);
													}
													return CurveRows(cEvaluatorVectorCurve, cEvaluatorVectorCurve.Curves, (int)(uint)cEvaluatorVectorCurve.NumberOfCurveSamples, channels, scale, Kind.Vector);
												}
												return CurveRows(cEvaluatorFloatCurve, cEvaluatorFloatCurve.Curves, (int)(uint)cEvaluatorFloatCurve.NumberOfCurveSamples, channels, scale, Kind.Float);
											}
											return new float[2][]
											{
												Sc(Color01(cEvaluatorColorStartEnd.Start)),
												Sc(Color01(cEvaluatorColorStartEnd.End))
											};
										}
										return new float[2][]
										{
											Sc(Color01(cEvaluatorColorRandom.Min)),
											Sc(WhiteIfUnset(cEvaluatorColorRandom.Max))
										};
									}
									float[] row = WhiteIfUnset(cEvaluatorColorConst.Value);
									return new float[2][]
									{
										Sc(row),
										Sc(row)
									};
								}
								return new float[2][]
								{
									Sc(Spread(V(cEvaluatorVectorStartEnd.Start), cEvaluatorVectorStartEnd, channels)),
									Sc(Spread(V(cEvaluatorVectorStartEnd.End), cEvaluatorVectorStartEnd, channels))
								};
							}
							return new float[2][]
							{
								Sc(Spread(V(cEvaluatorVectorRandomUniform.Min), cEvaluatorVectorRandomUniform, channels)),
								Sc(Spread(V(cEvaluatorVectorRandomUniform.Max), cEvaluatorVectorRandomUniform, channels))
							};
						}
						float[] row2 = Spread(V(cEvaluatorVectorConst.Value), cEvaluatorVectorConst, channels);
						return new float[2][]
						{
							Sc(row2),
							Sc(row2)
						};
					}
					return new float[2][]
					{
						Sc(Fill(cEvaluatorFloatStartEnd.Start)),
						Sc(Fill(cEvaluatorFloatStartEnd.End))
					};
				}
				return new float[2][]
				{
					Sc(Fill(cEvaluatorFloatRandomUniform.Min)),
					Sc(Fill(cEvaluatorFloatRandomUniform.Max))
				};
			}
			return new float[2][]
			{
				Sc(Fill(cEvaluatorFloatConst.Value)),
				Sc(Fill(cEvaluatorFloatConst.Value))
			};
		}
		throw new ParticleBlobRefusal("missing evaluator");
		float[] Fill(float v)
		{
			float[] array = new float[channels];
			Array.Fill(array, v);
			return array;
		}
		float[] Sc(float[] array2)
		{
			float[] array = new float[channels];
			for (int i = 0; i < channels; i++)
			{
				array[i] = ((i < array2.Length) ? array2[i] : 0f) * scale;
			}
			return array;
		}
	}

	private static float[] V(Vector4? v)
	{
		if (v != null)
		{
			return new float[4] { v.X, v.Y, v.Z, v.W };
		}
		return new float[4];
	}

	private static float[] Spread(float[] v, IEvaluator evaluator, int channels)
	{
		float[] array = new float[channels];
		switch (Axes(evaluator))
		{
		case 1:
			Array.Fill(array, At(0));
			return array;
		case 2:
			if (channels >= 3)
			{
				bool flag = evaluator is IEvaluatorVector evaluatorVector && (bool)evaluatorVector.Spill;
				array[0] = At(0);
				array[1] = At(1);
				for (int i = 2; i < channels; i++)
				{
					array[i] = (flag ? At(1) : 0f);
				}
				return array;
			}
			break;
		}
		for (int j = 0; j < channels; j++)
		{
			array[j] = At(j);
		}
		return array;
		float At(int num)
		{
			if (num >= v.Length)
			{
				return 0f;
			}
			return v[num];
		}
	}

	private static float[] WhiteIfUnset(CColor? c)
	{
		if (c != null && ((byte)c.Red != 0 || (byte)c.Green != 0 || (byte)c.Blue != 0 || (byte)c.Alpha != 0))
		{
			return Color01(c);
		}
		return Color01(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);
	}

	private static float[] Color01(CColor? c)
	{
		if (c != null)
		{
			return Color01(c.Red, c.Green, c.Blue, c.Alpha);
		}
		return Color01(0, 0, 0, 0);
	}

	private static float[] Color01(byte r, byte g, byte b, byte a)
	{
		return new float[4]
		{
			(float)(int)r * InverseByte,
			(float)(int)g * InverseByte,
			(float)(int)b * InverseByte,
			(float)(int)a * InverseByte
		};
	}

	public static float[] SampleTimes(int n)
	{
		float[] array = new float[Math.Max(n, 0)];
		float num = 0f;
		float num2 = ((n > 1) ? (1f / (float)(n - 1)) : 0f);
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = num;
			num += num2;
		}
		return array;
	}

	private static (float T, float[] V)[] DefaultCurve(Kind kind)
	{
		if (kind == Kind.Color)
		{
			return new (float, float[])[2]
			{
				(0f, new float[4] { 1f, 1f, 1f, 1f }),
				(1f, new float[4] { 1f, 1f, 1f, 1f })
			};
		}
		return new (float, float[])[4]
		{
			(0f, new float[4]),
			(0.33f, new float[4] { 1f, 1f, 1f, 1f }),
			(0.66f, new float[4] { 1f, 1f, 1f, 1f }),
			(1f, new float[4])
		};
	}

	private static float[][] CurveRows(IEvaluator evaluator, IRedLegacySingleChannelCurve? curve, int n, int channels, float s, Kind kind)
	{
		if (n < 0 || n > 16384)
		{
			throw new ParticleBlobRefusal("curve sample count out of range");
		}
		Enums.EInterpolationType interp = Enums.EInterpolationType.Linear;
		(float, float[])[] array;
		if (curve == null)
		{
			array = DefaultCurve(kind);
		}
		else
		{
			interp = curve.InterpolationType;
			array = (from p in curve.GetCurvePoints()
				select ((float, float[]))(p.GetPoint(), Value(p.GetValue())) into p
				orderby p.Item1
				select p).ToArray();
		}
		float[][] array2 = new float[n][];
		if (array.Length == 0)
		{
			for (int num = 0; num < n; num++)
			{
				array2[num] = new float[channels];
			}
			return array2;
		}
		(float, float)[][] array3 = new (float, float)[channels][];
		int ch;
		for (ch = 0; ch < channels; ch++)
		{
			array3[ch] = array.Select(((float T, float[] V) p) =>
			{
				var (item, _) = p;
				return (T: item, kind switch
				{
					Kind.Float => p.V[0], 
					Kind.Vector => Spread(p.V, evaluator, channels)[ch], 
					_ => (ch < p.V.Length) ? p.V[ch] : 0f, 
				});
			}).ToArray();
		}
		float[] array4 = SampleTimes(n);
		for (int num2 = 0; num2 < n; num2++)
		{
			float[] array5 = new float[channels];
			for (int num3 = 0; num3 < channels; num3++)
			{
				float num4 = Eval(interp, array3[num3], array4[num2]);
				if (kind == Kind.Color)
				{
					num4 = Clamp01(num4);
				}
				array5[num3] = num4 * s;
			}
			array2[num2] = array5;
		}
		return array2;
	}

	private static float[] Value(IRedType? value)
	{
		if (!(value is CFloat cFloat))
		{
			if (!(value is Vector4 vector))
			{
				if (!(value is Vector3 vector2))
				{
					if (!(value is Vector2 vector3))
					{
						if (!(value is HDRColor hDRColor))
						{
							if (value is CColor c)
							{
								return Color01(c);
							}
							throw new ParticleBlobRefusal("unknown curve value " + (value?.GetType().Name ?? "null"));
						}
						return new float[4] { hDRColor.Red, hDRColor.Green, hDRColor.Blue, hDRColor.Alpha };
					}
					return new float[2] { vector3.X, vector3.Y };
				}
				return new float[3] { vector2.X, vector2.Y, vector2.Z };
			}
			return new float[4] { vector.X, vector.Y, vector.Z, vector.W };
		}
		return new float[1] { cFloat };
	}

	private static float Clamp01(float x)
	{
		x = ((0f > x) ? 0f : x);
		if (!(1f < x))
		{
			return x;
		}
		return 1f;
	}

	private static float[][] MultiCurveRows(IEvaluator evaluator, IRedMultiChannelCurve? curve, int n, int channels, float s, bool color)
	{
		if (n < 0 || n > 16384)
		{
			throw new ParticleBlobRefusal("curve sample count out of range");
		}
		(float, float)[][] array = ((curve == null) ? Array.Empty<(float, float)[]>() : MultiCurveChannels(curve));
		Enums.EInterpolationType interp = curve?.InterpolationType ?? Enums.EInterpolationType.Linear;
		float[][] array2 = new float[n][];
		float[] array3 = SampleTimes(n);
		for (int i = 0; i < n; i++)
		{
			float[] array4 = new float[4];
			for (int j = 0; j < 4; j++)
			{
				array4[j] = ((array.Length != 0) ? Eval(interp, array[Math.Min(j, array.Length - 1)], array3[i]) : 0f);
			}
			if (!color)
			{
				array4 = Spread(array4, evaluator, channels);
			}
			else
			{
				for (int k = 0; k < 4; k++)
				{
					array4[k] = Clamp01(array4[k]);
				}
			}
			float[] array5 = new float[channels];
			for (int l = 0; l < channels; l++)
			{
				array5[l] = ((l < array4.Length) ? array4[l] : 0f) * s;
			}
			array2[i] = array5;
		}
		return array2;
	}

	private static (float T, float V)[][] MultiCurveChannels(IRedMultiChannelCurve curve)
	{
		byte[] array = curve.Data ?? Array.Empty<byte>();
		int num = (int)Math.Min(curve.NumChannels, 64u);
		(float, float)[][] array2 = new (float, float)[num][];
		for (int i = 0; i < num; i++)
		{
			if (i * 12 + 12 > array.Length)
			{
				throw new ParticleBlobRefusal("multi-curve buffer too short");
			}
			int num2 = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(i * 12));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(i * 12 + 4));
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(i * 12 + 8));
			if (num2 < 0 || num3 < 0 || num4 < 0 || num3 + 4L * (long)num2 > array.Length || num4 + 4L * (long)num2 > array.Length)
			{
				throw new ParticleBlobRefusal("multi-curve buffer out of range");
			}
			array2[i] = new (float, float)[num2];
			for (int j = 0; j < num2; j++)
			{
				array2[i][j] = (BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(num3 + 4 * j)), BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(num4 + 4 * j)));
			}
		}
		return array2;
	}

	public static float Eval(Enums.EInterpolationType interp, (float T, float V)[] p, float t)
	{
		if (p.Length == 0)
		{
			return 0f;
		}
		int num;
		switch (interp)
		{
		case Enums.EInterpolationType.Constant:
		{
			float item = p[0].V;
			for (num = 0; num < p.Length; num++)
			{
				(float, float) tuple = p[num];
				if (tuple.Item1 <= t)
				{
					item = tuple.Item2;
				}
			}
			return item;
		}
		case Enums.EInterpolationType.BezierQuadratic:
			num = 2;
			break;
		case Enums.EInterpolationType.BezierCubic:
			num = 3;
			break;
		case Enums.EInterpolationType.Hermite:
			num = 3;
			break;
		default:
			num = 1;
			break;
		}
		int num2 = num;
		int num3 = (p.Length + num2 - 1) / num2;
		int num4 = (num3 - 1) * num2;
		if (t >= p[num4].T)
		{
			return p[num4].V;
		}
		if (num3 < 2)
		{
			return p[0].V;
		}
		int num5 = (num3 - 2) * num2;
		int num6 = num4;
		for (int i = 0; i + 1 < num3; i++)
		{
			if (t < p[(i + 1) * num2].T)
			{
				num5 = i * num2;
				num6 = (i + 1) * num2;
				break;
			}
		}
		float item2 = p[num5].T;
		float item3 = p[num6].T;
		if (item3 == item2)
		{
			return p[num6].V;
		}
		float num7 = (t - item2) / (item3 - item2);
		if (num7 < 0f)
		{
			num7 = 0f;
		}
		float num8 = 1f - num7;
		switch (num2)
		{
		case 1:
		{
			float num34 = p[num5].V * num8;
			float num35 = p[num6].V * num7;
			return num34 + num35;
		}
		case 2:
		{
			float num31 = num8 * num8 * p[num5].V;
			float num32 = 2f * num7 * num8 * p[num5 + 1].V;
			float num33 = num7 * num7 * p[num5 + 2].V;
			return num31 + num32 + num33;
		}
		default:
		{
			float item4 = p[num5].V;
			float item5 = p[num5 + 1].V;
			float item6 = p[num5 + 2].V;
			float item7 = p[num5 + 3].V;
			if (interp == Enums.EInterpolationType.BezierCubic)
			{
				float num9 = num8 * num8 * num8;
				float num10 = 3f * num7 * num8 * num8;
				float num11 = 3f * num7 * num7 * num8;
				float num12 = num7 * num7 * num7;
				float num13 = num9 * item4;
				float num14 = num10 * item5;
				float num15 = num11 * item6;
				float num16 = num12 * item7;
				float num17 = num13 + num14;
				float num18 = num15 + num16;
				return num17 + num18;
			}
			float num19 = num7 * num7;
			float num20 = num19 * num7;
			float num21 = 2f * num20 - 3f * num19 + 1f;
			float num22 = num20 - 2f * num19 + num7;
			float num23 = num20 - num19;
			float num24 = -2f * num20 + 3f * num19;
			float num25 = num21 * item4;
			float num26 = num22 * item5;
			float num27 = num23 * item6;
			float num28 = num24 * item7;
			float num29 = num25 + num26;
			float num30 = num27 + num28;
			return num29 + num30;
		}
		}
	}
}
