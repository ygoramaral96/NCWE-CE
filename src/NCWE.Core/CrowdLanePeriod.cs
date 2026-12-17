// SPDX-License-Identifier: GPL-3.0-only
using System.IO;

namespace NCWE.Core;

public sealed record CrowdLanePeriod(float Slots, float DensityCoefficient, float MountedDensityCoefficient)
{
	public CrowdLanePeriod Validated()
	{
		if (!float.IsFinite(Slots) || Slots < 0f || Slots > 100000f || !float.IsFinite(DensityCoefficient) || DensityCoefficient < 0f || DensityCoefficient > 1000f || !float.IsFinite(MountedDensityCoefficient) || MountedDensityCoefficient < 0f || MountedDensityCoefficient > 1000f)
		{
			throw new InvalidDataException("Crowd slot counts and density coefficients must be finite and non-negative.");
		}
		return this;
	}
}
