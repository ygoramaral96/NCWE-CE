// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Fx;

public static class VfxMerge
{
	private const int CurveKeys = 16;

	public static VfxEmitter MergeDuplicates(VfxEmitter emitter, List<string>? notes = null)
	{
		VfxEmitter vfxEmitter = emitter.Clone();
		List<VfxModule> list = new List<VfxModule>();
		foreach (VfxModule m in vfxEmitter.Modules)
		{
			if (!m.Enabled)
			{
				list.Add(m);
				continue;
			}
			int num = list.FindIndex((VfxModule x) => x.Enabled && x.Kind == m.Kind);
			if (num < 0)
			{
				list.Add(m);
				continue;
			}
			VfxModule value = Join(list[num], m, out string loss);
			if (loss != null)
			{
				notes?.Add($"Emitter \"{vfxEmitter.Name}\": two {VfxCatalog.Module(m.Kind).Label} modules: {loss}.");
			}
			list[num] = value;
		}
		vfxEmitter.Modules = list;
		return vfxEmitter;
	}

	private static VfxModule Join(VfxModule first, VfxModule second, out string? loss)
	{
		loss = null;
		_ = first.Def;
		switch (first.Kind)
		{
		case FxModuleKind.Position:
		case FxModuleKind.Velocity:
		{
			if (first.Flag("world_space") != second.Flag("world_space"))
			{
				loss = "one in world axes and one in the emitter's: the last one kept";
				return second;
			}
			string key = ((first.Kind == FxModuleKind.Velocity) ? "velocity" : "offset");
			float s = ((first.Kind == FxModuleKind.Velocity) ? first.Number("scale") : 1f);
			float s2 = ((first.Kind == FxModuleKind.Velocity) ? second.Number("scale") : 1f);
			VfxValue vfxValue7 = first.Value(key);
			VfxValue vfxValue8 = second.Value(key);
			if (vfxValue7.Mode == FxValue.Mode.Curve || vfxValue8.Mode == FxValue.Mode.Curve)
			{
				loss = "a curve cannot be added: the last one kept";
				return second;
			}
			VfxValue value = new VfxValue
			{
				Mode = ((vfxValue7.Mode == FxValue.Mode.Random || vfxValue8.Mode == FxValue.Mode.Random) ? FxValue.Mode.Random : ((vfxValue7.Mode == FxValue.Mode.StartEnd || vfxValue8.Mode == FxValue.Mode.StartEnd) ? FxValue.Mode.StartEnd : FxValue.Mode.Constant)),
				A = Add(Scale(vfxValue7.A, s), Scale(vfxValue8.A, s2)),
				B = Add(Scale((vfxValue7.Mode == FxValue.Mode.Constant) ? vfxValue7.A : vfxValue7.B, s), Scale((vfxValue8.Mode == FxValue.Mode.Constant) ? vfxValue8.A : vfxValue8.B, s2))
			};
			if (vfxValue7.Mode == FxValue.Mode.Random && vfxValue8.Mode == FxValue.Mode.Random)
			{
				loss = "two random ranges added (their sum is spread evenly, not as two draws)";
			}
			VfxModule vfxModule = second.Clone().Set(key, value);
			if (first.Kind == FxModuleKind.Velocity)
			{
				vfxModule.Set("scale", 1f);
			}
			return vfxModule;
		}
		case FxModuleKind.Acceleration:
		{
			if (first.Flag("world_space") != second.Flag("world_space"))
			{
				loss = "one in world axes and one in the emitter's: the last one kept";
				return second;
			}
			VfxValue vfxValue3 = first.Value("direction");
			VfxValue vfxValue4 = second.Value("direction");
			VfxValue vfxValue5 = first.Value("strength");
			VfxValue vfxValue6 = second.Value("strength");
			if (new VfxValue[4] { vfxValue3, vfxValue4, vfxValue5, vfxValue6 }.Any((VfxValue v) => v.Mode != FxValue.Mode.Constant))
			{
				loss = "pushes that change cannot be added: the last one kept";
				return second;
			}
			Vector3 vector = Xyz(vfxValue3.A) * vfxValue5.A[0] + Xyz(vfxValue4.A) * vfxValue6.A[0];
			float num = vector.Length();
			Vector3 vector2 = ((num > 1E-06f) ? (vector / num) : Vector3.UnitZ);
			return second.Clone().Set("direction", VfxValue.Of(vector2.X, vector2.Y, vector2.Z)).Set("strength", VfxValue.Of(num));
		}
		case FxModuleKind.Drag:
		{
			VfxValue vfxValue = first.Value("drag");
			VfxValue vfxValue2 = second.Value("drag");
			if (vfxValue.Mode != FxValue.Mode.Constant || vfxValue2.Mode != FxValue.Mode.Constant)
			{
				return Product(first, second, "drag", 1, ref loss, add: true);
			}
			return second.Clone().Set("drag", VfxValue.Of(vfxValue.A[0] * first.Number("scale") + vfxValue2.A[0] * second.Number("scale"))).Set("scale", 1f);
		}
		case FxModuleKind.AlphaOverLife:
			return Product(first, second, "alpha", 1, ref loss);
		case FxModuleKind.SizeOverLife:
			return Product(first, second, "size", 3, ref loss);
		case FxModuleKind.ColorOverLife:
			return Product(first, second, "color", 3, ref loss);
		case FxModuleKind.VelocityOverLife:
			return Product(first, second, "velocity", 3, ref loss);
		case FxModuleKind.LifeTime:
		case FxModuleKind.Size:
		case FxModuleKind.Rotation:
		case FxModuleKind.RotationRate:
		case FxModuleKind.Rotation3D:
		case FxModuleKind.RotationRate3D:
		case FxModuleKind.Alpha:
		case FxModuleKind.Color:
			return second;
		default:
			loss = "they cannot be joined: the last one kept";
			return second;
		}
	}

