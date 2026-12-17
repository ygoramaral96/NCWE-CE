// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class VfxModule
{
	public FxModuleKind Kind { get; set; }

	public bool Enabled { get; set; } = true;

	public Dictionary<string, VfxValue> Values { get; set; } = new Dictionary<string, VfxValue>();

	public Dictionary<string, float[]> Numbers { get; set; } = new Dictionary<string, float[]>();

	public Dictionary<string, bool> Flags { get; set; } = new Dictionary<string, bool>();

	public VfxModuleDef Def => VfxCatalog.Module(Kind);

	public VfxModule()
	{
	}

	public VfxModule(FxModuleKind kind)
	{
		Kind = kind;
	}

	public VfxValue Value(string key)
	{
		if (!Values.TryGetValue(key, out VfxValue value))
		{
			return (Def.Param(key)?.DefaultValue ?? VfxValue.Of(0f)).Clone();
		}
		return value;
	}

	public float Number(string key, int index = 0)
	{
		if (Numbers.TryGetValue(key, out float[] value) && index < value.Length)
		{
			return value[index];
		}
		float[] array = Def.Param(key)?.Default;
		if (array == null || index >= array.Length)
		{
			return 0f;
		}
		return array[index];
	}

	public bool Flag(string key)
	{
		if (!Flags.TryGetValue(key, out var value))
		{
			float[] array = Def.Param(key)?.Default;
			if (array != null && array.Length >= 1)
			{
				return array[0] > 0.5f;
			}
			return false;
		}
		return value;
	}

	public VfxModule Set(string key, VfxValue value)
	{
		Values[key] = value;
		return this;
	}

	public VfxModule Set(string key, params float[] numbers)
	{
		Numbers[key] = numbers;
		return this;
	}

	public VfxModule Set(string key, bool flag)
	{
		Flags[key] = flag;
		return this;
	}

	public VfxModule Clone()
	{
		return new VfxModule
		{
			Kind = Kind,
			Enabled = Enabled,
			Values = Values.ToDictionary((KeyValuePair<string, VfxValue> p) => p.Key, (KeyValuePair<string, VfxValue> p) => p.Value.Clone()),
			Numbers = Numbers.ToDictionary((KeyValuePair<string, float[]> p) => p.Key, (KeyValuePair<string, float[]> p) => (float[])p.Value.Clone()),
			Flags = new Dictionary<string, bool>(Flags)
		};
	}

	internal void Validate()
	{
		if (Values == null)
		{
			Dictionary<string, VfxValue> dictionary = (Values = new Dictionary<string, VfxValue>());
		}
		if (Numbers == null)
		{
			Dictionary<string, float[]> dictionary3 = (Numbers = new Dictionary<string, float[]>());
		}
		if (Flags == null)
		{
			Dictionary<string, bool> dictionary5 = (Flags = new Dictionary<string, bool>());
		}
		VfxModuleDef def = Def;
		foreach (string item in Values.Keys.Where((string k) =>
		{
			VfxParam vfxParam2 = def.Param(k);
			return (object)vfxParam2 == null || vfxParam2.Type != VfxParamType.Value;
		}).ToList())
		{
			Values.Remove(item);
		}
		foreach (string item2 in Numbers.Keys.Where((string k) =>
		{
			VfxParam vfxParam2 = def.Param(k);
			bool flag;
			if ((object)vfxParam2 != null)
			{
				VfxParamType type = vfxParam2.Type;
				if ((uint)(type - 1) <= 1u || type == VfxParamType.Vector)
				{
					flag = true;
					goto IL_0027;
				}
			}
			flag = false;
			goto IL_0027;
			IL_0027:
			return !flag;
		}).ToList())
		{
			Numbers.Remove(item2);
		}
		foreach (string item3 in Flags.Keys.Where((string k) =>
		{
			VfxParam vfxParam2 = def.Param(k);
			return (object)vfxParam2 == null || vfxParam2.Type != VfxParamType.Toggle;
		}).ToList())
		{
			Flags.Remove(item3);
		}
		string key;
		foreach (KeyValuePair<string, VfxValue> value3 in Values)
		{
			value3.Deconstruct(out key, out var value);
			string key2 = key;
			VfxValue vfxValue = value;
			if (vfxValue == null)
			{
				Values[key2] = def.Param(key2).DefaultValue.Clone();
			}
			else
			{
				vfxValue.Validate();
			}
		}
		foreach (KeyValuePair<string, float[]> item4 in Numbers.ToList())
		{
			item4.Deconstruct(out key, out var value2);
			string key3 = key;
			float[] array = value2;
			VfxParam vfxParam = def.Param(key3);
			int num = ((vfxParam.Type != VfxParamType.Vector) ? 1 : 3);
			float[] array2 = new float[num];
			for (int num2 = 0; num2 < num; num2++)
			{
				array2[num2] = VfxAsset.Clamp((array != null && num2 < array.Length) ? array[num2] : vfxParam.Default[Math.Min(num2, vfxParam.Default.Length - 1)], vfxParam.Min, vfxParam.Max, vfxParam.Default[Math.Min(num2, vfxParam.Default.Length - 1)]);
			}
			if (vfxParam.Type == VfxParamType.Integer)
			{
				array2[0] = MathF.Round(array2[0]);
			}
			Numbers[key3] = array2;
		}
	}
}
