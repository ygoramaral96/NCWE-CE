// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Fx;

public sealed class VfxSound
{
	public string Event { get; set; } = "";

	public float Begin { get; set; }

	public VfxSound Clone()
	{
		return (VfxSound)MemberwiseClone();
	}
}
