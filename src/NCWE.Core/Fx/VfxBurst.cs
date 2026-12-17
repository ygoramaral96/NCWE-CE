// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Fx;

public sealed class VfxBurst
{
	public float Time { get; set; }

	public int Count { get; set; } = 10;

	public float TimeRange { get; set; }

	public float Repeat { get; set; }

	public VfxBurst Clone()
	{
		return (VfxBurst)MemberwiseClone();
	}
}