	private static VfxModule Product(VfxModule first, VfxModule second, string key, int channels, ref string? loss, bool add = false)
	{
		if ((object)first.Def.Param("modulate") != null && !second.Flag("modulate"))
		{
			return second;
		}
		float num = (((object)first.Def.Param("scale") != null) ? first.Number("scale") : 1f);
		float num2 = (((object)second.Def.Param("scale") != null) ? second.Number("scale") : 1f);
		FxValue fxValue = first.Value(key).ToFx(channels);
		FxValue fxValue2 = second.Value(key).ToFx(channels);
		if (first.Value(key).Mode == FxValue.Mode.Random || second.Value(key).Mode == FxValue.Mode.Random)
		{
			loss = "random values joined at their middle";
		}
		List<VfxKey> list = new List<VfxKey>();
		for (int i = 0; i < 16; i++)
		{
			float num3 = (float)i / 15f;
			Vector4 vector = fxValue.Evaluate(num3, new Vector4(0.5f)) * num;
			Vector4 vector2 = fxValue2.Evaluate(num3, new Vector4(0.5f)) * num2;
			Vector4 vector3 = (add ? (vector + vector2) : (vector * vector2));
			list.Add(new VfxKey(num3, vector3.X, vector3.Y, vector3.Z, vector3.W));
		}
		VfxValue vfxValue = new VfxValue
		{
			Mode = FxValue.Mode.Curve,
			Keys = list,
			Uniform = (first.Value(key).Uniform && second.Value(key).Uniform)
		};
		vfxValue.Validate();
		VfxModule vfxModule = first.Clone().Set(key, vfxValue);
		if ((object)first.Def.Param("scale") != null)
		{
			vfxModule.Set("scale", 1f);
		}
		return vfxModule;
	}

	private static Vector3 Xyz(float[] v)
	{
		return new Vector3(v[0], v[1], v[2]);
	}

	private static float[] Scale(float[] v, float s)
	{
		return new float[4]
		{
			v[0] * s,
			v[1] * s,
			v[2] * s,
			v[3] * s
		};
	}

	private static float[] Add(float[] a, float[] b)
	{
		return new float[4]
		{
			a[0] + b[0],
			a[1] + b[1],
			a[2] + b[2],
			a[3] + b[3]
		};
	}
}
