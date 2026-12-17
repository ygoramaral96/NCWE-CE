// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace NCWE.Core;

public sealed record CrowdProfilePeriod
{
	public float Density { get; init; } = 1f;

	public string DensityPreset { get; init; } = "";

	public bool UseDensityPreset { get; init; }

	public float WorkspotsUsage { get; init; } = 1f;

	public bool Override { get; init; }

	public ImmutableArray<CrowdCharacter> Characters { get; init; } = ImmutableArray<CrowdCharacter>.Empty;

	public ImmutableArray<CrowdCharacter> ReducedCharacters { get; init; } = ImmutableArray<CrowdCharacter>.Empty;

	public CrowdProfilePeriod Validated()
	{
		if (!float.IsFinite(Density) || Density < 0f || Density > 1000f || !float.IsFinite(WorkspotsUsage) || WorkspotsUsage < 0f || WorkspotsUsage > 1f)
		{
			throw new InvalidDataException("Invalid crowd density or workspot usage.");
		}
		if (Characters.IsDefault || ReducedCharacters.IsDefault)
		{
			throw new InvalidDataException("Missing crowd character pool.");
		}
		foreach (CrowdCharacter item in Characters.Concat(ReducedCharacters))
		{
			item.Validated();
		}
		return this;
	}
}
