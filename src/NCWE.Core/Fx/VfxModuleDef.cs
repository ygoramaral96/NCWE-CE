// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed record VfxModuleDef(FxModuleKind Kind, string Key, string Label, VfxStage Stage, string Glyph, string Description, VfxParam[] Params)
{
	public bool Simulated
	{
		get
		{
			FxModuleKind kind = Kind;
			bool flag = (uint)(kind - 31) <= 1u;
			return !flag;
		}
	}

	public VfxParam? Param(string key)
	{
		return Params.FirstOrDefault((VfxParam p) => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
	}
}
