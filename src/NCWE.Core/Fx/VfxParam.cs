// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Fx;

public sealed record VfxParam(string Key, string Label, VfxParamType Type, VfxSlot Slot, int Channels = 1, float[]? Default = null, string Hint = "", float Min = -100000f, float Max = 100000f, bool Color = false, string Unit = "")
{
	public VfxValue? DefaultValue { get; init; }
}
