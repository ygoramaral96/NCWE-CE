// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Fx;

public sealed class VfxKey
{
	public float Time { get; set; }

	public float[] Value { get; set; } = new float[4];

	public VfxKey()
	{
	}

	public VfxKey(float time, float x, float y, float z, float w)
	{
		Time = time;
		Value = new float[4] { x, y, z, w };
	}

	public VfxKey Clone()
	{
		return new VfxKey
		{
			Time = Time,
			Value = (float[])Value.Clone()
		};
	}
}
