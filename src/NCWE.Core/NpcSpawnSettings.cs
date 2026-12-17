// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record NpcSpawnSettings
{
	public string CharacterRecord { get; init; } = "";

	public bool SpawnOnStart { get; init; } = true;

	public PopulationOverride AlwaysSpawned { get; init; }

	public PopulationOverride SpawnInView { get; init; }

	public bool PrefetchAppearance { get; init; } = true;

	public NpcSpawnSettings Validated()
	{
		PopulationRules.Record(CharacterRecord);
		PopulationRules.Policy(AlwaysSpawned);
		PopulationRules.Policy(SpawnInView);
		return this;
	}
}
